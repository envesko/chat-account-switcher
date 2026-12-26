using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

// Built by PrivateMigration.ps1 in a new directory for each independent run.
// No entrypoint from a product executable is used.
internal static class PrivateMigration {
    const string Work=@"##PRIVATE_WORK##";
    static readonly string Root=Path.Combine(Work,"sample");
    static readonly string Programs=Path.Combine(Root,"ChatGPT Launchers");
    static readonly string Self=Path.Combine(Programs,"ProfileSetup.exe");
    const string Uninstall=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Envesko.ProfileManager";
    const string Guard="Envesko.ChatGPT.ThreadGuard";
    static readonly string HandlerCommand="\""+Path.Combine(Programs,"ThreadGuard.exe")+"\" \"%1\"";
    static readonly string AppHive=Path.Combine(Work,"settings.hiv");
    internal static RegistryKey Hive {get;private set;}
    static int notifications;
    [DllImport("advapi32.dll",EntryPoint="RegLoadAppKeyW",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int LoadKey(string file,out SafeRegistryHandle key,int rights,int options,int reserved);
    static RegistryKey OpenHive(){
        const int ProcessOnly=1;
        var code=LoadKey(AppHive,out var key,(int)(RegistryRights.ReadKey|RegistryRights.WriteKey),ProcessOnly,0);
        if(code!=0)throw new Win32Exception(code,"Private hive load failed with "+code);
        return RegistryKey.FromHandle(key);
    }
    static void Require(bool ok,string reason){
        if(!ok)throw new InvalidOperationException(reason);
    }
    internal static string LinkFolder(string kind){
        Require(kind=="Desktop" || kind=="StartMenu" || kind=="Startup","Unexpected shortcut location");
        return Path.Combine(Root,"Shell",kind);
    }
    internal static string Scope(string name)=>@"Local\PM-"+Path.GetFileName(Work)+"-"+Integration.Digest(System.Text.Encoding.UTF8.GetBytes(name));
    internal static string Retired=>Path.Combine(Work,"Retired");
    internal static void Notification(int code){
        Require(code==0x08000000,"Unexpected shell event");
        notifications++;
    }
    // The association choice is a fixture. Real Explorer and Windows defaults are out of scope.
    static string handler=Guard;
    internal static string SelectedHandler(int kind){
        if(kind==20)return handler;
        Require(kind==1,"Unexpected association query");
        return Read(SetupRegistry.GuardCommand,"");
    }
    static string Read(string key,string value){
        using(var k=Hive.OpenSubKey(key)){
            if(k==null)return null;
            Require(k.GetValueKind(value)==RegistryValueKind.String,"Registration type changed");
            return (string)k.GetValue(value);
        }
    }
    static void CheckRegistration(bool installed,string version){
        Require(Read(SetupRegistry.GuardCommand,"")==HandlerCommand,"Original guard command changed");
        Require(Read(@"Software\Classes\"+Guard,"URL Protocol")=="","Original protocol marker changed");
        using(var k=Hive.OpenSubKey(Uninstall)){
            if(!installed){Require(k==null,"Uninstall registration left behind");return;}
            Require(k!=null && k.ValueCount==6,"Incomplete uninstall entry");
        }
        Require(Read(Uninstall,"DisplayName")=="Chat Account Switcher" && Read(Uninstall,"InstallLocation")==Programs &&
            Read(Uninstall,"DisplayVersion")==version && Read(Uninstall,"ModifyPath")=="\""+Self+"\"" &&
            Read(Uninstall,"UninstallString")=="\""+Self+"\" --uninstall" &&
            Read(Uninstall,"DisplayIcon")=="\""+Path.Combine(Programs,"ProfileManager.exe")+"\",0","Wrong maintenance entry");
    }
    static string[] Snapshot()=>Directory.EnumerateFiles(Root,"*",SearchOption.AllDirectories)
        .Where(f=>!f.EndsWith(".lock",StringComparison.OrdinalIgnoreCase)).OrderBy(f=>f)
        .Select(f=>f.Substring(Root.Length)+":"+Integration.Digest(f)).ToArray();

    static void Prepare(){
        Require(!File.Exists(Self) && !File.Exists(Path.Combine(Programs,"setup-state.json")),"Expected a fresh sample");
        // The shell may already report a fallback after the command disappears.
        // Only this test process can see the simulated selection in its app hive.
        const string choice=@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\codex\UserChoice";
        handler="Other.App";
        try{
            SetupRegistry.CheckGuardRemoval();
            using(var key=Hive.CreateSubKey(choice))key.SetValue("ProgId",Guard);
            bool blocked=false;
            try{SetupRegistry.CheckGuardRemoval();}catch(InvalidOperationException){blocked=true;}
            Require(blocked && Read(choice,"ProgId")==Guard,"Explicit handler selection was ignored or changed");
            Console.WriteLine("PASS  Private hive selection protected when the simulated shell reported a fallback");
        }finally{handler=Guard;}
        var catalog=new Catalog(Root);
        Require(catalog.All.Count==2 && catalog.All.All(p=>p.Legacy && catalog.ValidateStorage(p)),"Expected two archived sample profiles");
        foreach(var p in catalog.All)
            foreach(string sub in new[]{"Home","DesktopData"})
                Require(!Directory.EnumerateFileSystemEntries(Path.Combine(p.Root(Root),sub)).Any(),"Expected empty account folders");
        using(var protocol=Hive.CreateSubKey(@"Software\Classes\"+Guard))protocol.SetValue("URL Protocol","");
        using(var command=Hive.CreateSubKey(SetupRegistry.GuardCommand))command.SetValue("",HandlerCommand);
        foreach(string kind in new[]{"Desktop","StartMenu","Startup"})Directory.CreateDirectory(LinkFolder(kind));
        foreach(var p in catalog.All){
            string path=Path.Combine(LinkFolder("Desktop"),"ChatGPT "+p.Name+".lnk");
            Integration.NativeLink(path,Path.Combine(p.Root(Root),"ChatDual.exe"),Path.Combine(p.Root(Root),"Profile.ico"),"Original "+p.Id,true);
        }
        // Preserve the independent chooser target and argument exactly.
        object shell=null,link=null;
        try{
            Type type=Type.GetTypeFromProgID("WScript.Shell",true);
            shell=Activator.CreateInstance(type);
            link=type.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,
                new object[]{Path.Combine(LinkFolder("StartMenu"),"ChatGPT - Choose Profile.lnk")});
            void Set(string property,string value)=>link.GetType().InvokeMember(property,BindingFlags.SetProperty,null,link,new object[]{value});
            Set("TargetPath",Path.Combine(Programs,"ThreadGuard.exe"));
            Set("Arguments","codex://launch");
            Set("Description","Independent chooser");
            link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
        }finally{
            if(link!=null)Marshal.ReleaseComObject(link);
            if(shell!=null)Marshal.ReleaseComObject(shell);
        }
    }
    static void Apply(SetupService svc,SetupAction action){
        var info=svc.Inspect();
        if(action==SetupAction.Migrate)Require(info.Migrate && info.ExistingGuard && info.Origin.Id=="glass" &&
            info.Count==2 && info.Options.Recovery && !info.Options.Guard,"Incorrect migration defaults");
        svc.Apply(info,action,info.Options,_=>{});
    }
    static void CheckLinks(){
        string manager=Path.Combine(Programs,"ProfileManager.exe");
        Require(Integration.NativeLink(Path.Combine(LinkFolder("StartMenu"),"Chat Account Switcher.lnk"),
            manager,manager,"ChatGPT Profiles / manager-start",false),"Start shortcut changed");
        Require(!File.Exists(Path.Combine(LinkFolder("Desktop"),"Chat Account Switcher.lnk")),"Unexpected desktop shortcut");
    }
    static void BriefFileLock(){
        var test=new SetupPlan(Path.Combine(Work,"file-lock"));
        Directory.CreateDirectory(test.InstallDir);
        var target=Path.Combine(test.InstallDir,"recovery.off");
        File.WriteAllText(target,"before");
        var restored=System.Text.Encoding.ASCII.GetBytes("restored");
        test.Put(Path.Combine(test.InstallDir,"ChatDual.exe"),null,new byte[]{0});
        test.Put(target,Integration.Digest(target),restored);
        using(var reader=File.OpenRead(target))
        using(var timer=new System.Threading.Timer(_=>reader.Dispose(),null,-1,-1)){
            test.AfterWrite=n=>{if(n==1)timer.Change(170,-1);};
            test.Commit(_=>{});
        }
        Require(File.ReadAllText(target)=="restored" && !File.Exists(test.Pending),"Short file lock was not recovered");
        Console.WriteLine("PASS  Temporary Windows read lock released during the transaction");
    }
    static void Exercise(SetupPayload payload,string[] baseline){
        var svc=new SetupService(Root,payload);
        var plan=new SetupPlan(Root);
        using(var lease=Catalog.UseInstallation(Root)){
            try{Apply(svc,SetupAction.Migrate);throw new Exception("Contended migration proceeded");}
            catch(InvalidOperationException ex)when(ex.Message.Contains("still open")){}
        }
        Require(baseline.SequenceEqual(Snapshot()),"Contended migration changed files");
        // A real write to the private hive triggers a late, controlled rollback.
        bool fault=false;
        svc.AfterWrite=n=>{
            if(Read(Uninstall,"InstallLocation")==null)return;
            fault=true;
            throw new IOException("Simulated write failure");
        };
        try{Apply(svc,SetupAction.Migrate);throw new Exception("Failed to interrupt migration");}
        catch(InvalidOperationException ex)when(fault && ex.Message.Contains("restored")){}
        Require(baseline.SequenceEqual(Snapshot()) && !File.Exists(plan.Pending),"Rollback changed the original sample");
        CheckRegistration(false,payload.Version);
        Console.WriteLine("PASS  Active file lock, real Store prerequisite, late write failure and rollback in the private hive");
        svc.AfterWrite=null;
        Apply(svc,SetupAction.Migrate);
        CheckRegistration(true,payload.Version);
        CheckLinks();
        foreach(var file in payload.Files){
            Require(Integration.Digest(Path.Combine(Programs,file.Key))==Integration.Digest(file.Value),"Installed program mismatch");
            if(file.Key!="ProfileSetup.exe")Require(Integration.Digest(plan.Original(file.Key))==LegacyBuild.Find("glass").Hashes[file.Key],"Backup mismatch");
        }
        Require(svc.Inspect().Migrated && svc.Inspect().ExistingGuard,"Migrated installation lost state");
        foreach(var p in plan.Profiles)
            Require(Integration.Digest(Path.Combine(p.Root(Root),"ChatDual.exe"))==Integration.Digest(payload.Files["ChatDual.exe"]),"Per-profile launcher mismatch");
        Console.WriteLine("PASS  Native file installation, private registry values, original handler and Windows shortcut ownership");
        var beforeRepair=Snapshot();
        string start=Path.Combine(LinkFolder("StartMenu"),"Chat Account Switcher.lnk");
        string missing=Path.Combine(plan.Profiles[0].Root(Root),"ChatDual.exe");
        File.Move(start,Path.Combine(Work,"missing.lnk"));
        File.Move(missing,Path.Combine(Work,"missing.launcher"));
        Apply(svc,SetupAction.Repair);
        CheckLinks();
        CheckRegistration(true,payload.Version);
        Require(beforeRepair.Where(f=>!f.Contains("Chat Account Switcher.lnk:")).SequenceEqual(Snapshot().Where(f=>!f.Contains("Chat Account Switcher.lnk:"))),"Repair drift");
        Require(notifications==2,"Expected two successful transactions");
        Console.WriteLine("PASS  Repaired missing launcher and real .lnk without changing the other installed files");
    }
    // Run only the verification copy, in the same process position as a real
    // installed uninstaller. The private hive is never shared between processes.
    static void RemoveMapped(bool interrupt){
        var before=Snapshot();
        var payload=new SetupPayload();
        var svc=new SetupService(Root,payload);
        if(!interrupt){
            Apply(svc,SetupAction.Remove);
            Require(!File.Exists(Self) && Directory.Exists(Retired) && notifications==1,"Mapped removal was not exercised");
            return;
        }
        bool moved=false;
        svc.AfterWrite=n=>{
            if(File.Exists(Self))return;
            moved=true;
            throw new IOException("Simulated failure after moving the maintenance file");
        };
        try{Apply(svc,SetupAction.Remove);throw new Exception("Removal was not interrupted");}
        catch(InvalidOperationException e)when(moved && e.Message.Contains("restored")){}
        CheckRegistration(true,payload.Version);
        Require(before.SequenceEqual(Snapshot()) && svc.Inspect().Migrated,"Removal rollback did not restore the installer");
        Console.WriteLine("PASS  Late removal failure restored all installed files and Windows setup values");
    }
    static void RunVerificationCopy(string original,string action){
        Integration.CheckFolder(Programs);
        Require(Integration.Exists(Self) && Integration.Digest(Self)==Integration.Digest(original),"Unexpected test executable");
        var start=new System.Diagnostics.ProcessStartInfo(Self,action){
            WorkingDirectory=Programs,UseShellExecute=false,CreateNoWindow=true,
            WindowStyle=System.Diagnostics.ProcessWindowStyle.Hidden,RedirectStandardOutput=true
        };
        using(var child=System.Diagnostics.Process.Start(start)){
            if(!child.WaitForExit(90000))throw new Exception("Test process did not exit");
            Console.Write(child.StandardOutput.ReadToEnd());
            Require(child.ExitCode==0,"Installed test process failed: "+action);
        }
    }
    [STAThread] static int Main(string[] args){
        try{
            string path=Assembly.GetExecutingAssembly().Location;
            if(path==Self && args.Length==1 && (args[0]=="rollback" || args[0]=="uninstall")){
                Require(Integration.Digest(Self)==Integration.Digest(Path.Combine(Work,"PrivateMigration.exe")),"Expected the installed verification assembly");
                using(Hive=OpenHive()){
                    RemoveMapped(args[0]=="rollback");
                    Hive.Flush();
                }
                return 0;
            }
            Require(path==Path.Combine(Work,"PrivateMigration.exe") && Path.GetFileName(Work).StartsWith("private-"),"Use the isolated build script");
            Integration.CheckFolder(Work);
            Require(!File.Exists(AppHive),"Verification hive is not new");
            var payload=new SetupPayload();
            string[] baseline;
            using(Hive=OpenHive()){
                BriefFileLock();
                Prepare();
                baseline=Snapshot();
                Require(baseline.Length==18,"Unexpected archive or shortcut count");
                Exercise(payload,baseline);
                Hive.Flush();
            }
            RunVerificationCopy(path,"rollback");
            using(Hive=OpenHive())CheckRegistration(true,payload.Version);
            RunVerificationCopy(path,"uninstall");
            using(Hive=OpenHive()){
                CheckRegistration(false,payload.Version);
                Require(baseline.SequenceEqual(Snapshot()),"Restoration changed the original programs, profile artifacts or links");
                Hive.Flush();
            }
            using(Hive=OpenHive())CheckRegistration(false,payload.Version);
            Console.WriteLine("PASS  Reopened application hive, removed loaded maintenance copy, restored all 15 archive files and 3 original .lnk files");
            return 0;
        }catch(Exception error){
            Console.Error.WriteLine(error);
            if(error.InnerException is AggregateException problems)
                foreach(var cause in problems.Flatten().InnerExceptions)Console.Error.WriteLine(cause);
            return 1;
        }
    }
}
