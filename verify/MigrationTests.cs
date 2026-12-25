using System;
using System.IO;
using System.Linq;

internal static partial class SetupTests {
    static void Migration(){
        OptionalFolders();
        PartialAndShortcuts();
        MigrationRefusals();
        InterruptedMigration();
        EditedProfiles();
        EarlierPrograms("glass");
        EarlierPrograms("patch");
        EarlierPrograms("preview1");
    }

    static void OptionalFolders(){
        var root=Fresh();
        var shell=Path.Combine(root,"MockWindows");
        Directory.CreateDirectory(shell);
        // Files in place of folders make the same path validation fail without
        // creating reparse points or changing any Windows user folders.
        foreach(var kind in new[]{"Desktop","Startup"})
            File.WriteAllText(Path.Combine(shell,kind),"unavailable");
        var service=new SetupService(root,new SetupPayload());
        Need(!service.Inspect().Installed,"optional folders prevented inspection");
        new Catalog(root).Add(new Profile{Name="Desk",StartMenu=true});
        Run(service,SetupAction.Install);
        Run(service,SetupAction.Repair);
        var before=State(root);
        try{
            Run(service,SetupAction.Repair,new SetupOptions{Desktop=true});
            throw new Exception("A requested shortcut must validate its folder.");
        }catch(IOException){}
        Need(State(root).SequenceEqual(before),"failed Desktop request changed installation");
        Run(service,SetupAction.Remove);
        foreach(var kind in new[]{"Desktop","Startup"})
            Need(File.ReadAllText(Path.Combine(shell,kind))=="unavailable","optional path changed");
        var fresh=new SetupService(root,new SetupPayload());
        fresh.AfterWrite=n=>{
            if(File.Exists(Path.Combine(shell,"StartMenu","ChatGPT Desk.shortcut")))
                throw new SetupPlan.SimulatedExit();
        };
        try{Run(fresh,SetupAction.Install);throw new Exception("expected interrupted shortcut installation");}
        catch(SetupPlan.SimulatedExit){}
        Run(service,SetupAction.Recover);
        Need(!service.Inspect().Installed && !File.Exists(Path.Combine(shell,"StartMenu","ChatGPT Desk.shortcut")),
            "shortcut recovery required an unrelated folder");
        Console.WriteLine("Optional shortcut folders skipped when unused, checked when requested, and independent during rollback.");
    }

    static void PartialAndShortcuts(){
        string root=Fresh();
        LegacyBuild.Seed(root);
        var setup=new SetupService(root,new SetupPayload());
        var links=new Integration(root,true);
        string existing=links.Link("StartMenu","Profile Manager");
        File.WriteAllText(existing,"ChatGPT Profiles / manager-start\nProfileManager.exe\n");
        File.WriteAllText(links.Link("StartMenu","Chat Account Switcher"),"ChatGPT Profiles / manager-start\nProfileManager.exe\n");
        File.WriteAllText(links.Link("StartMenu","ChatGPT Personal"),"ChatGPT Profiles / Personal\nChatDual.exe\n");
        Directory.CreateDirectory(Path.Combine(root,"MockWindows","Startup"));
        File.WriteAllText(links.Link("Startup","Profile Manager - ChatGPT"),"ChatGPT Profiles / manager\nProfileManager.exe\n");
        var original=State(root);
        Run(setup,SetupAction.Migrate);
        Run(setup,SetupAction.Repair);
        Run(setup,SetupAction.Remove);
        bool restored=State(root).SequenceEqual(original);
        foreach(string name in LegacyBuild.Find("sample").Hashes.Keys){
            string file=Path.Combine(setup.Folder,name);
            File.Move(file,file+".previous");
        }
        var partial=State(root);
        bool refused=false;
        try{setup.Inspect();}catch(InvalidOperationException){refused=true;}
        Need(restored && refused && partial.SequenceEqual(State(root)),
            "Existing shortcuts kept = "+restored+", partial installation refused = "+refused);
        Console.WriteLine("Matching original shortcuts preserved and incomplete shared installation refused.");
    }

