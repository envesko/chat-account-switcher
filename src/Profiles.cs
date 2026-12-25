using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;

// Native launch, WMI and URL delivery are absent from the offline executable.
internal sealed class Profiles {
    readonly Integration links;
    internal readonly Catalog Store;
    internal readonly string BaseDir;
    readonly Func<Profile,IProfile> endpoint;
#if !NATIVE
    readonly Dictionary<string,SampleEndpoint> demo = new Dictionary<string,SampleEndpoint>();
    sealed class SampleEndpoint : IProfile {
        string stamp;
        public Snapshot Inspect() => stamp==null ? new Snapshot(ProfileStatus.Closed) : new Snapshot(ProfileStatus.Running,stamp);
        public bool Launch(){ if(stamp==null)stamp=Guid.NewGuid().ToString("N");return true; }
        public void Stop(){stamp=null;}
        public Snapshot WaitForOpen()=>Inspect();
        public bool Forward(Snapshot expected,string destination)=>expected.Same(Inspect());
    }
    IProfile Example(Profile p) {
        if(!demo.TryGetValue(p.Id,out var e))demo.Add(p.Id,e=new SampleEndpoint());
        return e;
    }
    internal void StopSample(Profile p) => ((SampleEndpoint)Example(p)).Stop();
    internal static void Examples(string path)=>new Catalog(path).SeedExamples();
#endif
    internal Profiles(string baseDir) {
        BaseDir=baseDir;
        Store=new Catalog(baseDir);
#if NATIVE
        links=new Integration(baseDir,false);
        endpoint=p=>new DesktopProfile(p,baseDir);
#else
        links=new Integration(baseDir,true);
        endpoint=Example;
#endif
    }

    internal Profile Current(string id) => Store.All.SingleOrDefault(p=>p.Id==id);
    internal Snapshot Status(Profile p) {
        if(p.Archived || !Store.ValidateStorage(p))return new Snapshot(ProfileStatus.Unavailable);
        return endpoint(p).Inspect();
    }
    internal List<Row> Rows(){
        return Store.Active.Select(p=>new Row(p,Status(p))).ToList();
    }
    internal bool Open(Profile shown) {
        Profile p=Current(shown.Id);
        return p!=null && !p.Archived && p.Name==shown.Name && Store.ValidateStorage(p) &&
            Status(p).Status!=ProfileStatus.Unavailable && endpoint(p).Launch();
    }
    internal Outcome Send(string input,Row shown) {
        if(shown==null)return Outcome.Dismissed;
        var current=Current(shown.Profile.Id);
        if(current==null || current.Archived || current.Name!=shown.Profile.Name || !Store.ValidateStorage(current))
            return Outcome.ProfileChanged;
        return Dispatch.Send(input,shown.State,endpoint(current));
    }
    internal void Import(Profile found) {
        Store.Import(found);
        var added=Current(found.Id);
        try {links.Sync(added);}
        catch { Store.Remove(added.Id);throw; }
    }
    internal Profile Add(Profile draft){
        var saved=Store.Add(draft);
        try {links.Sync(saved);}
        catch { Store.Remove(saved.Id);throw; }
        return saved;
    }
    internal void Save(Profile change) {
        var old=Current(change.Id);
        if(old==null)throw new InvalidOperationException("This profile has changed. Refresh the list and try again.");
        if(change.Archived && !old.Archived)RequireClosed(old);
        Store.Update(change);
        try {links.Sync(Current(change.Id),old);}
        catch { old.Original=change.Original; Store.Update(old);throw; }
    }
    internal void Repair(Profile p) {
        var current=Current(p.Id);
        if(current==null || current.Archived)throw new InvalidOperationException("Select an active profile to repair.");
        links.Sync(current,current);
    }
    internal void Remove(Profile p) {
        var old=Current(p.Id);
        if(old==null || old.Original!=p.Original)throw new InvalidOperationException("This profile has changed. Refresh and try again.");
        RequireClosed(old);
        links.Sync(null,old);
        try { Store.Remove(old.Id); }
        catch { links.Sync(old);throw; }
    }
    void RequireClosed(Profile p){
        if(!p.Archived && Status(p).Status!=ProfileStatus.Closed)
            throw new InvalidOperationException("Close this profile first. Other ChatGPT windows can stay open.");
    }
    internal void Forget(Profile p) {
        if(!Store.CanForget(p))
            throw new InvalidOperationException("The profile folder changed. Refresh the list and try again.");
        // Without a trusted profile folder we cannot use its desktop.pid to
        // establish which window owns it. Never close any running application.
#if NATIVE
        foreach(string name in new[]{"ChatDual","ChatGPT"}){
            var running=System.Diagnostics.Process.GetProcessesByName(name);
            foreach(var process in running)process.Dispose();
            if(running.Length!=0)
                throw new InvalidOperationException("We can’t verify which windows use this folder. Try again when ChatGPT and its launchers have closed.");
        }
#else
        if(endpoint(p).Inspect().Status!=ProfileStatus.Closed)
            throw new InvalidOperationException("Close the sample before forgetting it.");
#endif
        links.ForgetShortcuts(p,()=>Store.Forget(p));
    }
    internal void SetStartup(bool enabled) {
        bool old=Store.StartWithManager;
        links.ManagerStartup(enabled);
        try {Store.StartWithManager=enabled;}
        catch {links.ManagerStartup(old);throw;}
    }
}
internal sealed class Row {
    internal readonly Profile Profile;
    internal readonly Snapshot State;
    internal Row(Profile profile,Snapshot state){Profile=profile;State=state;}
}
