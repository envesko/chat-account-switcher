using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
#if SETUP_NATIVE
using System.Diagnostics;
using System.Threading;
#endif

// Only the four-program builds with the v1 catalog can read the current profile list
// again after an uninstall. Never infer a generation from a file name or version alone.
internal sealed class LegacyBuild {
    internal readonly string Id,Label;
    internal readonly Dictionary<string,string> Hashes;
    LegacyBuild(string id,string label,string manager,string guard,string launcher,string recovery){
        Id=id;Label=label;
        Hashes=new Dictionary<string,string>{
            {"ProfileManager.exe",manager},{"ThreadGuard.exe",guard},{"ChatDual.exe",launcher},{"Recovery.exe",recovery}
        };
    }
    static readonly LegacyBuild[] Known={
#if SETUP_NATIVE || SETUP_TESTS
        new LegacyBuild("glass","the first glass build",
            "42A599E7303B3833FBF684733A1EC810500D2B4910BDE88163A2649F4330E83F",
            "C3E882AEF2DD35CF9B848B882B9F36E73C7AEDEAB891CF080B456CB157543448",
            "C9E9217263FF72758C24FDCECDF8B8FCABE0A419C49FECCC5D66FC0F8BDFC3F3",
            "0167CBE90B47D6BE7F97845942FA6C294353A3AB4E64A2935A03549EC2ACE976"),
        new LegacyBuild("patch","the custom desktop build",
            "D9187C4FB6E16338381425A636C152866B1BDE8D37CC7C20A83FFAAEA6857AB1",
            "0A0D79839BD2A9AA775F7402F040A8BACFDA3FB259C5DF891652EE1701204FBE",
            "DB9094C53BE86D5621A27FF733D3C18D33497C9D06A8084906AD055F27A6D181",
            "A91736E366EA9DB4FDA6B067A6B2823D38314BE61FD6C0C73C78174158F71D2A"),
        new LegacyBuild("preview1","0.1.0-preview.1",
            "90E25A944FE6A237F6B122F81665F2BBBF2E8705E5536D395F36A503E227DD3E",
            "F9FD041211276EEAC35C99B542E2992D850040EAF27D906E65C13B912FE84392",
            "A830CD7D32A8223E1513743D5218E213173920AF1328A473885F85FEF43F3C33",
            "41FB5A5B75F52B2739DB2DA12CAAB8995D923389D9D1AA754CCE75C046E255C7"),
#endif
#if !SETUP_NATIVE
        new LegacyBuild("sample","the sample installation",SampleHash("ProfileManager.exe"),SampleHash("ThreadGuard.exe"),
            SampleHash("ChatDual.exe"),SampleHash("Recovery.exe")),
#endif
    };
    internal static LegacyBuild Find(string id)=>Known.SingleOrDefault(b=>b.Id==id)
        ??throw new InvalidDataException("Unrecognized previous program version.");
    internal static LegacyBuild Inspect(SetupPlan plan,Catalog catalog){
        var folder=plan.InstallDir;
        var hashes=Known[0].Hashes.Keys.ToDictionary(n=>n,n=>SetupPlan.Fingerprint(Path.Combine(folder,n)));
        foreach(var name in hashes.Keys){
            if(SetupPlan.Fingerprint(plan.Original(name))!=null)
                throw new InvalidOperationException("An earlier migration backup is still here. Keep that backup and check the previous installation before retrying.");
        }
        if(hashes.Values.All(v=>v==null) && !Integration.Exists(Path.Combine(folder,"ProfileSetup.exe"))){
            foreach(var p in plan.Profiles.Concat(plan.Unlisted)){
                if(HasRecord(plan,p) || SetupPlan.Fingerprint(Path.Combine(p.Root(plan.Root),"ChatDual.exe"))!=null)
                    throw new InvalidOperationException("Setup found profile launchers without their original programs. Restore the complete installation before migrating.");
            }
            return null;
        }
        var build=Known.SingleOrDefault(b=>b.Hashes.All(pair=>hashes[pair.Key]==pair.Value));
        if(build==null || !catalog.Configured || Integration.Exists(Path.Combine(folder,"ProfileSetup.exe")) ||
           Integration.Exists(Path.Combine(folder,"recovery.off")))
            throw new InvalidOperationException("The existing programs and profile list don’t match a supported version. Keep the original installation together and try again.");
        foreach(var p in plan.Profiles.Concat(plan.Unlisted.Where(q=>HasRecord(plan,q)))){
            var dir=p.Root(plan.Root);
            var record=Path.Combine(dir,"profile.integration");
            string launcher=build.Hashes["ChatDual.exe"];
            var icon=Path.Combine(dir,"Profile.ico");
            if(!catalog.ValidateStorage(p) || SetupPlan.Fingerprint(Path.Combine(dir,"ChatDual.exe"))!=launcher ||
               SetupPlan.Fingerprint(record)==null || new FileInfo(record).Length>512 || SetupPlan.Fingerprint(icon)==null ||
               !File.ReadAllLines(record).SequenceEqual(new[]{p.Id,Integration.Digest(icon),launcher}))
                throw new InvalidOperationException("A profile’s launcher, icon or folder does not match its saved record. Repair it in the original manager before migrating.");
        }
        return build;
    }