    static void MigrationRefusals(){
        string root=Fresh();
        LegacyBuild.Seed(root);
        var setup=new SetupService(root,new SetupPayload());
        var plan=new SetupPlan(root);
        var original=State(root);
        var shown=setup.Inspect();
        Need(shown.Migrate && !shown.Installed && shown.ExistingGuard && shown.Options.Recovery &&
            !shown.Options.Guard && shown.Count==2,"unsupported defaults for migration");
        Reject(()=>Run(setup,SetupAction.Install),"implicit migration");
        Reject(()=>Run(setup,SetupAction.Remove),"removal before migration");
        Reject(()=>Run(setup,SetupAction.Migrate,new SetupOptions{Guard=true}),"claim existing guard");
        using(Catalog.UseInstallation(root))Reject(()=>Run(setup,SetupAction.Migrate),"open program during migration");
        Need(original.SequenceEqual(State(root)),"migration attempted without confirmation");
        void Refused(string path,string change){
            string saved=path+".prior";
            File.Move(path,saved);
            var missing=State(root);
            Reject(()=>setup.Inspect(),change+" missing");
            Need(State(root).SequenceEqual(missing),"missing file changed");
            File.WriteAllText(path,"different version");
            var mixed=State(root);
            Reject(()=>setup.Inspect(),change+" changed");
            Need(State(root).SequenceEqual(mixed),"mixed version changed");
            File.Move(path,path+".rejected");
            File.Move(saved,path);
        }
        Refused(Path.Combine(setup.Folder,"ThreadGuard.exe"),"shared guard");
        Refused(Path.Combine(plan.Profiles[0].Root(root),"ChatDual.exe"),"local launcher");
        Refused(Path.Combine(plan.Profiles[1].Root(root),"profile.integration"),"profile record");
        var store=new Catalog(root);
        store.StartWithManager=true;
        Reject(()=>setup.Apply(shown,SetupAction.Migrate,shown.Options,_=>{}),"changed list since review");
        string handler=SetupRegistry.GuardCommand;
        plan.Value(handler,"",SetupRegistry.CommandFor(plan),"Other application");
        plan.Commit(_=>{});
        var conflict=State(root);
        Reject(()=>setup.Inspect(),"different guard command");
        Need(conflict.SequenceEqual(State(root)),"guard conflict changed files");
        var reset=new SetupPlan(root);
        reset.Value(handler,"","Other application",null);reset.Commit(_=>{});
        Need(!setup.Inspect().ExistingGuard,"missing guard treated as existing");
        Run(setup,SetupAction.Migrate,new SetupOptions{Guard=true,Desktop=true});
        Need(setup.Inspect().Options.Guard && File.Exists(Path.Combine(setup.Folder,"recovery.off")),"new options lost");
        Run(setup,SetupAction.Remove);
        Need(plan.ReadValue(handler,"")==null && !File.Exists(Path.Combine(setup.Folder,"recovery.off")) &&
            File.Exists(new Integration(root,true).Link("Startup","Profile Manager - ChatGPT")),"restoration lost previous behavior");
        Console.WriteLine("Explicit migration, active lock, mixed builds, changed records, guard conflicts and option ownership passed.");
    }

    static void InterruptedMigration(){
        string root=Fresh();
        LegacyBuild.Seed(root);
        var setup=new SetupService(root,new SetupPayload());
        var original=State(root);
        setup.AfterWrite=n=>{if(n==6)throw new IOException("file in use");};
        Reject(()=>Run(setup,SetupAction.Migrate),"write failure");
        Need(original.SequenceEqual(State(root)),"automatic migration rollback changed files");
        var plan=new SetupPlan(root);
        void Interrupt(SetupAction action,Func<bool> reached){
            var before=State(root);
            setup.AfterWrite=n=>{if(reached())throw new SetupPlan.SimulatedExit();};
            try{Run(setup,action);throw new Exception("interruption was not reached");}
            catch(SetupPlan.SimulatedExit){}
            var restart=new SetupService(root,new SetupPayload());
            Need(restart.Inspect().Interrupted,"interrupted migration not recognized");
            Run(restart,SetupAction.Recover);
            Need(before.SequenceEqual(State(root)),"incomplete rollback of "+action);
            setup=restart;
        }
        Interrupt(SetupAction.Migrate,()=>File.Exists(plan.Receipt));
        Run(setup,SetupAction.Migrate);
        string backup=plan.Original("ChatDual.exe");
        byte[] copy=File.ReadAllBytes(backup);
        File.WriteAllText(backup,"other build");
        var corrupt=State(root);
        Reject(()=>Run(setup,SetupAction.Repair),"damaged original launcher");
        Reject(()=>Run(setup,SetupAction.Remove),"restore unverified backup");
        Need(corrupt.SequenceEqual(State(root)),"backup conflict changed files");
        File.WriteAllBytes(backup,copy);
        Interrupt(SetupAction.Remove,()=>!File.Exists(backup));
        Run(setup,SetupAction.Remove);
        Need(original.SequenceEqual(State(root)),"original files changed after recovery");
        Console.WriteLine("Migration rollback, late interruption, damaged backup refusal and interrupted restore passed.");
    }

