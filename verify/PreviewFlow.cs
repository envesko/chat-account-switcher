using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

// Run the extracted demo's real entry point and modal dialogs on the test desktop.
internal static partial class WindowCheck {
    static int PreviewFlow(string output){
        var directory=AppDomain.CurrentDomain.BaseDirectory;
        var data=Path.Combine(directory,"PreviewData");
        if(Directory.Exists(data))throw new Exception("The preview needs a fresh test folder.");
        var demo=Assembly.LoadFile(Path.Combine(directory,"ProfileManagerPreview.exe"));
        if(demo.GetType("Profiles+SampleEndpoint")==null || demo.GetType("ThreadGuard")!=null)
            throw new Exception("Expected the offline demo.");
        var catalog=new Catalog(data);
        var targets=new[]{"Registration","ManagerWindow","Preferences","Registration","Preferences",
            "ManagerWindow","ManagerWindow","Chooser","ManagerWindow","Editor","Options","ManagerWindow",
            "Preferences","SetupGuide","Registration","SetupGuide","Editor","Options","Editor","SetupGuide",
            "ConnectionCheck","ConnectionCheck","SetupGuide","Preferences","ManagerWindow"};
        var checking=new Stopwatch();
        var settings=Path.Combine(data,"ChatGPT Launchers","profiles.json");
        byte[] saved=null;
        int step=0;
        Exception failure=null;
#if SOCKET_SAMPLE
        const int interval=400;
#else
        const int interval=160;
#endif
        using(var timer=new Timer{Interval=interval}){
            timer.Tick+=(sender,e)=>{
                timer.Stop();
                var f=Application.OpenForms.Cast<Form>().LastOrDefault(w=>w.Visible && w.Enabled);
                try{
                    if(f==null || step>=targets.Length || f.GetType().Name!=targets[step])
                        throw new Exception("Unexpected window at step "+step+": "+f?.GetType().Name);
                    var controls=Children(f).ToArray();
                    Button Button(string name)=>controls.OfType<Button>().Single(b=>b.Text==name && b.Enabled);
                    // Wait for initial and refreshed sample results without blocking the UI thread.
                    if(targets[step]=="ConnectionCheck"){
                        if(!controls.OfType<Button>().Any(b=>b.Text=="Check again" && b.Enabled && b.Visible)){
                            if(checking.ElapsedMilliseconds>=5000)throw new TimeoutException("Sample connection check did not finish.");
                            timer.Start();
                            return;
                        }
                        var status=controls.OfType<Label>().Single(l=>l.Name=="packageStatus");
                        if(!status.Visible || status.Text!="Compatible")throw new Exception("Missing sample package status.");
                    }
                    var switches=controls.OfType<CheckBox>().ToArray();
                    void Require(bool ok){if(!ok)throw new Exception("Unexpected preview state at step "+(step-1));}
                    void Next(string name){
                        var button=Button(name);
                        timer.Start();
                        button.PerformClick();
                    }
                    switch(step++){
                        case 0:
                            Require(Title(f)=="Chat Account Switcher Preview");
                            switches.Single(c=>c.Text=="Business").Checked=false;
                            Next("Import selected");break;
                        case 1:
                            Require(catalog.Active.Single().Name=="Personal");
                            Next("Settings");break;
                        case 2:
                            switches.Single().Checked=true;
                            Next("Import existing profiles");break;
                        case 3:
                            Require(switches.Single().Text=="Business");
                            f.Update();
                            using(var picture=Paint(f,true))picture.Save(output+"-remaining.png");
                            Next("Skip");break;
                        case 4:
                            Require(switches.Single().Checked && !catalog.StartWithManager);
                            Next("Cancel");break;
                        case 5:
                            Require(!catalog.StartWithManager && catalog.Active.Count==1 &&
                                !Directory.EnumerateFiles(data,"*.shortcut",SearchOption.AllDirectories).Any());
                            Next("Personal");break;
                        case 6:Next("Try reconnecting");break;
                        case 7:
                            Require(Title(f)=="Sample Connection" && f.ActiveControl==f.CancelButton);
                            Next("Personal");break;
                        case 8:
                            Require(controls.Any(c=>c.Text=="Simulated reconnect to Personal."));
                            Next("Add profile");break;
                        case 9:
                            controls.OfType<TextBox>().Single().Text="Studio";
                            Next("Next");break;
                        case 10:Next("Create profile");break;
                        case 11:
                            Require(catalog.Active.Any(p=>p.Name=="Studio") && Button("Studio").Visible &&
                                !catalog.StartWithManager && !Directory.EnumerateFiles(data,"*.lnk",SearchOption.AllDirectories).Any());
                            saved=File.ReadAllBytes(settings);
                            Next("Settings");break;
                        case 12:
                            switches.Single().Checked=true;
                            Next("Setup guide");break;
                        case 13:
                            f.Update();
                            using(var picture=Paint(f,true))picture.Save(output+"-guide.png");
                            Next("Business");break;
                        case 14:
                            Require(switches.Single().Text=="Business");
                            Next("Skip");break;
                        case 15:
                            Require(Button("Business").Visible && saved.SequenceEqual(File.ReadAllBytes(settings)));
                            Next("Use another name");break;
                        case 16:
                            controls.OfType<TextBox>().Single().Text="Consulting";
                            Next("Next");break;
                        case 17:Next("Back");break;
                        case 18:
                            Require(controls.OfType<TextBox>().Single().Text=="Consulting");
                            Next("Cancel");break;
                        case 19:
                            Require(Button("Business").Visible && catalog.All.Count==2 && saved.SequenceEqual(File.ReadAllBytes(settings)));
                            checking.Restart();
                            Next("Connection check");break;
                        case 20:
                            f.Update();
                            using(var picture=Paint(f,true))picture.Save(output+"-check.png");
                            checking.Restart();
                            Next("Check again");break;
                        case 21:Next("Close");break;
                        case 22:Next("Done");break;
                        case 23:
                            Require(switches.Single().Checked && !catalog.StartWithManager);
                            Next("Cancel");break;
                        case 24:
                            Require(Button("Personal").Visible && Button("Studio").Visible &&
                                saved.SequenceEqual(File.ReadAllBytes(settings)) && !catalog.StartWithManager &&
                                !Directory.EnumerateFiles(data,"*.lnk",SearchOption.AllDirectories).Any());
                            f.Close();break;
                    }
                }catch(Exception ex){
                    failure=ex;
                    timer.Stop();
                    Application.Exit();
                }
            };
            timer.Start();
            var result=(int)demo.EntryPoint.Invoke(null,null);
            if(failure!=null)throw failure;
            if(result!=0 || step!=targets.Length)throw new Exception("Demo ended at step "+step);
        }
        Console.WriteLine("Extracted preview passed. Selective import, startup cancellation, simulated reconnect, profile creation, skipped profile import, guide cancellation and sample connection recheck verified.");
        return 0;
    }
}
