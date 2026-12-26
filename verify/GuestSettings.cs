using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Windows.Automation;

// Only an unavailable Settings page permits the separate command-line test.
// An app missing from an open page is a failure. Never replay an Uninstall click.
internal static class GuestSettings {
    const string App=GuestProduct.Manager;
    const string Key=@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Uninstall\Envesko.ProfileManager";
    const StringComparison IgnoreCase=StringComparison.OrdinalIgnoreCase;
    static readonly string Settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        "ImmersiveControlPanel","SystemSettings.exe");
    static string step="verify disposable guest";
    static void Require(bool ok,string reason){
        if(!ok)throw new InvalidOperationException(reason);
    }
    static string CheckGuest(){
        using(var identity=WindowsIdentity.GetCurrent())
            Require(Environment.UserName.Equals("WDAGUtilityAccount",IgnoreCase) &&
                identity.Name.EndsWith(@"\WDAGUtilityAccount",IgnoreCase),"Windows Sandbox account required.");
        var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Require(local.Equals(@"C:\Users\WDAGUtilityAccount\AppData\Local",IgnoreCase) &&
            File.Exists(@"C:\PmInput\GuestFresh.ps1") && File.Exists(@"C:\PmGuest\guest.ok"),"Fresh guest required.");
        var exe=Path.Combine(local,"Envesko","ChatGPT Launchers","ProfileSetup.exe");
        foreach(var file in new[]{exe,@"C:\PmGuest\guest.ok"})
            for(string path=file;path!=null;path=Path.GetDirectoryName(path))
                Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0,"Redirected guest path.");
        Require(File.ReadAllBytes(exe).SequenceEqual(File.ReadAllBytes(@"C:\PmInput\ProfileSetup.exe")) &&
            FileVersionInfo.GetVersionInfo(exe).ProductName==GuestProduct.Product &&
            (string)Registry.GetValue(Key,"DisplayName",null)==App &&
            (string)Registry.GetValue(Key,"InstallLocation",null)==Path.GetDirectoryName(exe) &&
            (string)Registry.GetValue(Key,"UninstallString",null)=="\""+exe+"\" --uninstall",
            "Unexpected installation or uninstall registration.");
        Require(Process.GetProcessesByName("ProfileSetup").Length==0,"Setup already running.");
        return exe;
    }

    static T Wait<T>(string description,Func<T> read,int seconds=12) where T:class {
        step=description;
        var timer=Stopwatch.StartNew();
        while(timer.Elapsed.TotalSeconds<seconds){
            try{var value=read();if(value!=null)return value;}
            catch(ElementNotAvailableException){} // A read during a page transition.
            Thread.Sleep(180);
        }
        throw new TimeoutException("No matching control or process.");
    }
    static PropertyCondition Pid(int id)=>new PropertyCondition(AutomationElement.ProcessIdProperty,id);
    static AutomationElement[] Find(AutomationElement root,int id,ControlType type,string name=null){
        Condition match=new AndCondition(Pid(id),new PropertyCondition(AutomationElement.ControlTypeProperty,type));
        if(name!=null)match=new AndCondition(match,new PropertyCondition(AutomationElement.NameProperty,name));
        return root.FindAll(TreeScope.Descendants,match).Cast<AutomationElement>()
            .Where(c=>!c.Current.IsOffscreen && c.Current.IsEnabled).ToArray();
    }
    static void Invoke(AutomationElement button){
        ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }
    static AutomationElement Page(){
        foreach(AutomationElement window in AutomationElement.RootElement.FindAll(TreeScope.Children,
            new PropertyCondition(AutomationElement.NameProperty,"Settings"))){
            using(var owner=Process.GetProcessById(window.Current.ProcessId)){
                bool hosted=owner.MainModule.FileName.Equals(Path.Combine(Environment.SystemDirectory,"ApplicationFrameHost.exe"),IgnoreCase);
                if(!hosted && !owner.MainModule.FileName.Equals(Settings,IgnoreCase))continue;
                foreach(var settings in Process.GetProcessesByName("SystemSettings")){
                    using(settings){
                        if(!settings.MainModule.FileName.Equals(Settings,IgnoreCase))continue;
                        var page=hosted?window.FindFirst(TreeScope.Descendants,Pid(settings.Id)):window;
                        if(page!=null && page.Current.ProcessId==settings.Id &&
                            Find(page,settings.Id,ControlType.Text,"Installed apps").Length>0)return page;
                    }
                }
            }
        }
        return null;
    }
    static AutomationElement Target(AutomationElement page,int pid){
        return Find(page,pid,ControlType.ListItem).SingleOrDefault(row=>
            row.Current.Name==App || Find(row,pid,ControlType.Text,App).Length==1);
    }

    static AutomationElement OpenPage(){
        step="open Installed apps";
        if(!File.Exists(Settings))return null;
        using(Process.Start(new ProcessStartInfo("ms-settings:appsfeatures"){UseShellExecute=true})){}
        try{return Wait("identify the Windows Settings Installed apps page",Page,20);}
        catch(TimeoutException){return null;}
    }
    static Process StartRemoval(string exe,AutomationElement page){
        int pid=page.Current.ProcessId;
        var search=Wait("locate the Installed apps search box",()=>Find(page,pid,ControlType.Edit)
            .SingleOrDefault(e=>e.Current.Name=="Search apps" || e.Current.Name=="Search installed apps" ||
                (e.Current.Name=="Search" && e.Current.AutomationId=="SystemSettings_StorageSense_AppSizesListFilter_DisplayStringValue")));
        var query=(ValuePattern)search.GetCurrentPattern(ValuePattern.Pattern);
        query.SetValue(App);
        var row=Wait("find the exact Chat Account Switcher list item",()=>Target(page,pid));
        var more=Wait("find Chat Account Switcher's own options button",()=>Find(row,pid,ControlType.Button)
            .SingleOrDefault(e=>e.Current.Name=="More options" || e.Current.Name=="More options for "+App));
        Require(Find(page,pid,ControlType.MenuItem,"Uninstall").Length==0 &&
            Find(page,pid,ControlType.Button,"Uninstall").Length==0,"Unexpected open removal controls.");
        Invoke(more);
        var command=Wait("identify the new Chat Account Switcher uninstall menu command",()=>
            Find(page,pid,ControlType.MenuItem,"Uninstall").SingleOrDefault());
        Require(query.Current.Value==App && row.Equals(Target(page,pid)),"Selected app changed.");
        var invoke=(InvokePattern)command.GetCurrentPattern(InvokePattern.Pattern);
        step="invoke Chat Account Switcher's Uninstall command";
        invoke.Invoke();
        Console.WriteLine("Windows Settings | Installed apps | Chat Account Switcher | Uninstall");
        bool confirmed=false;
        step="wait for the installed uninstaller";
        var watch=Stopwatch.StartNew();
        while(watch.Elapsed.TotalSeconds<30){
            var child=Process.GetProcessesByName("ProfileSetup").SingleOrDefault();
            if(child!=null){
                Require(child.MainModule.FileName.Equals(exe,IgnoreCase) &&
                    File.ReadAllBytes(exe).SequenceEqual(File.ReadAllBytes(@"C:\PmInput\ProfileSetup.exe")),
                    "Unexpected maintenance process.");
                Require(child.Handle!=IntPtr.Zero,"Unable to retain the Settings-launched process.");
                return child;
            }
            if(!confirmed && Find(page,pid,ControlType.Text).Any(c=>
                c.Current.Name.StartsWith("This app and its related info will be uninstalled",StringComparison.Ordinal))){
                var confirm=Find(page,pid,ControlType.Button,"Uninstall").SingleOrDefault();
                if(confirm!=null){
                    Require(query.Current.Value==App && row.Equals(Target(page,pid)),"Selected app changed.");
                    confirmed=true;
                    Invoke(confirm);
                }
            }
            Thread.Sleep(175);
        }
        throw new TimeoutException("Settings did not launch the registered uninstaller.");
    }

    static void Click(Process child,string heading,string action){
        var button=Wait("verify "+heading,()=>{
            Require(!child.HasExited,"Uninstaller exited unexpectedly.");
            foreach(AutomationElement window in AutomationElement.RootElement.FindAll(TreeScope.Children,Pid(child.Id))){
                if(window.Current.Name!=GuestProduct.Caption || !window.Current.IsEnabled)continue;
                var text=Find(window,child.Id,ControlType.Text).Select(e=>e.Current.Name).ToArray();
                Require(!text.Contains("Setup couldn\u2019t finish"),"Setup reported a failure.");
                if(!text.Contains(heading))continue;
                if(action=="Uninstall"){
                    Require(text.Any(t=>t.Contains("ChatGPT stays installed.")) &&
                        text.Any(t=>t.Contains("settings and sign-in data stay on this PC.")),"Missing retention warning.");
                    if(!Find(window,child.Id,ControlType.Button,"Cancel").Any(c=>c.Current.HasKeyboardFocus))continue;
                }
                return Find(window,child.Id,ControlType.Button,action)
                    .Where(b=>action!="Close" || b.Current.ClassName.StartsWith("WindowsForms10.BUTTON.",StringComparison.Ordinal))
                    .SingleOrDefault();
            }
            return null;
        },50);
        Invoke(button);
        Console.WriteLine("Installed setup | "+heading+" | "+action);
    }

    [MTAThread] static int Main(){
        try{
            string exe=CheckGuest();
            var page=OpenPage();
            if(page==null){
                Console.WriteLine("SKIP Windows Settings Installed apps page unavailable.");
                return 10;
            }
            using(var child=StartRemoval(exe,page)){
                Click(child,"Uninstall Chat Account Switcher?","Uninstall");
                Click(child,"Chat Account Switcher removed","Close");
                Require(child.WaitForExit(15000) && child.ExitCode==0,"Uninstaller did not exit successfully.");
            }
            Console.WriteLine("PASS removal through Windows Settings.");
            return 0;
        }catch(Exception ex){
            Console.WriteLine("FAIL | "+step+" | "+ex.GetBaseException().Message);
            return 1;
        }
    }
}
