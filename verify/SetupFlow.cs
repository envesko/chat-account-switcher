using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

internal static partial class WindowCheck {
    static void Require(bool ok,string reason){
        if(!ok)throw new InvalidOperationException(reason);
    }
    static int SetupFlow(string output,string mode){
        var directory=AppDomain.CurrentDomain.BaseDirectory;
        var root=Path.Combine(directory,"SetupData");
        var preview=Assembly.LoadFile(Path.Combine(directory,"ProfileSetupPreview.exe"));
        if(Directory.Exists(root) || Directory.Exists(Path.Combine(directory,"MigrationData")) ||
           preview.GetCustomAttribute<AssemblyProductAttribute>()?.Product!="Chat Account Switcher Setup Preview" ||
           !true.Equals(preview.GetType("SetupPayload")?.GetProperty("Preview",Flags|BindingFlags.Static)?.GetValue(null)))
            throw new InvalidOperationException("Setup checks require a new folder and the offline setup preview.");

        if(mode!="setup")return MigrationFlow(preview,output,mode=="migration-cancel");
        var catalog=new Catalog(root);
        var studio=catalog.Add(new Profile{Name="Studio",Desktop=true});
        var folder=studio.Root(root);
        var shared=Path.Combine(root,"ChatGPT Launchers");
        var manager=Path.Combine(shared,"ProfileManager.exe");
        var maintenance=Path.Combine(shared,"ProfileSetup.exe");
        var launcher=Path.Combine(folder,"ChatDual.exe");
        var mock=Path.Combine(root,"MockWindows");
        var data=new[]{Path.Combine(shared,"profiles.json"),Path.Combine(folder,"profile.id"),
            Path.Combine(folder,"Home","sample.txt"),Path.Combine(folder,"DesktopData","sample.txt")};
        File.WriteAllText(data[2],"Studio preferences");
        File.WriteAllText(data[3],"Studio local data");
        var originals=data.ToDictionary(path=>path,File.ReadAllBytes);
        bool HasShortcuts()=>Directory.Exists(mock) && Directory.EnumerateFiles(mock,"*.shortcut",SearchOption.AllDirectories).Any();
        byte[] installed=null;
        void Preserved(){
            Require(originals.All(p=>File.ReadAllBytes(p.Key).SequenceEqual(p.Value)) && catalog.ValidateStorage(studio),
                "The saved profile or its data changed.");
        }
        void Installed(){
            Preserved();
            Require(File.Exists(manager) && File.Exists(maintenance) && File.ReadAllBytes(launcher).SequenceEqual(installed) &&
                HasShortcuts(),"Expected installed programs, profile launcher and simulated shortcuts.");
        }
        DriveSetup(preview,output,11,(step,form,options,Click)=>{
            switch(step){
                case 0:
                    Require(options.Length==3,"Expected the three optional integrations.");
                    foreach(var option in options)option.Checked=true;
                    Click("SetupPage","Install","install");break;
                case 1:
                    installed=File.ReadAllBytes(launcher);
                    Installed();
                    // Only move the inert sample launcher made by this run.
                    File.Move(launcher,Path.Combine(directory,"sample-launcher.before-repair"));
                    Click("SetupResultPage","Back to setup","installed");break;
                case 2:
                    Require(options.Length==3 && options.All(c=>c.Checked),"Setup forgot the selected options.");
                    Click("SetupPage","Repair","repair");break;
                case 3:
                    Installed();
                    Click("SetupResultPage","Try an upgrade","repaired");break;
                case 4:
                    Require(options.Length==3 && options.All(c=>c.Checked),"An upgrade changed the selected options.");
                    Click("SetupPage","Upgrade","upgrade");break;
                case 5:
                    Require(!File.ReadAllBytes(launcher).SequenceEqual(installed),"Upgrade did not update the profile launcher.");
                    installed=File.ReadAllBytes(launcher);
                    Installed();
                    Click("SetupResultPage","Back to setup","upgraded");break;
                case 6:Click("SetupPage","Uninstall...","maintenance");break;
                case 7:
                    Require(form.ActiveControl?.Text=="Cancel" && form.ActiveControl==form.CancelButton &&
                        (form.AcceptButton==null || form.AcceptButton==form.CancelButton),"Removal needs a safe default.");
                    Click("RemovePage","Cancel","confirm");break;
                case 8:
                    Installed();
                    Click("SetupPage","Uninstall...","cancelled");break;
                case 9:Click("RemovePage","Uninstall","uninstall");break;
                case 10:
                    Preserved();
                    Require(!File.Exists(manager) && !File.Exists(maintenance) && !File.Exists(launcher) &&
                        !HasShortcuts(),"Program files or shortcuts remain.");
                    Click("SetupResultPage","Close","removed");break;
                default:throw new InvalidOperationException("Unexpected window after setup completed.");
            }
        });
        Preserved();
        Console.WriteLine("Setup preview passed install, missing launcher repair, upgrade, cancel removal and uninstall. Profile files stayed identical.");
        return 0;
    }

