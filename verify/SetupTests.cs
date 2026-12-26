using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal static partial class SetupTests {
    static readonly string Artifacts=Path.GetFullPath("artifacts");
    static string Fresh()=>Path.Combine(Artifacts,"maintenance-"+Guid.NewGuid().ToString("N").Substring(0,10));
    static void Need(bool ok,string what){if(!ok)throw new Exception(what);}
    static void Reject(Action action,string reason){
        try{action();}catch(InvalidOperationException){return;}
        throw new Exception("Expected refusal: "+reason);
    }
    static void Run(SetupService service,SetupAction action,SetupOptions options=null){
        var info=service.Inspect();
        service.Apply(info,action,options??info.Options,_=>{});
    }
    static string[] State(string root)=>Directory.EnumerateFiles(root,"*",SearchOption.AllDirectories)
        .Where(p=>!p.EndsWith(".lock")).OrderBy(p=>p)
        .Select(p=>p.Substring(root.Length)+"="+Integration.Digest(p)).ToArray();
    static void LockAndConflict(){
        string root=Fresh();
        var service=new SetupService(root,new SetupPayload());
        var blank=service.Inspect();
        Need(!blank.Installed && !Directory.Exists(root),"inspection must not install anything");
        using(Catalog.UseInstallation(root,true))
            Reject(()=>Run(service,SetupAction.Install),"concurrent setup");
        string start=Path.Combine(root,"MockWindows","StartMenu","Chat Account Switcher.shortcut");
        Directory.CreateDirectory(Path.GetDirectoryName(start));
        File.WriteAllText(start,"another app");
        Reject(()=>Run(service,SetupAction.Install),"existing shortcut");
        Need(File.ReadAllText(start)=="another app" && !service.Inspect().Installed,"unknown shortcut changed");
        File.Move(start,start+".unmanaged");
        Run(service,SetupAction.Install);
        var off=Path.Combine(service.Folder,"recovery.off");
        Need(File.Exists(off),"recovery must be opt-in");
        var plan=new SetupPlan(root);
        Need(plan.ReadValue(@"Software\RegisteredApplications","Chat Account Switcher Thread Guard")==null,"guard registered by default");
        Reject(()=>service.Apply(blank,SetupAction.Install,new SetupOptions(),_=>{}),"stale setup screen");
        using(Catalog.UseInstallation(root)){
            Reject(()=>Run(service,SetupAction.Remove),"open manager or active launcher");
        }
        var saved=State(root);
        string program=Path.Combine(service.Folder,"ProfileManager.exe");
        File.WriteAllText(program,"outside change");
        Reject(()=>Run(service,SetupAction.Repair),"foreign program");
        Reject(()=>Run(service,SetupAction.Remove),"foreign program removal");
        Need(File.ReadAllText(program)=="outside change","outside change overwritten");
        File.Move(program,program+".unmanaged");
        Run(service,SetupAction.Repair);
        Need(State(root).Where(s=>!s.Contains("exe.unmanaged")).SequenceEqual(saved),"repair did not restore exact installation");
        Run(service,SetupAction.Remove);
        Need(File.ReadAllText(start+".unmanaged")=="another app" && !File.Exists(start),"unrelated shortcut lost");
        Reject(()=>SetupRegistry.CheckDefault("Envesko.ChatGPT.ThreadGuard"),"removing active link handler");
        SetupRegistry.CheckDefault("Other.App");
        Console.WriteLine("Clean install, optional integrations, contention, conflicts, repair and removal passed.");
    }
    static void InterruptedRegistration(){
        const string apps=@"Software\RegisteredApplications";
        const string guard="Chat Account Switcher Thread Guard";
        var root=Fresh();
        var app=new SetupService(root,new SetupPayload());
        var read=new SetupPlan(root);
        app.AfterWrite=n=>{
            if(read.ReadValue(apps,guard)!=null)throw new SetupPlan.SimulatedExit();
        };
        try{Run(app,SetupAction.Install,new SetupOptions{Guard=true});throw new Exception("registration interruption missing");}
        catch(SetupPlan.SimulatedExit){}
        var restart=new SetupService(root,new SetupPayload());
        Need(restart.Inspect().Interrupted && read.ReadValue(apps,guard)!=null,"recovery screen lost");
        var advertised=State(root);
        SetupRegistry.SampleDefault="Envesko.ChatGPT.ThreadGuard";
        try{
            Reject(()=>Run(restart,SetupAction.Recover),"rollback of the selected Windows handler");
            Need(restart.Inspect().Interrupted && State(root).SequenceEqual(advertised),
                "rollback changed selected handler or discarded recovery data");
        }finally{SetupRegistry.SampleDefault=null;}
        Run(restart,SetupAction.Recover);
        Need(!restart.Inspect().Installed && State(root).Length==0,"recovery left registered values, launchers or shortcuts");
        var prior=new SetupService(root,new SetupPayload("0.2.0-preview.1"));
        Run(prior,SetupAction.Install);
        var empty=new SetupPlan(root);
        var snapshot=State(root);
        string exe=Path.Combine(prior.Folder,"ProfileManager.exe");
        app.AfterWrite=n=>{if(n==2)throw new SetupPlan.SimulatedExit();};
        try{Run(app,SetupAction.Upgrade);throw new Exception("interruption missing");}
        catch(SetupPlan.SimulatedExit){}
        byte[] staged=File.ReadAllBytes(exe);
        File.WriteAllText(exe,"later change");
        Reject(()=>Run(restart,SetupAction.Recover),"recovery must preserve a later edit");
        Need(File.ReadAllText(exe)=="later change" && File.Exists(empty.Pending),"later edits lost");
        File.WriteAllBytes(exe,staged);
        Run(restart,SetupAction.Recover);
        Need(State(root).SequenceEqual(snapshot),"recovery retry incomplete");
        Console.WriteLine("Late first-install interruption and recovery with a later file change passed.");
    }
    static void InterruptedReplacement(){
        string root=Fresh();
        var plan=new SetupPlan(root);
        Directory.CreateDirectory(plan.InstallDir);
        var first=Path.Combine(plan.InstallDir,"ProfileManager.exe");
        var second=Path.Combine(plan.InstallDir,"Recovery.exe");
        File.WriteAllText(first,"original manager");
        File.WriteAllText(second,"original recovery");
        var before=State(root);
        plan.Put(first,SetupPlan.Fingerprint(first),new byte[]{1});
        plan.Put(second,SetupPlan.Fingerprint(second),new byte[]{2});
        // Simulate the filesystem left by ERROR_UNABLE_TO_MOVE_REPLACEMENT
        // without making the test depend on Windows producing that rare error.
        plan.AfterWrite=n=>{
            if(n!=1)return;
            File.Delete(second);
            throw new SetupPlan.SimulatedExit();
        };
        try{plan.Commit(_=>{});throw new Exception("No replacement interruption.");}
        catch(SetupPlan.SimulatedExit){}
        Need(!File.Exists(second) && File.Exists(plan.Pending),"missing replacement fixture");
        new SetupPlan(root).Recover(_=>{});
        Need(State(root).SequenceEqual(before),"missing replacement not restored from journal");
        Console.WriteLine("Recovered a missing replacement and the preceding write.");
    }
    static void GuardSelectedDuringChange(){
        const string handler="Envesko.ChatGPT.ThreadGuard";
        foreach(bool uninstall in new[]{true,false}){
            string root=Fresh();
            var app=new SetupService(root,new SetupPayload());
            Run(app,SetupAction.Install,new SetupOptions{Guard=true});
            var before=State(root);
            var plan=new SetupPlan(root);
            bool changed=false;
            app.AfterWrite=n=>{
                if(plan.ReadValue(SetupRegistry.GuardCommand,"")==null){
                    changed=true;
                    SetupRegistry.SampleDefault=handler;
                }
            };
            try{
                Reject(()=>Run(app,uninstall?SetupAction.Remove:SetupAction.Repair,new SetupOptions{Guard=false}),
                    "default changed during handler retirement");
                Need(changed && State(root).SequenceEqual(before),"selection lost during handler retirement");
            }finally{SetupRegistry.SampleDefault=null;}
        }
        string fresh=Fresh();
        var service=new SetupService(fresh,new SetupPayload());
        var rollback=new SetupPlan(fresh);
        service.AfterWrite=n=>{
            if(rollback.ReadValue(@"Software\RegisteredApplications","Chat Account Switcher Thread Guard")!=null)
                throw new SetupPlan.SimulatedExit();
        };
        try{Run(service,SetupAction.Install,new SetupOptions{Guard=true});throw new Exception("No registration interruption.");}
        catch(SetupPlan.SimulatedExit){}
        rollback.AfterRollback=()=>{
            if(rollback.ReadValue(SetupRegistry.GuardCommand,"")==null)SetupRegistry.SampleDefault=handler;
        };
        try{
            Reject(()=>rollback.Recover(_=>{}),"default changed during recovery");
            Need(File.Exists(rollback.Pending) && File.Exists(Path.Combine(rollback.InstallDir,"ThreadGuard.exe")) &&
                rollback.ReadValue(SetupRegistry.GuardCommand,"")==SetupRegistry.CommandFor(rollback) &&
                rollback.ReadValue(@"Software\RegisteredApplications","Chat Account Switcher Thread Guard")!=null,
                "rollback left a selected handler unavailable");
        }finally{SetupRegistry.SampleDefault=null;}
        Run(new SetupService(fresh,new SetupPayload()),SetupAction.Recover);
        Need(State(fresh).Length==0,"rollback could not resume after changing the default");
        Console.WriteLine("Late handler selection survived removal, disablement and rollback.");
    }
    static void WindowsNames(){
        const string apps=@"Software\RegisteredApplications";
        const string app=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Envesko.ProfileManager";
        const string caps=@"Software\Envesko\ProfileManager\Capabilities";
        var root=Fresh();
        var previous=new SetupService(root,new SetupPayload("0.3.0-preview.4"));
        var current=new SetupService(root,new SetupPayload());
        var shell=new Integration(root,true);
        Run(previous,SetupAction.Install,new SetupOptions{Desktop=true,Guard=true});
        var plan=new SetupPlan(root);
        var command=plan.ReadValue(SetupRegistry.GuardCommand,"");
        Need(command==SetupRegistry.CommandFor(plan) && plan.ReadValue(app,"DisplayName")=="Profile Manager" &&
            plan.ReadValue(apps,"Profile Manager Thread Guard")==caps,"previous app names missing");
        // A foreign value with the new display name must stop the entire change.
        plan.Value(apps,"Chat Account Switcher Thread Guard",null,"other");plan.Commit(_=>{});
        var conflict=State(root);
        Reject(()=>Run(current,SetupAction.Upgrade),"unrelated guard name");
        Need(State(root).SequenceEqual(conflict),"unrelated registration overwritten");
        var clear=new SetupPlan(root);
        clear.Value(apps,"Chat Account Switcher Thread Guard","other",null);clear.Commit(_=>{});
        var before=State(root);
        current.AfterWrite=n=>{
            if(plan.ReadValue(apps,"Chat Account Switcher Thread Guard")!=null)throw new SetupPlan.SimulatedExit();
        };
        try{Run(current,SetupAction.Upgrade);throw new Exception("registration change was not exercised");}
        catch(SetupPlan.SimulatedExit){}
        current.AfterWrite=null;
        SetupRegistry.SampleDefault="Envesko.ChatGPT.ThreadGuard";
        try{Run(current,SetupAction.Recover);}
        finally{SetupRegistry.SampleDefault=null;}
        Need(State(root).SequenceEqual(before),"app name recovery lost original settings");
        Run(current,SetupAction.Upgrade);
        Run(current,SetupAction.Repair);
        foreach(var kind in new[]{"StartMenu","Desktop"})
            Need(!File.Exists(shell.Link(kind,"Profile Manager")) &&
                File.ReadAllText(shell.Link(kind,"Chat Account Switcher")).EndsWith("\nProfileManager.exe\n"),"duplicate or broken manager shortcut");
        Need(plan.ReadValue(app,"DisplayName")=="Chat Account Switcher" && plan.ReadValue(apps,"Profile Manager Thread Guard")==null &&
            plan.ReadValue(apps,"Chat Account Switcher Thread Guard")==caps && plan.ReadValue(caps,"ApplicationName")=="Chat Account Switcher Thread Guard" &&
            plan.ReadValue(SetupRegistry.GuardCommand,"")==command,"guard association or labels changed incorrectly");
        Run(current,SetupAction.Remove);
        Need(!State(root).Any(),"removal left manager shortcuts or settings");
        Console.WriteLine("Windows names, unchanged targets, registration conflict, interrupted rename and removal passed.");
    }
    static void Lifecycle(){
        var root=Fresh();
        var catalog=new Catalog(root);
        catalog.SeedExamples();
        foreach(var p in catalog.DetectLegacy())catalog.Import(p);
        var third=catalog.Add(new Profile{Name="Studio",Desktop=true,StartMenu=true,Startup=true});
        var fourth=catalog.Add(new Profile{Name="Archive",Desktop=true,Archived=true});
        catalog.StartWithManager=true;
        var home=Path.Combine(third.Root(root),"Home","sample.txt");
        File.WriteAllText(home,"local preferences");
        var sample=Path.Combine(fourth.Root(root),"DesktopData","sample.txt");
        File.WriteAllText(sample,"kept");
        var previous=new SetupService(root,new SetupPayload("0.1.0-preview.1"));
        var current=new SetupService(root,new SetupPayload());
        var all=new SetupOptions{Desktop=true,Recovery=true,Guard=true};
        Run(previous,SetupAction.Install,all);
        var plan=new SetupPlan(root);
        Need(plan.ReadValue(@"Software\Classes\Envesko.ChatGPT.ThreadGuard","URL Protocol")=="","empty registration lost");
        Need(current.Inspect().Upgrade && current.Inspect().Count==4,"upgrade not detected");
        var shortcut=new Integration(root,true);
        Need(!File.Exists(shortcut.Link("Desktop","ChatGPT Archive")) && File.Exists(shortcut.Link("Startup","ChatGPT Studio")),"archived or active shortcut");
        var newName=third.Copy();newName.Name="Studio North";
        var users=new Profiles(root);
        users.Save(newName);
        var catalogFile=Path.Combine(current.Folder,"profiles.json");
        var before=Integration.Digest(catalogFile);
        var snapshot=State(root);
        current.AfterWrite=n=>{if(n==4)throw new IOException("simulated file in use");};
        Reject(()=>Run(current,SetupAction.Upgrade),"upgrade after partial file replacement");
        Need(State(root).SequenceEqual(snapshot) && current.Inspect().Upgrade,"automatic rollback changed the previous state");
        current.AfterWrite=n=>{if(n==7)throw new SetupPlan.SimulatedExit();};
        try{Run(current,SetupAction.Upgrade);throw new Exception("no simulated interruption");}catch(SetupPlan.SimulatedExit){}
        var restart=new SetupService(root,new SetupPayload());
        Need(restart.Inspect().Interrupted,"interruption missing");
        Reject(()=>{using(Catalog.UseInstallation(root)){}}, "app access during interrupted setup");
        Run(restart,SetupAction.Recover);
        Need(State(root).SequenceEqual(snapshot),"interrupted upgrade did not restore every original");
        Run(restart,SetupAction.Upgrade);
        Need(previous.Inspect().Downgrade && !restart.Inspect().Upgrade && restart.Inspect().Options.Guard,"downgrade detection or options");
        Reject(()=>Run(previous,SetupAction.Repair),"older installer");
        foreach(var p in catalog.All){
            var app=Path.Combine(p.Root(root),"ChatDual.exe");
            Need(File.ReadAllText(app).Contains(restart.Inspect().Version),"stale profile copy");
            Need(File.ReadAllLines(Path.Combine(p.Root(root),"profile.integration"))[2]==Integration.Digest(app),"wrong per-profile file receipt");
        }
        var link=shortcut.Link("Desktop","ChatGPT Studio North");
        Need(File.Exists(link) && !File.Exists(shortcut.Link("Desktop","ChatGPT Studio")),"rename did not survive upgrade");
        File.Move(link,Path.Combine(root,"missing-link.example"));
        Run(restart,SetupAction.Repair,new SetupOptions());
        Need(File.Exists(link) && File.Exists(Path.Combine(restart.Folder,"recovery.off")),"repair shortcuts and deselect automatic recovery");
        Need(plan.ReadValue(@"Software\Classes\Envesko.ChatGPT.ThreadGuard","URL Protocol")==null,"guard remained registered");
        var installed=State(root);
        restart.AfterWrite=n=>{if(n==3)throw new SetupPlan.SimulatedExit();};
        try{Run(restart,SetupAction.Remove);throw new Exception("uninstall did not stop");}catch(SetupPlan.SimulatedExit){}
        Run(restart,SetupAction.Recover);
        Need(State(root).SequenceEqual(installed),"uninstall rollback lost data");
        restart.AfterWrite=null;
        Run(restart,SetupAction.Remove);
        Need(!restart.Inspect().Installed && !File.Exists(link) && catalog.All.All(p=>!File.Exists(Path.Combine(p.Root(root),"ChatDual.exe"))),"program removal incomplete");
        Need(Integration.Digest(catalogFile)==before && File.ReadAllText(home)=="local preferences" && File.ReadAllText(sample)=="kept","profile data changed");
        Run(restart,SetupAction.Install);
        Need(Integration.Digest(catalogFile)==before && File.Exists(link) && catalog.ValidateStorage(third) && catalog.ValidateStorage(fourth),"reinstall lost profiles");
        Console.WriteLine("Four profiles, legacy and renamed entries, archive, startup, upgrade, rollback, crash recovery, uninstall and reinstall passed.");
    }
    static void DamagedProfile(){
        foreach(var missing in new[]{"profile.id","Home","DesktopData"}){
            var root=Fresh();
            var store=new Catalog(root);
            var profile=store.Add(new Profile{Name="Work",StartMenu=true,Desktop=true,Archived=missing=="DesktopData"});
            var service=new SetupService(root,new SetupPayload());
            Run(service,SetupAction.Install);
            var location=Path.Combine(profile.Root(root),missing);
            var original=location+".saved";
            void Rename(string from,string to){
                if(missing=="profile.id")File.Move(from,to);
                else Directory.Move(from,to);
            }
            Rename(location,original);
            var damaged=State(root);
            Reject(()=>Run(service,SetupAction.Remove),"uninstall with missing "+missing);
            Need(State(root).SequenceEqual(damaged) && service.Inspect().Installed,
                "damaged profile lost installation or files");
            Rename(original,location);
            Run(service,SetupAction.Repair);
            Run(service,SetupAction.Remove);
            Run(service,SetupAction.Install);
            Need(store.ValidateStorage(profile) && File.Exists(Path.Combine(profile.Root(root),"ChatDual.exe")),
                "restored profile blocked reinstall");
        }
        // A retained entry can become incomplete while the manager is uninstalled.
        // Reinstall must still provide the UI needed to resolve that entry.
        foreach(bool archived in new[]{false,true}){
            var root=Fresh();
            var users=new Profiles(root);
            var service=new SetupService(root,new SetupPayload());
            Run(service,SetupAction.Install);
            var p=users.Store.Add(new Profile{Name="Retained",Desktop=true,StartMenu=true,Archived=archived});
            Run(service,SetupAction.Repair);
            Run(service,SetupAction.Remove);
            var dir=p.Root(root);
            var marker=Path.Combine(dir,"profile.id");
            File.Move(marker,marker+".saved");
            Run(service,SetupAction.Install);
            Need(service.Inspect().Installed && users.Current(p.Id)!=null &&
                !File.Exists(Path.Combine(dir,"ChatDual.exe")) &&
                !File.Exists(Path.Combine(root,"MockWindows","Desktop","ChatGPT Retained.shortcut")),
                "reinstall must allow incomplete profiles without rebuilding their launchers");
            users.Forget(users.Current(p.Id));
            Run(service,SetupAction.Repair);
            Run(service,SetupAction.Remove);
            Run(service,SetupAction.Install);
            Need(users.Current(p.Id)==null && File.ReadAllText(marker+".saved")==p.Marker,
                "forgetting after reinstall must preserve the original files");
        }
        Console.WriteLine("Missing profile markers and data folders preserve setup until restored. Repair, uninstall and reinstall passed.");
    }
    static void NativePayload(){
        var payload=new SetupPayload();
        foreach(var name in SetupPayload.Programs)
            payload.Files[name]=File.ReadAllBytes(Path.Combine(name=="ProfileSetup.exe"?"setup-bin":@"live-build\bin",name));
        var root=Fresh();
        var store=new Catalog(root);
        var p=store.Add(new Profile{Name="Test",StartMenu=true});
        var service=new SetupService(root,payload);
        Run(service,SetupAction.Install);
        foreach(var pair in payload.Files)
            Need(Integration.Digest(Path.Combine(service.Folder,pair.Key))==Integration.Digest(pair.Value),"native payload changed");
        Need(Integration.Digest(Path.Combine(p.Root(root),"ChatDual.exe"))==Integration.Digest(payload.Files["ChatDual.exe"]),"native profile launch copy");
        Run(service,SetupAction.Remove);
        Need(store.ValidateStorage(p) && !Directory.GetFiles(root,"*.exe",SearchOption.AllDirectories).Any(),"native files not removed");
        Console.WriteLine("Native program bytes installed and removed under artifacts using simulated Windows integration. No program started.");
    }
    static void Layouts(){
        int total=0;
        foreach(var mode in new[]{Appearance.Dark,Appearance.Light,Appearance.Contrast})
        foreach(var zoom in new[]{1f,1.5f,2f})
        foreach(var text in new[]{1f,1.25f}){
            Style Theme()=>new Style(mode,zoom,text);
            var fresh=new SetupInfo{Version=new SetupPayload().Version};
            var upgrade=new SetupInfo{Installed=true,Upgrade=true,Count=4,Version=fresh.Version,Previous="0.1.0-preview.1",
                Options=new SetupOptions{Guard=true,Recovery=true}};
            void Check(Form f,string title){
                using(f){
                    f.TopLevel=false;
                    f.FormBorderStyle=FormBorderStyle.None;
                    f.Visible=true;
                    f.CreateControl();f.PerformLayout();
                    Need(f.Text=="Chat Account Switcher Setup" && f.AccessibleName==f.Text,"native setup caption");
                    foreach(Control c in f.Controls){
                        if(!c.Visible || f.AutoScroll)continue;
                        Need(c.Left>=0 && c.Top>=0 && c.Bottom<=f.ClientSize.Height && c.Right<=f.ClientSize.Width,"clipped "+title);
                        if(c is Choice)Need(TextRenderer.MeasureText(c.Text,c.Font,Size.Empty,Style.Single).Width<=c.Width,"button width "+c.Text);
                        if(c is FrostPanel)
                            foreach(var box in c.Controls.OfType<CheckBox>())
                                Need(TextRenderer.MeasureText(box.Text,box.Font,Size.Empty,Style.Single).Width<=box.Width-(int)(94*zoom),"setting width "+box.Text);
                    }
                    total++;
                    if(zoom==1 && text==1 && mode!=Appearance.Contrast){
                        using(var bitmap=new Bitmap(f.Width,f.Height)){
                            f.DrawToBitmap(bitmap,f.ClientRectangle);
                            bitmap.Save(Path.Combine(Artifacts,"setup-"+title+"-"+mode+".png"),System.Drawing.Imaging.ImageFormat.Png);
                        }
                    }
                }
            }
            Check(new SetupPage(fresh,Theme()),"install");
            var old=new SetupInfo{Migrate=true,Count=2,Previous="the custom desktop build",Version=fresh.Version,
                ExistingGuard=true,Options=new SetupOptions{Recovery=true}};
            var migrated=new SetupInfo{Installed=true,Migrated=true,Count=2,ExistingGuard=true,Version=fresh.Version};
            Check(new SetupPage(old,Theme()),"migrate");
            Check(new RemovePage(migrated,Theme()),"restore");
            Check(new SetupResultPage(old,SetupAction.Migrate,null,Theme()),"migrated");
            Check(new SetupResultPage(migrated,SetupAction.Remove,null,Theme()),"restored");
            Check(new SetupPage(upgrade,Theme()),"upgrade");
            Check(new RemovePage(upgrade,Theme()),"remove");
            Check(new SetupProgressPage(upgrade,SetupAction.Upgrade,Theme()),"progress");
            Check(new SetupResultPage(upgrade,SetupAction.Upgrade,null,Theme()),"done");
            Check(new SetupResultPage(fresh,SetupAction.Install,"Setup needs a compatible Microsoft Store installation of ChatGPT. Install or finish updating ChatGPT, then try again.",Theme()),"error");
            Check(new SetupPage(new SetupInfo{Interrupted=true},Theme()),"recover");
            Check(new SetupPage(new SetupInfo{Installed=true,Previous="0.2.0-preview.1",Version="0.1.0-preview.1",Downgrade=true},Theme()),"older");
        }
        Console.WriteLine("Checked "+total+" offscreen setup layouts across light, dark and high contrast.");
    }
    [STAThread] static int Main(){
        try{
            if(!SetupPayload.Preview)throw new Exception("Only the isolated setup harness may run.");
            Application.EnableVisualStyles();
            LockAndConflict();InterruptedRegistration();InterruptedReplacement();GuardSelectedDuringChange();
            WindowsNames();Lifecycle();DamagedProfile();NativePayload();Migration();Layouts();
            return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