    internal static bool HasRecord(SetupPlan plan,Profile profile)=>
        SetupPlan.Fingerprint(Path.Combine(profile.Root(plan.Root),"profile.integration"))!=null;

    // A single original launcher suffices for every verified profile, including
    // new ones created later. No chat data or frozen copy of the catalog is needed.
    internal Dictionary<string,byte[]> Prepare(SetupPlan plan,bool migrate,bool restore){
        var files=new Dictionary<string,byte[]>();
        foreach(var pair in Hashes){
            string backup=plan.Original(pair.Key);
            string from=migrate?Path.Combine(plan.InstallDir,pair.Key):backup;
            if(SetupPlan.Fingerprint(from)!=pair.Value)
                throw new InvalidOperationException("The original program files could not be verified. Restore the matching migration backup before continuing.");
            byte[] bytes=File.ReadAllBytes(from);
            if(Integration.Digest(bytes)!=pair.Value)throw new IOException("A program changed during migration.");
            if(migrate)plan.Put(backup,null,bytes);
            if(restore)files.Add(pair.Key,bytes);
        }
        return files;
    }
    internal void RetireBackup(SetupPlan plan){
        foreach(var pair in Hashes)plan.Put(plan.Original(pair.Key),pair.Value,null);
    }

#if !SETUP_NATIVE
    static byte[] SampleBytes(string name)=>Encoding.UTF8.GetBytes("Offline original program "+name);
    static string SampleHash(string name)=>Integration.Digest(SampleBytes(name));
    internal static void Seed(string root){
        Integration.CheckFolder(root);
        if(Directory.Exists(root))return;
        var store=new Catalog(root);
        store.SeedExamples();
        foreach(var profile in store.DetectLegacy())store.Import(profile);
        var plan=new SetupPlan(root);
        foreach(var name in Find("sample").Hashes.Keys)
            File.WriteAllBytes(Path.Combine(plan.InstallDir,name),SampleBytes(name));
        foreach(var p in plan.Profiles){
            string dir=p.Root(root);
            var icon=Integration.IconBytes(p.Icon,p.Accent);
            File.WriteAllBytes(Path.Combine(dir,"Profile.ico"),icon);
            File.WriteAllBytes(Path.Combine(dir,"ChatDual.exe"),SampleBytes("ChatDual.exe"));
            File.WriteAllText(Path.Combine(dir,"profile.integration"),p.Id+"\n"+Integration.Digest(icon)+"\n"+SampleHash("ChatDual.exe")+"\n");
        }
        string programs=Path.Combine(root,"MockWindows","StartMenu");
        Directory.CreateDirectory(programs);
        File.WriteAllText(Path.Combine(programs,"ChatGPT - Choose Profile.shortcut"),"External chooser\nThreadGuard.exe\ncodex://launch\n");
        string desktop=Path.Combine(root,"MockWindows","Desktop");
        Directory.CreateDirectory(desktop);
        foreach(var p in plan.Profiles)File.WriteAllText(Path.Combine(desktop,"ChatGPT "+p.Name+".shortcut"),"External shortcut\n"+p.Id+"\n");
        plan.Value(SetupRegistry.GuardCommand,"",null,SetupRegistry.CommandFor(plan));
        plan.Commit(_=>{});
    }
#endif
}

#if SETUP_NATIVE
// Earlier versions predate the shared setup lock. Do not close an active
// picker, manager, launcher or recovery watcher to make migration proceed.
internal sealed class LegacyLease : IDisposable {
    readonly Stack<Mutex> held=new Stack<Mutex>();
    const string Busy="The earlier profile manager, connection picker or recovery helper is still running. Wait until it finishes and reopen setup. No apps were closed.";
    internal LegacyLease(string root){
        try{
            foreach(var name in new[]{
                @"Local\ChatProfileManager_"+root.ToUpperInvariant().Replace('\\','_'),
                @"Local\Envesko.CodexIsolated.Start.20261220",
                @"Local\Envesko.CodexIsolated.Child.20261220",
                @"Local\Envesko.ChatGPT.Recovery.1"}){
                var gate=new Mutex(false,name);
                bool acquired;
                try{acquired=gate.WaitOne(0);}catch(AbandonedMutexException){acquired=true;}
                if(!acquired){gate.Dispose();throw new InvalidOperationException(Busy);}
                held.Push(gate);
            }
            Check(root);
        }catch{Dispose();throw;}
    }
    internal static void Check(string root){
        string prefix=root+Path.DirectorySeparatorChar;
        foreach(var name in new[]{"ThreadGuard","ProfileManager","ChatDual","Recovery"}){
            foreach(var app in Process.GetProcessesByName(name)){
                using(app){
                    if(app.HasExited)continue;
                    string path;
                    try{path=app.MainModule.FileName;}
                    catch(InvalidOperationException){if(app.HasExited)continue;throw;}
                    if(path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException(Busy);
                }
            }
        }
    }
    public void Dispose(){
        while(held.Count>0){
            var gate=held.Pop();
            gate.ReleaseMutex();gate.Dispose();
        }
    }
}
#endif
