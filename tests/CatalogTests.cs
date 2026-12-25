using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

internal static class CatalogTests {
    static void Assert(bool ok,string reason) {
        if(!ok)throw new Exception("Catalog check failed: "+reason);
    }
    static void Reject<T>(Action action,string reason) where T:Exception {
        try { action(); }catch(T){return;}
        throw new Exception("Catalog accepted "+reason);
    }
    static void Fixture(string path,string marker) {
        Directory.CreateDirectory(Path.Combine(path,"Home"));
        Directory.CreateDirectory(Path.Combine(path,"DesktopData"));
        File.WriteAllText(Path.Combine(path,"profile.id"),marker);
    }

    // Fixtures are confined to a new subtree of the caller's isolated test folder.
    public static void Run(string sandboxPath) {
        string root=Path.Combine(Path.GetFullPath(sandboxPath),"cat-"+Guid.NewGuid().ToString("N").Substring(0,10));
        if(Directory.Exists(root))throw new IOException("Fixture root already exists.");
        var store=new Catalog(root);
        Assert(!store.Configured && store.Active.Count==0 && !Directory.Exists(root),"read has no side effects");
        string first=Path.Combine(root,"Codex Desktop");
        string second=Path.Combine(root,"ChatGPT Second");
        Fixture(first,"Envesko-Codex-Isolated-v1");
        Fixture(second,"wrong marker");
        File.WriteAllText(Path.Combine(first,"DesktopData","keep.txt"),"fixture");
        var personal=store.DetectLegacy().Single();
        Assert(personal.Id=="Personal" && personal.Root(root)==first,"legacy discovery and marker check");
        Reject<InvalidOperationException>(()=>store.Import(new Profile{Id="Business",Name="Business"}),"wrong marker");
        Fixture(second,"Envesko-Chat-Second-v1");
        store.Import(personal);
        var business=store.DetectLegacy().Single();
        store.Import(business);
        Assert(business.Id=="Business" && store.DetectLegacy().Count==0,"idempotent discovery");
        Assert(File.ReadAllText(Path.Combine(first,"DesktopData","keep.txt"))=="fixture","legacy data preserved");
        Assert(Directory.GetFileSystemEntries(first).Length==3,"no new files in legacy root");

        var other=new Catalog(root);
        var third=store.Add(new Profile{Name="  Studio  ",Desktop=true,StartMenu=true,Startup=true,Icon="star",Accent="#1A2B3C"});
        var path=third.Root(root);
        Assert(store.Configured && other.Active.Count==3 && third.Name=="Studio","persistent multi-profile registration");
        Assert(store.ValidateStorage(third) && new DirectoryInfo(path).Parent.Name=="Profiles","independent storage");
        Assert(!Directory.EnumerateFileSystemEntries(Path.Combine(path,"DesktopData")).Any() &&
               !Directory.EnumerateFileSystemEntries(Path.Combine(path,"Home")).Any(),"new storage starts empty");
        foreach(string name in new[]{"..","CON","nul.txt","LPT1","bad/name","end.","bad\\name","  ", "a\u202eb"})
            Reject<ArgumentException>(()=>store.Add(new Profile{Name=name}),"invalid name");
        Reject<ArgumentException>(()=>store.Add(new Profile{Name="Other",Accent="invalid"}),"bad color");
        Reject<ArgumentException>(()=>store.Add(new Profile{Name="Other",Icon="unrecognized"}),"bad icon");
        Reject<InvalidOperationException>(()=>store.Add(new Profile{Name="studio"}),"duplicate name");
        Reject<InvalidDataException>(()=>new Profile{Id="..\\example"}.Root(root),"unsafe identifier");
        Assert(Directory.GetDirectories(Path.Combine(root,"Profiles")).Length==1,"invalid additions leave no storage");

        var stale=other.Active.Single(p=>p.Id==third.Id);
        other.StartWithManager=true;
        third.Name="Work";third.Icon="leaf";third.Accent="#987654";
        store.Update(third);
        Assert(store.StartWithManager && third.Root(root)==path,"rename preserves storage and concurrent settings");
        stale.Archived=true;
        Reject<InvalidOperationException>(()=>other.Update(stale),"stale update");
        var forged=third.Copy();
        forged.Id=business.Id;
        Reject<InvalidOperationException>(()=>store.Update(forged),"mutated identifier");
        third.Archived=true;store.Update(third);
        Assert(other.Active.Count==2 && other.All.Count==3 && store.ValidateStorage(third),"archive retains data");
        third.Archived=false;store.Update(third);
        var loaded=other.Active.Single(p=>p.Id==third.Id);
        Assert(loaded.Name=="Work" && loaded.Desktop && loaded.StartMenu && loaded.Startup &&
               loaded.Icon=="leaf" && loaded.Accent=="#987654","restore preserves preferences");
        store.Remove(third.Id);
        Assert(other.All.Count==2 && store.ValidateStorage(third),"unregister retains storage");
        Reject<InvalidOperationException>(()=>other.Update(loaded),"reinstating an unregistered profile by stale update");

        Parallel.Invoke(()=>store.Add(new Profile{Name="Research"}),()=>other.Add(new Profile{Name="Client"}));
        Assert(store.Active.Count==4 && store.Active.Select(p=>p.Id).Distinct().Count()==4,"concurrent additions");
        string json=Path.Combine(root,"ChatGPT Launchers","profiles.json");
        string raw=File.ReadAllText(json);
        Assert(!raw.Contains("fixture") && !raw.Contains("Marker") && !raw.Contains("Original"),"metadata only");
        File.WriteAllText(json,"{}");
        Reject<InvalidDataException>(()=>store.StartWithManager=false,"overwriting damaged settings");
        Assert(File.ReadAllText(json)=="{}","damaged settings preserved");
        var empty=new Catalog(Path.Combine(root,"empty"));
        empty.Initialize();
        Assert(empty.Configured && empty.All.Count==0,"skip import on first run");
        Console.WriteLine("Catalog checks passed for legacy import, isolation, validation, lifecycle and concurrent writes.");
    }
}
