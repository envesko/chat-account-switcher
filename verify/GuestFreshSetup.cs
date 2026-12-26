using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Windows.Automation;

// Run one action in the disposable Windows Sandbox. All UI actions target the
// child process by ID. No shell activation, foreground input or default changes.
internal static class GuestFreshSetup {
    const string Guest=@"C:\PmGuest";
    const StringComparison IgnoreCase=StringComparison.OrdinalIgnoreCase;
    static readonly string[] Options={
        "Create a desktop shortcut","Reopen profiles after updates","Offer Thread Guard for Codex links"
    };

    static void Require(bool ok,string message){
        if(!ok)throw new InvalidOperationException(message);
    }
    static void CheckPath(string file){
        for(string path=file;path!=null;path=Path.GetDirectoryName(path))
            Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"Redirected guest path.");
    }
    static string Installer(bool installed){
        using(var user=WindowsIdentity.GetCurrent()){
            Require(Environment.UserName.Equals("WDAGUtilityAccount",IgnoreCase) &&
                user.Name.EndsWith(@"\WDAGUtilityAccount",IgnoreCase),"Windows Sandbox account required.");
        }
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Require(local.Equals(@"C:\Users\WDAGUtilityAccount\AppData\Local",IgnoreCase),"Windows Sandbox profile required.");
        CheckPath(Path.Combine(Guest,"guest.ok"));
        string path=installed?Path.Combine(local,"Envesko","ChatGPT Launchers","ProfileSetup.exe"):
            Path.Combine(Guest,"ProfileSetup.exe");
        CheckPath(path);
        var bytes=File.ReadAllBytes(path);
        Require(bytes.SequenceEqual(File.ReadAllBytes(@"C:\PmInput\ProfileSetup.exe")),"Unexpected installer bytes.");
        GuestProduct.CheckNative(Assembly.Load(bytes));
        return path;
    }

    static void ReviewOptions(Process child,AutomationElement window,string mode){
        var boxes=window.FindAll(TreeScope.Descendants,new AndCondition(
            new PropertyCondition(AutomationElement.ProcessIdProperty,child.Id),
            new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.CheckBox)))
            .Cast<AutomationElement>().ToArray();
        Require(boxes.Length==Options.Length,"Expected exactly three setup options.");
        var initial=mode=="repair"?ToggleState.On:ToggleState.Off;
        var toggles=Options.Select(label=>{
            var box=boxes.SingleOrDefault(c=>c.Current.Name==label);
            Require(box!=null && box.Current.IsEnabled,"Missing or disabled option "+label);
            var toggle=(TogglePattern)box.GetCurrentPattern(TogglePattern.Pattern);
            Require(toggle.Current.ToggleState==initial,"Unexpected initial value for "+label);
            return toggle;
        }).ToArray();
        if(mode!="repair"){
            foreach(var toggle in toggles)toggle.Toggle();
            var elapsed=Stopwatch.StartNew();
            while(toggles.Any(t=>t.Current.ToggleState!=ToggleState.On))
                Require(elapsed.ElapsedMilliseconds<4000 && !child.WaitForExit(75),"Setup options did not stay selected.");
        }
        Console.WriteLine("PASS "+mode+" options | initial "+initial+" | "+
            (mode=="repair"?"unchanged":"selected all three"));
    }

    static void Click(Process child,string mode,string heading,string action){
        var pid=new PropertyCondition(AutomationElement.ProcessIdProperty,child.Id);
        var elapsed=Stopwatch.StartNew();
        string waiting=heading;
        while(elapsed.Elapsed.TotalSeconds<60){
            Require(!child.WaitForExit(125),"Setup exited before "+action);
            foreach(AutomationElement window in AutomationElement.RootElement.FindAll(TreeScope.Children,pid)){
                AutomationElement button;
                try{
                    if(window.Current.Name!=GuestProduct.Caption || !window.Current.IsEnabled)continue;
                    var controls=window.FindAll(TreeScope.Children,pid).Cast<AutomationElement>().ToArray();
                    Require(!controls.Any(c=>c.Current.Name=="Setup couldn\u2019t finish"),"Setup reported a failure during "+mode);
                    if(!controls.Any(c=>c.Current.Name==heading))continue;
                    AutomationElement Button(string name)=>controls.SingleOrDefault(c=>
                        c.Current.ControlType==ControlType.Button && c.Current.Name==name);
                    if(action=="Uninstall"){
                        Require(controls.Any(c=>c.Current.Name.Contains("ChatGPT stays installed.")) &&
                            controls.Any(c=>c.Current.Name.Contains("settings and sign-in data stay on this PC.")),
                            "Missing profile retention warning.");
                        var cancel=Button("Cancel");
                        waiting="Cancel focus";
                        if(cancel==null || !cancel.Current.HasKeyboardFocus)continue;
                    }
                    button=Button(action);
                    waiting="enabled "+action;
                    if(button==null || !button.Current.IsEnabled)continue;
                }catch(ElementNotAvailableException){continue;}
                // Never retry a click or toggle after a dialog transition.
                if(action=="Install" || action=="Repair" || mode=="cancel")ReviewOptions(child,window,mode);
                Require(!child.HasExited,"Setup exited unexpectedly.");
                ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                Console.WriteLine("Native setup | "+heading+" | "+action);
                return;
            }
        }
        throw new TimeoutException("Guest UI timed out waiting for "+waiting);
    }

    [MTAThread] static int Main(string[] args){
        try{
            Require(args.Length==1 && new[]{"cancel","install","repair","uninstall","reinstall"}.Contains(args[0]),
                "Expected cancel, install, repair, uninstall or reinstall.");
            string mode=args[0];
            bool remove=mode=="uninstall",repair=mode=="repair";
            string path=Installer(remove || repair);
            using(var child=Process.Start(new ProcessStartInfo(path,remove?"--uninstall":""){
                UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)
            })){
                string action=remove?"Uninstall":repair?"Repair":"Install";
                Click(child,mode,action+" "+GuestProduct.Manager+(remove?"?":""),mode=="cancel"?"Cancel":action);
                if(mode!="cancel")Click(child,mode,GuestProduct.Manager+" "+(remove?"removed":repair?"repaired":"installed"),"Close");
                Require(child.WaitForExit(15000) && child.ExitCode==0,"Native setup did not exit successfully.");
            }
            Console.WriteLine("PASS "+mode+" completed in a separate ProfileSetup.exe process.");
            return 0;
        }catch(Exception ex){
            Console.WriteLine("FAIL "+ex.GetBaseException().Message);
            return 1;
        }
    }
}
