using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

internal static class SetupApp {
    [STAThread] static int Main(string[] args){
        Application.EnableVisualStyles();
        if(args.Length>1 || args.Length==1 && args[0]!="--uninstall")return 2;
        var info=new SetupInfo{Preview=SetupPayload.Preview};
        try{
#if SETUP_NATIVE
            string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Envesko");
            // A second copy at the review screen would keep the same image
            // mapped even after the first uninstaller has finished.
            var file=System.Reflection.Assembly.GetExecutingAssembly().Location.ToUpperInvariant();
            var key=Integration.Digest(System.Text.Encoding.UTF8.GetBytes(file));
            using var instance=new Mutex(false,@"Local\Envesko.ProfileSetup."+key,out bool first);
            if(!first)return 3;
            var payload=new SetupPayload();
#else
            string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"SetupData");
            var payload=new SetupPayload();
#endif
            bool remove=args.Length==1;
            while(true){
                var service=new SetupService(root,payload);
                info=service.Inspect();
#if !SETUP_NATIVE
                // The preview can exercise a second release without another download.
                if(info.Downgrade && info.Previous==SetupPayload.NextDemo){payload=new SetupPayload(SetupPayload.NextDemo);continue;}
#endif
                var action=SetupAction.Remove;
                SetupOptions options=info.Options;
                if(!remove || !info.Installed || info.Downgrade || info.Interrupted){
                    if(remove && !info.Installed && !info.Interrupted)return 0;
                    using(var page=new SetupPage(info,Style.Desktop())){
                        var choice=page.ShowDialog();
#if !SETUP_NATIVE
                        if(choice==DialogResult.Yes){
                            root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MigrationData");
                            LegacyBuild.Seed(root);
                            continue;
                        }
#endif
                        if(choice!=DialogResult.OK)return 0;
                        action=page.Selected;
                        options=page.Options;
                    }
                }
                if(action==SetupAction.Remove){
                    using(var confirm=new RemovePage(info,Style.Desktop())){
                        if(confirm.ShowDialog()!=DialogResult.OK){
                            if(remove)return 0;
                            continue;
                        }
                    }
                }
                remove=false;
                Exception failure=null;
                using(var progress=new SetupProgressPage(info,action,Style.Desktop())){
                    progress.Shown+=(sender,e)=>{
                        var worker=new Thread(()=>{
                            try{service.Apply(info,action,options,progress.Report);}
                            catch(Exception ex){failure=ex;}
                            finally{if(!progress.IsDisposed)progress.BeginInvoke(new Action(progress.Finish));}
                        });
                        worker.SetApartmentState(ApartmentState.STA);
                        worker.Start();
                    };
                    progress.ShowDialog();
                }
                info.Options=options;
                using(var result=new SetupResultPage(info,action,failure==null?null:Message(failure),Style.Desktop())){
                    var response=result.ShowDialog();
                    if(failure!=null)return 1;
                    if(response==DialogResult.Retry)continue;
#if SETUP_NATIVE
                    if(response==DialogResult.OK && action!=SetupAction.Remove && action!=SetupAction.Recover){
                        using(var app=Process.Start(new ProcessStartInfo(Path.Combine(service.Folder,"ProfileManager.exe")){
                            WorkingDirectory=service.Folder,UseShellExecute=false})){ }
                    }
#else
                    if(response==DialogResult.Yes){payload=new SetupPayload(SetupPayload.NextDemo);continue;}
#endif
                }
                return 0;
            }
        }catch(Exception ex){
            using(var page=new SetupResultPage(info,SetupAction.Install,Message(ex),Style.Desktop()))page.ShowDialog();
            return 1;
        }
    }
    static string Message(Exception error){
        if(error is InvalidOperationException)return error.Message;
        if(error is InvalidDataException || error is ArgumentException)
            return "Setup couldn’t read the installation record or profile list. Keep the existing folders and check the saved settings before retrying.";
        return "Check that the installation folder and shortcut locations are available and writable, then run setup again.";
    }
}