    static int MigrationFlow(Assembly preview,string output,bool cancel){
        var root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MigrationData");
        var catalog=new Catalog(root);
        var shared=Path.Combine(root,"ChatGPT Launchers");
        var mock=Path.Combine(root,"MockWindows");
        var programs=new[]{"ProfileManager.exe","ThreadGuard.exe","ChatDual.exe","Recovery.exe"}
            .Select(name=>Path.Combine(shared,name)).ToArray();
        var receipt=Path.Combine(shared,"setup-state.json");
        var pending=Path.Combine(shared,"setup-pending.json");
        var maintenance=Path.Combine(shared,"ProfileSetup.exe");
        Dictionary<string,byte[]> originals=null;
        byte[] migrated=null;
        void Capture(){
            var profiles=catalog.All;
            Require(profiles.Count==2 && profiles.Any(p=>p.Id=="Personal") && profiles.Any(p=>p.Id=="Business") &&
                profiles.All(catalog.ValidateStorage),"Expected two complete sample profiles.");
            foreach(var p in profiles){
                foreach(string kind in new[]{"Home","DesktopData"}){
                    using(var file=new StreamWriter(File.Open(Path.Combine(p.Root(root),kind,"sample.txt"),FileMode.CreateNew)))
                        file.Write(p.Id+" "+kind);
                }
            }
            originals=Directory.EnumerateFiles(root,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
            Require(programs.All(originals.ContainsKey) && profiles.All(p=>new[]{"ChatDual.exe","profile.integration","Profile.ico"}
                .All(name=>originals.ContainsKey(Path.Combine(p.Root(root),name)))) &&
                Directory.EnumerateFiles(Path.Combine(mock,"Desktop"),"*.shortcut").Count()==2 &&
                Directory.EnumerateFiles(Path.Combine(mock,"StartMenu"),"*.shortcut").Any() &&
                Directory.EnumerateFiles(Path.Combine(mock,"Registry")).Any(),"Incomplete migration sample.");
        }
        void Preserved(bool restored){
            foreach(var file in originals){
                string name=Path.GetFileName(file.Key);
                if(!restored && (name.EndsWith(".exe") || name=="profile.integration" || name=="Profile.ico"))continue;
                Require(File.Exists(file.Key) && File.ReadAllBytes(file.Key).SequenceEqual(file.Value),"Sample file changed: "+file.Key);
            }
            Require(!File.Exists(pending) && File.Exists(maintenance)!=restored && File.Exists(receipt)!=restored,
                "Unexpected setup files in the sample installation.");
            if(restored){
                // The shared installation lock is created only when setup actually applies changes.
                var lease=Path.Combine(shared,"maintenance.lock");
                foreach(var path in Directory.EnumerateFiles(root,"*",SearchOption.AllDirectories))
                    Require(originals.ContainsKey(path) || (!cancel && path==lease && new FileInfo(path).Length==0),
                        "Unexpected file left in the sample installation: "+path);
            }else{
                var launcher=File.ReadAllBytes(Path.Combine(shared,"ChatDual.exe"));
                Require(programs.All(path=>!File.ReadAllBytes(path).SequenceEqual(originals[path])) &&
                    catalog.All.All(p=>File.ReadAllBytes(Path.Combine(p.Root(root),"ChatDual.exe")).SequenceEqual(launcher)),
                    "Expected updated programs and profile launchers.");
            }
        }
        DriveSetup(preview,output,cancel?2:8,(step,form,options,Click)=>{
            bool Heading(string text)=>Children(form).Any(c=>c.Visible && c.Text==text);
            if(step==1 || step==3 || step==5)
                Require(options.Length==2 && options.Any(c=>c.Text=="Create a desktop shortcut" && !c.Checked) &&
                    options.Any(c=>c.Text=="Reopen profiles after updates" && c.Checked) &&
                    Children(form).Any(c=>c.Visible && c.Text.Contains("Thread Guard")),
                    "Expected the existing Thread Guard and unchanged desktop and recovery preferences.");
            if(step==1 || step==6)
                Require(form.ActiveControl?.Text=="Cancel" && form.ActiveControl==form.CancelButton &&
                    (form.AcceptButton==null || form.AcceptButton==form.CancelButton),"Expected Cancel as the safe default.");
            switch(step){
                case 0:Click("SetupPage","Try migration","start");break;
                case 1:
                    Require(Heading("Migrate Chat Account Switcher"),"Expected the migration review.");
                    Capture();
                    Click("SetupPage",cancel?"Cancel":"Migrate","review");break;
                case 2:
                    Require(Heading("Migration complete"),"Migration did not finish.");
                    Preserved(false);
                    migrated=File.ReadAllBytes(Path.Combine(shared,"ChatDual.exe"));
                    Click("SetupResultPage","Try an upgrade","migrated");break;
                case 3:Click("SetupPage","Upgrade","upgrade");break;
                case 4:
                    Preserved(false);
                    Require(!File.ReadAllBytes(Path.Combine(shared,"ChatDual.exe")).SequenceEqual(migrated),
                        "The upgrade did not replace the migrated launcher.");
                    Click("SetupResultPage","Back to setup","upgraded");break;
                case 5:Click("SetupPage","Uninstall...","maintenance");break;
                case 6:
                    Require(Heading("Uninstall this version?"),"Expected a restoration confirmation.");
                    Click("RemovePage","Uninstall","confirm");break;
                case 7:
                    Require(Heading("Original version restored"),"Missing restoration result.");
                    Click("SetupResultPage","Close","restored");break;
                default:throw new InvalidOperationException("Unexpected window after migration completed.");
            }
        });
        Preserved(true);
        Console.WriteLine(cancel?"Cancelled migration left all sample files unchanged.":
            "Migration, upgrade and uninstall restored the original sample programs, profiles and simulated Windows settings.");
        return 0;
    }

    static void DriveSetup(Assembly preview,string output,int count,Action<int,Form,CheckBox[],Action<string,string,string>> visit){
        int step=0;
        Exception failure=null;
        var elapsed=Stopwatch.StartNew();
        // Leave each dialog visible long enough for the optional CIM observer,
        // including the short cancellation path with just two pages.
#if SOCKET_SAMPLE
        const int interval=2500;
#else
        const int interval=150;
#endif
        using(var timer=new Timer{Interval=interval}){
            timer.Tick+=(sender,e)=>{
                timer.Stop();
                try{
                    Require(elapsed.Elapsed.TotalSeconds<45,"Timed out waiting for setup.");
                    var form=Application.OpenForms.Cast<Form>().LastOrDefault(w=>w.Visible && w.Enabled);
                    if(form==null || form.GetType().Name=="SetupProgressPage"){timer.Start();return;}
                    var controls=Children(form).Where(c=>c.Visible).ToArray();
                    Require(!string.IsNullOrWhiteSpace(Client(form).get_accDescription(0)),
                        "Setup must describe the active page to Windows.");
                    foreach(var item in controls.OfType<ButtonBase>())
                        Require(!string.IsNullOrWhiteSpace(Client(item).get_accName(0)),
                            "Setup must expose button and option names to Windows.");
                    var options=controls.OfType<CheckBox>().ToArray();
                    void Click(string page,string action,string shot){
                        var title=Title(form);
                        Console.WriteLine(shot+" | "+title+" | "+form.GetType().Name+" | "+action);
                        Require(form.GetType().Name==page && title=="Chat Account Switcher Setup Preview" && form.AccessibleName==title,
                            "Unexpected window or caption.");
                        form.Update();
                        using(var image=Paint(form,true))image.Save(output+"-"+shot+".png");
                        var button=controls.OfType<Button>().SingleOrDefault(b=>b.Text==action);
                        Require(button!=null && button.Enabled,"Missing action "+action);
                        step++;
                        timer.Start();
                        button.PerformClick();
                    }
                    visit(step,form,options,Click);
                }catch(Exception ex){
                    timer.Stop();
                    failure=new InvalidOperationException("Setup step "+step+" failed.",ex);
                    Application.Exit();
                }
            };
            timer.Start();
            var code=preview.EntryPoint.Invoke(null,new object[]{new string[0]});
            if(failure!=null)throw failure;
            Require((code==null || code.Equals(0)) && step==count,"The preview ended early or returned an error.");
        }
    }
}