    static void EditedProfiles(){
        string root=Fresh();
        LegacyBuild.Seed(root);
        var store=new Catalog(root);
        var hidden=store.All.Single(p=>p.Id=="Personal");
        store.Remove(hidden.Id);
        var setup=new SetupService(root,new SetupPayload());
        Run(setup,SetupAction.Migrate);
        var manager=new Profiles(root);
        var work=store.All.Single();
        work.Name="Studio";
        work.StartMenu=true;
        manager.Save(work);
        var extra=manager.Add(new Profile{Name="Projects",Desktop=true,Startup=true});
        manager.SetStartup(true);
        var current=State(root);
        var upgraded=new SetupService(root,new SetupPayload(SetupPayload.NextDemo));
        Run(upgraded,SetupAction.Upgrade);
        Need(upgraded.Inspect().Migrated && upgraded.Inspect().ExistingGuard,"migration source lost on upgrade");
        Run(upgraded,SetupAction.Repair);
        Run(upgraded,SetupAction.Remove);
        var after=State(root);
        Need(current.Where(s=>s.Contains("profiles.json") || s.Contains("Profile.ico") ||
            s.Contains(".shortcut") && !s.Contains("Chat Account Switcher.shortcut")).All(after.Contains),"profile edits lost");
        Need(store.All.Count==2 && store.All.Any(p=>p.Id==extra.Id) && store.DetectLegacy().Single().Id==hidden.Id,
            "changed list lost, or removed profile resurrected");
        foreach(var p in store.All.Concat(new[]{hidden})){
            var exe=Path.Combine(p.Root(root),"ChatDual.exe");
            Need(Integration.Digest(exe)==LegacyBuild.Find("sample").Hashes["ChatDual.exe"] &&
                File.ReadAllLines(Path.Combine(p.Root(root),"profile.integration"))[2]==Integration.Digest(exe),"old launcher mismatch");
        }
        Run(setup,SetupAction.Migrate);
        manager.Remove(store.All.Single(p=>p.Id=="Business"));
        Run(setup,SetupAction.Remove);
        Need(store.All.Single().Id==extra.Id && store.DetectLegacy().Count==2,"second restore revived hidden profiles");
        Console.WriteLine("Re-migration, profile additions, rename, startup and unlisted built-in launchers passed.");
    }

    // Optional prior binaries stay outside the build and the demo package.
    // Read each one as bytes only. All Windows integrations are simulated.
    static void EarlierPrograms(string id){
        string source=Path.GetFullPath(Path.Combine("artifacts","legacy",id));
        if(!Directory.Exists(source)){
            Console.WriteLine("Skipped unavailable archived build "+id);
            return;
        }
        string root=Fresh();
        LegacyBuild.Seed(root);
        var snapshot=new SetupPlan(root);
        var family=LegacyBuild.Find(id);
        foreach(string file in family.Hashes.Keys)
            File.Copy(Path.Combine(source,file),Path.Combine(snapshot.InstallDir,file),true);
        foreach(var p in snapshot.Profiles){
            string dir=p.Root(root);
            File.Copy(Path.Combine(source,"ChatDual.exe"),Path.Combine(dir,"ChatDual.exe"),true);
            File.WriteAllText(Path.Combine(dir,"profile.integration"),p.Id+"\n"+Integration.Digest(Path.Combine(dir,"Profile.ico"))+
                "\n"+family.Hashes["ChatDual.exe"]+"\n");
            File.WriteAllText(Path.Combine(dir,"ChatDual.before-manager.bak"),"older backup");
            foreach(string area in new[]{"DesktopData","Home"})File.WriteAllText(Path.Combine(dir,area,"sample.txt"),"test "+area);
        }
        var original=State(root);
        var payload=new SetupPayload();
        foreach(var name in SetupPayload.Programs)
            payload.Files[name]=File.ReadAllBytes(Path.Combine(name=="ProfileSetup.exe"?"setup-bin":@"live-build\bin",name));
        var setup=new SetupService(root,payload);
        Need(setup.Inspect().Origin.Id==id,"wrong archived family");
        Run(setup,SetupAction.Migrate);
        foreach(var name in family.Hashes.Keys)
            Need(Integration.Digest(snapshot.Original(name))==family.Hashes[name] &&
                Integration.Digest(Path.Combine(snapshot.InstallDir,name))==Integration.Digest(payload.Files[name]),"incorrect migration "+name);
        foreach(var p in snapshot.Profiles)
            Need(Integration.Digest(Path.Combine(p.Root(root),"ChatDual.exe"))==Integration.Digest(payload.Files["ChatDual.exe"]),"stale launcher");
        Run(setup,SetupAction.Remove);
        Need(State(root).SequenceEqual(original),"restoration failed for "+id);
        Console.WriteLine("Verified archived "+id+" to native candidate and back. All original file contents restored.");
    }
}
