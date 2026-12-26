using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Web.Script.Serialization;

// Actual manager, launched through its Start shortcut in a disposable guest.
// Never invoke a profile card or send desktop-wide input.
internal sealed class GuestFreshProfiles {
    const string Local=@"C:\Users\WDAGUtilityAccount\AppData\Local";
    const string Shared=Local+@"\Envesko\ChatGPT Launchers";
    const string Manager=Shared+@"\ProfileManager.exe";
    static readonly string[] Names={"Personal","Business","Studio"};
    static readonly string Programs=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
    static readonly string Desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    static readonly StringComparison IgnoreCase=StringComparison.OrdinalIgnoreCase;
    readonly Process owner;
    readonly Condition pid;
    readonly List<Task> actions=new List<Task>();

    static void Require(bool ok,string message){
        if(!ok)throw new InvalidOperationException(message);
    }
    static void CheckFile(string path){
        Require(File.Exists(path),"Missing "+Path.GetFileName(path));
        for(var p=path;p!=null;p=Path.GetDirectoryName(p))
            Require((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"Redirected test path.");
    }
    static void CheckLink(string link,string expected){
        CheckFile(link);
        CheckFile(expected);
        var type=Type.GetTypeFromProgID("WScript.Shell",true);
        var shell=Activator.CreateInstance(type);
        try{
            var shortcut=type.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{link});
            try{
                string Read(string key)=>(string)shortcut.GetType().InvokeMember(key,BindingFlags.GetProperty,null,shortcut,null);
                Require(string.Equals(Read("TargetPath"),expected,IgnoreCase) && string.IsNullOrEmpty(Read("Arguments")),
                    "Unexpected target or arguments for "+Path.GetFileName(link));
            }finally{Marshal.FinalReleaseComObject(shortcut);}
        }finally{Marshal.FinalReleaseComObject(shell);}
    }
    static void CheckGuest(){
        using(var identity=WindowsIdentity.GetCurrent())
            Require(identity.Name.EndsWith(@"\WDAGUtilityAccount",IgnoreCase) &&
                Environment.UserName.Equals("WDAGUtilityAccount",IgnoreCase) &&
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData).Equals(Local,IgnoreCase),
                "Windows Sandbox account required.");
        CheckFile(@"C:\PmGuest\guest.ok");
        CheckFile(Shared+@"\setup-state.json");
        Require(Process.GetProcessesByName("ChatGPT").Length==0 && Process.GetProcessesByName("Codex").Length==0,
            "Unexpected ChatGPT process in the guest.");
    }
    static Process Launch(){
        CheckGuest();
        var path=Path.Combine(Programs,"Chat Account Switcher.lnk");
        CheckLink(path,Manager);
        Require(Process.GetProcessesByName("ProfileManager").Length==0,"Manager already running.");
        // ShellExecute can return no process handle for a shortcut.
        using(var shell=Process.Start(new ProcessStartInfo(path){UseShellExecute=true})){
            var elapsed=Stopwatch.StartNew();
            while(elapsed.Elapsed.TotalSeconds<20){
                Thread.Sleep(120);
                var manager=Process.GetProcessesByName("ProfileManager").SingleOrDefault();
                if(manager==null)continue;
                Require(manager.MainModule.FileName.Equals(Manager,IgnoreCase),"Unexpected manager image.");
                // The shell owns the launch. Keep a real handle so ExitCode is
                // still available after the manager window has closed.
                Require(manager.Handle!=IntPtr.Zero,"Could not retain the manager process handle.");
                return manager;
            }
        }
        throw new TimeoutException("Start shortcut did not launch the manager.");
    }
    GuestFreshProfiles(Process process){
        owner=process;
        pid=new PropertyCondition(AutomationElement.ProcessIdProperty,owner.Id);
    }
    static AutomationElement Find(AutomationElement[] controls,ControlType kind,string label)=>
        controls.SingleOrDefault(c=>c.Current.ControlType==kind && c.Current.Name==label && c.Current.IsEnabled);
    static bool Has(AutomationElement[] controls,string label)=>controls.Any(c=>c.Current.Name==label);
    AutomationElement[] Wait(string step,Func<AutomationElement[],bool> ready){
        var elapsed=Stopwatch.StartNew();
        string state="no controls";
        while(elapsed.Elapsed.TotalSeconds<25){
            if(owner.WaitForExit(130))throw new InvalidOperationException("Manager exited during "+step);
            foreach(var action in actions)if(action.IsFaulted)action.GetAwaiter().GetResult();
            try{
                var windows=AutomationElement.RootElement.FindAll(TreeScope.Children,pid).Cast<AutomationElement>();
                var controls=windows.SelectMany(w=>w.FindAll(TreeScope.Descendants,pid).Cast<AutomationElement>()).ToArray();
                if(ready(controls))return controls;
                state=string.Join(", ",controls.Select(c=>c.Current.Name).Where(s=>s.Length>0).Distinct().Take(32));
            }catch(ElementNotAvailableException){ /* Modal window transition. */ }
        }
        throw new TimeoutException("Waiting for "+step+". Manager controls: "+state);
    }
    void Click(string label,ControlType kind=null){
        Require(new[]{"Done","Settings","Setup guide","Personal","Business","Cancel","Add profile","Next",
            "Create profile","Manage Studio","Edit profile...","Save changes"}.Contains(label),
            "Unexpected manager action.");
        kind=kind??ControlType.Button;
        var page=Wait(label,c=>Find(c,kind,label)!=null);
        var invoke=(InvokePattern)Find(page,kind,label).GetCurrentPattern(InvokePattern.Pattern);
        // A WinForms click can stay in ShowDialog until the next action.
        actions.Add(Task.Run(()=>invoke.Invoke()));
    }
    static TogglePattern Option(AutomationElement[] c,string label)=>
        (TogglePattern)Find(c,ControlType.CheckBox,label).GetCurrentPattern(TogglePattern.Pattern);
    void Edit(string name,bool rename=false,bool preset=false){
        if(rename){
            Click("Manage Studio");
            Click("Edit profile...",ControlType.MenuItem);
        }else Click(preset?name:"Add profile");
        var editor=Wait("name editor",c=>Has(c,rename?"Edit profile":"Add a profile") &&
            Find(c,ControlType.Edit,"Profile name")!=null);
        var field=(ValuePattern)Find(editor,ControlType.Edit,"Profile name").GetCurrentPattern(ValuePattern.Pattern);
        Require(field.Current.Value==(rename?"Studio":preset?name:""),"Wrong profile in editor.");
        if(!preset)field.SetValue(name);
        Require(field.Current.Value==name,"Editor did not retain the name.");
        Click("Next");
        const string open="Open ChatGPT to sign in";
        var options=Wait("shortcut options for "+name,c=>Has(c,name) &&
            Find(c,ControlType.CheckBox,"Desktop shortcut")!=null &&
            (rename || Find(c,ControlType.CheckBox,open)!=null));
        if(!rename){
            var launch=Option(options,open);
            Require(launch.Current.ToggleState==ToggleState.On,"New profiles should offer sign-in by default.");
            launch.Toggle();
            options=Wait("sign-in disabled",c=>Find(c,ControlType.CheckBox,open)!=null &&
                Option(c,open).Current.ToggleState==ToggleState.Off);
        }
        Require(Option(options,"Desktop shortcut").Current.ToggleState==ToggleState.On &&
            Option(options,"Start menu shortcut").Current.ToggleState==ToggleState.On &&
            Option(options,"Open at Windows sign-in").Current.ToggleState==ToggleState.Off,
            "Incorrect profile shortcut or startup defaults.");
        Click(rename?"Save changes":"Create profile");
        Wait("saved "+name,c=>Has(c,rename?"Profile updated.":"Profile created.") &&
            (preset?Find(c,ControlType.Button,"Done")!=null && c.Any(a=>a.Current.ControlType==ControlType.Button &&
                a.Current.Name==name && !a.Current.IsEnabled):Find(c,ControlType.Button,"Manage "+name)!=null));
        CheckGuest();
        Console.WriteLine("PASS saved "+name+" through the manager without opening ChatGPT.");
    }
    sealed class Record {
        public string Name {get;set;}
        public string Id {get;set;}
        public string Icon {get;set;}
        public string Accent {get;set;}
        public bool Desktop {get;set;}
        public bool StartMenu {get;set;}
        public bool Startup {get;set;}
    }
    sealed class Catalog {public Record[] Profiles {get;set;}}
    void Verify(string[] names,bool migrated){
        Wait("closed profile cards and management buttons",c=>Find(c,ControlType.Button,"Settings")!=null &&
            Find(c,ControlType.Button,"Add profile")!=null && names.All(n=>
            Find(c,ControlType.Button,n+", Closed")!=null && Find(c,ControlType.Button,"Manage "+n)!=null));
        var records=new JavaScriptSerializer().Deserialize<Catalog>(File.ReadAllText(Shared+@"\profiles.json")).Profiles;
        Require(records.Length==names.Length && records.Select(p=>p.Id).Distinct().Count()==names.Length,
            "Profile count or unique identifiers incorrect.");
        foreach(var name in names){
            var p=records.Single(r=>r.Name==name);
            if(migrated && (p.Id=="Personal" || p.Id=="Business"))continue;
            Require(Guid.TryParseExact(p.Id,"N",out _) && p.Desktop && p.StartMenu && !p.Startup,
                "Incorrect saved options for "+name);
            if(name=="Personal")Require(p.Icon=="coast" && p.Accent=="#008375","Personal preset changed.");
            if(name=="Business")Require(p.Icon=="city" && p.Accent=="#6554CB","Business preset changed.");
            var root=Path.Combine(Local,"Envesko","Profiles",p.Id);
            Require(File.ReadAllText(Path.Combine(root,"profile.id"))=="Envesko-Chat-Profile-v1/"+p.Id &&
                Directory.Exists(Path.Combine(root,"Home")) && Directory.Exists(Path.Combine(root,"DesktopData")),
                "Storage missing for "+name);
            foreach(var folder in new[]{Desktop,Programs})
                CheckLink(Path.Combine(folder,"ChatGPT "+name+".lnk"),Path.Combine(root,"ChatDual.exe"));
        }
        Console.WriteLine("PASS Start shortcut, profile labels, management buttons, separate folders and managed shortcuts.");
    }
    [MTAThread] static int Main(string[] args){
        try{
            Require(args.Length==1 && new[]{"create","reopen","add-studio","rename"}.Contains(args[0]),"Unknown action.");
            var mode=args[0];
            using(var process=Launch()){
                var test=new GuestFreshProfiles(process);
                if(mode=="create"){
                    test.Wait("first-run guide",c=>Find(c,ControlType.Button,"Done")!=null &&
                        Find(c,ControlType.Button,"Business")!=null && Find(c,ControlType.Button,"Connection check")!=null);
                    test.Click("Done");
                    test.Wait("empty manager",c=>Has(c,"No profiles yet") && !Has(c,"Done") && Find(c,ControlType.Button,"Add profile")!=null);
                    CheckGuest();
                    Console.WriteLine("PASS first-run guide dismissed without creating profiles or opening ChatGPT.");
                    test.Click("Settings");
                    test.Click("Setup guide");
                    test.Edit("Personal",preset:true);
                    test.Edit("Business",preset:true);
                    test.Click("Done");
                    test.Wait("back in settings",c=>Find(c,ControlType.Button,"Save settings")!=null);
                    test.Click("Cancel");
                    test.Wait("saved presets",c=>Find(c,ControlType.Button,"Manage Personal")!=null &&
                        Find(c,ControlType.Button,"Manage Business")!=null);
                    test.Edit("Studio");
                }else if(mode=="add-studio")test.Edit("Studio");
                else if(mode=="rename")test.Edit("Studio Edited",true);
                test.Verify(mode=="rename"?new[]{"Personal","Business","Studio Edited"}:Names,
                    mode=="add-studio" || mode=="rename");
                process.Refresh();
                Require(process.MainWindowTitle==GuestProduct.Manager,"Unexpected profile manager caption.");
                Require(process.CloseMainWindow() && process.WaitForExit(10000) && process.ExitCode==0,
                    "Manager did not close normally.");
            }
            CheckGuest();
            return 0;
        }catch(Exception ex){
            Console.WriteLine("FAIL profile manager: "+ex.GetBaseException().Message);
            return 1;
        }
    }
}
