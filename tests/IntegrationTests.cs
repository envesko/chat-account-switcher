using System;
using System.IO;
using System.Linq;

internal static class IntegrationTests {
    static void Expect(bool value,string problem) {
        if(!value)throw new Exception("Profile integration: "+problem);
    }
    static void Refuses(Action action,string problem) {
        try { action(); } catch(IOException){return;}
        throw new Exception("Profile integration did not reject "+problem);
    }
    internal static void Run(string sandboxPath) {
        string fixture=Path.Combine(sandboxPath,"os-"+Guid.NewGuid().ToString("N").Substring(0,10));
        var catalog=new Catalog(fixture);
        var adapter=new Integration(fixture,true);
#if !NATIVE
        bool blocked=false;
        try {new Integration(fixture,false);}catch(InvalidOperationException){blocked=true;}
        Expect(blocked,"preview could enable the native adapter");
#endif
        var sample=catalog.Add(new Profile { Name="Studio",Icon="coast",Accent="#008375",Desktop=true,StartMenu=true });
        var root=sample.Root(fixture);
        var icon=Path.Combine(root,"Profile.ico");
        var tree=Path.Combine(fixture,"MockWindows");
        string Link(string where,string name)=>Path.Combine(tree,where,"ChatGPT "+name+".shortcut");
        var desktop=Link("Desktop","Studio");
        var menu=Link("StartMenu","Studio");
        var startup=Link("Startup","Studio");
        adapter.Sync(sample);
        Expect(File.Exists(desktop) && File.Exists(menu) && !File.Exists(startup),"initial shortcut selection");
        var initial=File.ReadAllBytes(icon);
        using(var reader=new BinaryReader(new MemoryStream(initial))) {
            Expect(reader.ReadUInt16()==0 && reader.ReadUInt16()==1,"ICO header");
            var count=reader.ReadUInt16();
            for(int index=0;index<count;index++){
                reader.BaseStream.Position=6+16*index;
                int dimension=reader.ReadByte();
                if(dimension==0)dimension=256;
                reader.BaseStream.Position+=7;
                var length=reader.ReadInt32();
                var offset=reader.ReadInt32();
                using(var stream=new MemoryStream(initial,offset,length))
                using(var frame=System.Drawing.Image.FromStream(stream))
                    Expect(frame.Width==dimension && frame.Height==dimension,"invalid ICO frame");
            }
            Expect(count>=3,"missing Windows scaling sizes");
        }
        // Repair a missing file via the same synchronization path as the UI.
        File.Move(menu,menu+".test-backup");
        adapter.Sync(sample,sample);
        Expect(File.Exists(menu),"missing Start menu shortcut not repaired");
        var next=sample.Copy();
        next.Name="Night";
        next.Icon="moon";
        next.Accent="#4F52A8";
        next.Desktop=false;next.Startup=true;
        var newMenu=Link("StartMenu","Night");
        var newStartup=Link("Startup","Night");
        File.WriteAllText(newMenu,"unmanaged");
        Refuses(()=>adapter.Sync(next,sample),"a conflicting user shortcut");
        Expect(File.ReadAllText(newMenu)=="unmanaged" && File.Exists(menu) &&
            File.Exists(desktop) && initial.SequenceEqual(File.ReadAllBytes(icon)),"partial writes on conflict");
        File.Move(newMenu,newMenu+".user");
        adapter.Sync(next,sample);
        Expect(!File.Exists(desktop) && !File.Exists(menu) && File.Exists(newMenu) &&
            File.Exists(newStartup) && !initial.SequenceEqual(File.ReadAllBytes(icon)),"rename or artwork not applied");
        adapter.ManagerStartup(true);
        var manager=Path.Combine(tree,"Startup","Profile Manager - ChatGPT.shortcut");
        Expect(File.Exists(manager) && File.Exists(newStartup),"startup isolation");
        adapter.ManagerStartup(false);
        Expect(!File.Exists(manager) && File.Exists(newStartup),"manager startup toggle");
        var archived=next.Copy();
        archived.Archived=true;
        adapter.Sync(archived,next);
        Expect(!File.Exists(newMenu) && !File.Exists(newStartup) && File.Exists(icon),"archive behavior");
        adapter.Sync(next,archived);
        Expect(File.Exists(newMenu) && File.Exists(newStartup),"restore behavior");
        File.WriteAllText(newMenu,"user replacement");
        adapter.Sync(null,next);
        Expect(File.ReadAllText(newMenu)=="user replacement" && !File.Exists(newStartup) &&
            catalog.ValidateStorage(sample),"removal affected unrelated data");
        Expect(!Directory.EnumerateFiles(fixture,"*.exe",SearchOption.AllDirectories).Any() &&
            !Directory.EnumerateFiles(fixture,"*.lnk",SearchOption.AllDirectories).Any(),"active links in simulation");
        foreach(var motif in new[]{"coast","city","leaf","star","moon","bolt"})
            using(var image=Integration.Avatar(motif,"#32865F",48))
                Expect(image.GetPixel(0,0).A==0 && image.GetPixel(24,24).A==255,"rounded artwork "+motif);
        Console.WriteLine("Simulated shortcut lifecycle, conflict, profile retention and icon checks passed.");
    }
}
