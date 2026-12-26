using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Windows.Forms;
using System.Management;
using System.Text.RegularExpressions;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

// The update snapshot contains only stable IDs, names and verified package versions.
// It never stores user data paths or session state.
internal static class RecoveryPlan {
    internal sealed class Target {
        internal readonly string Id, Name, Version;
        internal Target(Profile p,string version){Id=p.Id;Name=p.Name;Version=version;}
    }
    internal static bool Package(string s)=>s!=null &&
        Regex.IsMatch(s,@"\AOpenAI\.Codex_\d+\.\d+\.\d+\.\d+_(x64|arm64)__2p2nqsd0c76g0\z");
    internal static bool Upgrade(IList<Target> targets,string package){
        if(targets.Count==0 || !Package(package) || !Version.TryParse(package.Split('_')[1],out var next))return false;
        return targets.All(t=>Version.TryParse(t.Version.Split('_')[1],out var previous) && next>previous);
    }
    internal static List<Target> Capture(IEnumerable<Profile> profiles,Func<string,string> verifiedVersion){
        var targets=new List<Target>();
        foreach(var p in profiles){
            if(p.Archived)continue;
            string version=verifiedVersion(p.Id);
            if(Package(version))targets.Add(new Target(p,version));
        }
        return targets;
    }

    // A still-running renderer is safe only when its entire ChatGPT process
    // tree belongs to a verified window of the updated desktop app.
    internal sealed class DesktopProcesses {
        readonly Dictionary<int,int> parents=new Dictionary<int,int>();
        readonly Dictionary<int,string> images=new Dictionary<int,string>();
        internal void Add(int pid,int parent,string image,string command){
            parents.Add(pid,command!=null && command.Contains(" --type=")?parent:0);
            images.Add(pid,string.IsNullOrEmpty(command)?null:image);
        }
        internal bool AllReady(IDictionary<int,string> verified){
            foreach(var pair in images){
                int root=pair.Key;
                for(int depth=0;;depth++){
                    if(depth>=parents.Count || !parents.TryGetValue(root,out int parent))return false;
                    if(parent==0)break;
                    root=parent;
                }
                if(string.IsNullOrEmpty(pair.Value) || !verified.TryGetValue(root,out string exe) ||
                    !string.Equals(exe,pair.Value,StringComparison.OrdinalIgnoreCase))return false;
            }
            return true;
        }
    }

    // Keep order stable even when profiles change during an update. Revalidate
    // membership before both the compatibility check and the actual launch.
    internal static bool Execute(IList<Target> targets,Func<string> next,Func<string,bool> stable,
        Func<string,bool> enabled,Func<bool> cancelled,
        Func<Target,string,bool,Step> perform,Action<int,Step> report,Func<string,string,bool> alreadyOpen=null){
        if(targets.Count==0 || cancelled())return false;
        string version=next();
        if(cancelled() || !Upgrade(targets,version) ||
           !stable(version) || cancelled())return false;
        report(0,Step.Ready);
        for(int i=0;i<targets.Count;i++){
            var target=targets[i];
            foreach(bool check in new[]{true,false}){
                if(cancelled())return false;
                if(!enabled(target.Id)){report(i+1,Step.Skipped);break;}
                if(alreadyOpen!=null && alreadyOpen(target.Id,version)){report(i+1,Step.Ready);break;}
                report(i+1,check?Step.Checking:Step.Opening);
                if(cancelled())return false;
                var result=perform(target,version,check);
                if(cancelled())return false;
                if(result==Step.Skipped){report(i+1,Step.Skipped);break;}
                if(result!=Step.Ready)return false;
                if(!check)report(i+1,Step.Ready);
            }
        }
        return !cancelled();
    }
}

// An MSIX start names a file, not a product. Keep no path and take no action
// until the same deployment reports the exact new package for this account.
internal sealed class Deployment {
    internal const string Family="OpenAI.Codex_2p2nqsd0c76g0";
    internal enum Kind { StoreStart, StoreFinish, FileStart, FileFinish, Stop }
    internal readonly Kind Type;
    internal readonly DateTime When;
    internal readonly string Package;
    readonly Guid activity;
    static readonly TimeSpan Lifetime=TimeSpan.FromSeconds(150);
    internal static readonly Deployment Stop=new Deployment(Kind.Stop,DateTime.MinValue);
    Deployment(Kind type,DateTime when,Guid activity=default,string package=null){
        Type=type;When=when;this.activity=activity;Package=package;
    }
    internal static Deployment Parse(int id,string op,string target,DateTime when,Guid? activity){
        if(id==603 && op=="20" && target==Family)return new Deployment(Kind.StoreStart,when);
        if(id==400 && op=="6" && RecoveryPlan.Package(target))return new Deployment(Kind.StoreFinish,when,package:target);
        if(op!="1" || activity.GetValueOrDefault()==Guid.Empty)return null;
        if(id==603 && target!=null && target.EndsWith(".msix",StringComparison.OrdinalIgnoreCase))
            return new Deployment(Kind.FileStart,when,activity.Value);
        if(id==400 && RecoveryPlan.Package(target))return new Deployment(Kind.FileFinish,when,activity.Value,target);
        return null;
    }
    internal bool Matches(Deployment end){
        if(end.When<When || end.When-When>Lifetime)return false;
        return (Type==Kind.StoreStart && end.Type==Kind.StoreFinish) ||
            (Type==Kind.FileStart && end.Type==Kind.FileFinish && activity==end.activity);
    }

    internal sealed class PendingFiles {
        readonly Dictionary<Guid,(Deployment Start,List<RecoveryPlan.Target> Targets)> pending=
            new Dictionary<Guid,(Deployment,List<RecoveryPlan.Target>)>();
        internal bool Active(DateTime now){
            foreach(var id in pending.Where(p=>now-p.Value.Start.When>Lifetime).Select(p=>p.Key).ToArray())
                pending.Remove(id);
            return pending.Count>0;
        }
        internal void Remember(Deployment start,List<RecoveryPlan.Target> targets){
            if(start.Type!=Kind.FileStart || targets.Count==0 || pending.Count>=32 || pending.ContainsKey(start.activity))return;
            pending.Add(start.activity,(start,targets));
        }
        internal List<RecoveryPlan.Target> Complete(Deployment end,Func<string> registered){
            if(end.Type!=Kind.FileFinish || !pending.TryGetValue(end.activity,out var entry))return null;
            pending.Remove(end.activity);
            if(!entry.Start.Matches(end) || !RecoveryPlan.Upgrade(entry.Targets,end.Package) ||
               registered()!=end.Package)return null;
            return entry.Targets;
        }
    }
}

internal static class Recovery {
    const string Channel="Microsoft-Windows-AppXDeploymentServer/Operational";
    static readonly string BaseDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Envesko");
    static List<Profile> Active()=>new Catalog(BaseDir).Active;
    static Profile Current(string id)=>Active().SingleOrDefault(p=>p.Id==id);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern int GetPackageFamilyName(IntPtr process,ref uint length,StringBuilder name);
    static string CheckedRoot(Profile profile){
        if(!new Catalog(BaseDir).ValidateStorage(profile))throw new IOException();
        return profile.Root(BaseDir);
    }
    static readonly string Log=Path.Combine(BaseDir,"ChatGPT Launchers","recovery.log");
    static readonly BlockingCollection<Deployment> Events=new BlockingCollection<Deployment>();
    static void Note(string s){try{File.AppendAllText(Log,DateTime.UtcNow.ToString("o")+" "+s+Environment.NewLine);}catch(IOException){}}
    static Deployment Decode(EventRecord r) {
        var p=r.Properties;
        if(p.Count<2 || !r.TimeCreated.HasValue)return null;
        string op=Convert.ToString(p[0].Value), target=Convert.ToString(p[1].Value);
        return Deployment.Parse(r.Id,op,target,r.TimeCreated.Value.ToUniversalTime(),op=="1"?r.ActivityId:null);
    }
    static void Receive(object sender,EventRecordWrittenEventArgs e){
        if(e.EventException!=null){Note("event subscription failed");Events.Add(Deployment.Stop);return;}
        using(var r=e.EventRecord){
            var msg=Decode(r);
            if(msg!=null)Events.Add(msg);
        }
    }
    class Live {
        public Process App;
        public string PackageName;

        public bool At(DateTime when){
            return App.StartTime.ToUniversalTime()<=when && (!App.HasExited || App.ExitTime.ToUniversalTime()>=when);
        }
    }
    static Live Inspect(Profile profile){
        var root=CheckedRoot(profile);
        var file=Catalog.DesktopState(root);
        if(!File.Exists(file) || (File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)return null;
        string stamp=File.ReadAllText(file).Trim();
        int id;
        if(!int.TryParse(stamp.Split(' ')[0],out id)||id<=0)return null;
        Process p;
        try{p=Process.GetProcessById(id);}catch(ArgumentException){return null;}
        bool keep=false;
        try{
            if(p.HasExited || p.ProcessName!="ChatGPT" || stamp!=id+" "+p.StartTime.ToUniversalTime().Ticks)return null;
            uint length=256;
            var family=new StringBuilder((int)length);
            if(GetPackageFamilyName(p.Handle,ref length,family)!=0 || family.ToString()!=Deployment.Family)return null;
            string exe=p.MainModule.FileName;
            string pkg=Directory.GetParent(Path.GetDirectoryName(exe)).Name;
            if(!RecoveryPlan.Package(pkg)|| !exe.EndsWith("\\"+pkg+@"\app\ChatGPT.exe",StringComparison.OrdinalIgnoreCase))return null;
            using(var query=new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE ProcessId="+id))
            using(var rows=query.Get())
            foreach(ManagementObject row in rows){
                if((string)row["CommandLine"]!="\""+exe+"\" --user-data-dir=\""+Path.Combine(root,"DesktopData")+"\"")return null;
                keep=true;
                return new Live{App=p,PackageName=pkg};
            }
            return null;
        }finally{if(!keep)p.Dispose();}
    }
    static string Registered(){
        string ps=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
        var info=new ProcessStartInfo(ps,"-NoProfile -NonInteractive -Command \"$p=Get-AppxPackage OpenAI.Codex; if($p.Status -eq 'Ok' -and $p.SignatureKind -eq 'Store'){$p.PackageFullName}\""){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
        using(var p=Process.Start(info))return ReadRegistration(p,10000);
    }
    internal static string ReadRegistration(Process probe,int timeoutMs){
        if(probe==null)return null;
        var output=probe.StandardOutput.ReadToEndAsync();
        if(!probe.WaitForExit(timeoutMs)){
            // This is the read-only package query we started, never Desktop.
            try{probe.Kill();probe.WaitForExit(1500);}
            catch(InvalidOperationException){} // Exited between the wait and Kill.
            catch(System.ComponentModel.Win32Exception){}
            return null;
        }
        return probe.ExitCode==0 && output.Wait(1000)?output.Result.Trim():null;
    }
    static bool Ready(Live live,Profile profile,string version){
        return live.PackageName==version && live.App.MainWindowHandle!=IntPtr.Zero && live.App.Responding &&
            TaskbarProfile.Read(live.App.MainWindowHandle,5)==TaskbarProfile.AppId(profile.Id);
    }
    static bool AlreadyOpen(string id,string version){
        var profile=Current(id);
        if(profile==null)return false;
        try{
            var live=Inspect(profile);
            if(live==null)return false;
            using(live.App)return Ready(live,profile,version);
        }catch(Exception e) when(WindowChanging(e)){
            // The launcher serializes requests and verifies the process again.
            return false;
        }
    }
    static bool WindowChanging(Exception e)=>e is InvalidOperationException ||
        e is System.ComponentModel.Win32Exception || e is COMException ||
        e is FileNotFoundException || (e is IOException && (e.HResult&65535)==32);
    static bool Settled(string version){
        var processes=new RecoveryPlan.DesktopProcesses();
        foreach(var row in AccountProcesses.Desktop())
            processes.Add(Convert.ToInt32(row["ProcessId"]),Convert.ToInt32(row["ParentProcessId"]),
                row["ExecutablePath"] as string,row["CommandLine"] as string);
        var verified=new Dictionary<int,string>();
        foreach(var profile in Active()){
            if(cancel)return false;
            try{
                if(!File.Exists(Catalog.DesktopState(profile.Root(BaseDir))))continue;
                var live=Inspect(profile);
                if(live!=null)using(live.App){
                    if(Ready(live,profile,version))verified.Add(live.App.Id,live.App.MainModule.FileName);
                }
            }catch(Exception e) when(WindowChanging(e) || e is IOException){
                // A window can disappear mid-scan. Its process stays unverified until the next scan.
            }
        }
        return processes.AllReady(verified);
    }
    static void RunLauncher(string root,bool check){
        string exe=Path.Combine(root,"ChatDual.exe");
        foreach(string file in new[]{root,exe})
            if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new IOException();
        var start=new ProcessStartInfo(exe,check?"--check":""){WorkingDirectory=root,UseShellExecute=false};
        using(var p=Process.Start(start)){
            if(!p.WaitForExit(LaunchTiming.BootstrapMs)||p.ExitCode!=0)throw new InvalidOperationException();
        }
    }
    static volatile bool cancel;
    static RecoveryWindow dialog;
    static void ShowStep(Action<RecoveryWindow> change){
        var window=dialog;
        if(window!=null && !window.IsDisposed && window.IsHandleCreated)
            window.BeginInvoke(new Action(()=>change(window)));
    }
    static bool Wait(Func<bool> ready,int seconds){
        var clock=Stopwatch.StartNew();
        while(!cancel && clock.Elapsed.TotalSeconds<seconds){
            if(ready())return true;
            Thread.Sleep(500);
        }
        return false;
    }
    static Step Restore(RecoveryPlan.Target target,string version,bool check){
        var profile=Current(target.Id);
        if(cancel)return Step.Incomplete;
        if(profile==null)return Step.Skipped;
        string root=CheckedRoot(profile);
        string note=Path.Combine(root,"launch-status.txt");
        string marker=Path.Combine(root,"compatible-package.txt");
        Note(check?"Checking profile storage isolation":"Opening an isolated profile");
        var started=DateTime.UtcNow;
        if(cancel)return Step.Incomplete;
        RunLauncher(root,check);
        // The packaged child can queue behind another profile's cold start.
        return Wait(()=>{
            try{
                if(AlreadyOpen(target.Id,version))return true;
                if(!File.Exists(note) || File.GetLastWriteTimeUtc(note)<started)return false;
                string status=File.ReadAllText(note);
                if(status.Contains(" blocked "))throw new InvalidOperationException();
                return check && status.Contains("compatibility-verified") && File.Exists(marker) &&
                    File.ReadAllText(marker)=="isolation-dual-v1/"+version;
            }catch(IOException ex) when((ex.HResult&65535)==32){
                return false; // The launcher is still writing the status or PID.
            }
        },check?LaunchTiming.CheckSeconds:LaunchTiming.WindowSeconds)?Step.Ready:Step.Incomplete;
    }
    static void ShowRecovery(List<RecoveryPlan.Target> before,Deployment update){
        cancel=false;
        using(dialog=new RecoveryWindow(before.Select(t=>t.Name).ToArray(),Style.Desktop())){
            dialog.StopRequested+=()=>cancel=true;
            dialog.Shown+=(s,e)=>System.Threading.Tasks.Task.Run(()=>{
                bool ok=false;
                try{
                    ok=RecoveryPlan.Execute(before,()=>{
                        if(update.Type==Deployment.Kind.FileFinish)return update.Package;
                        string pkg=null;
                        Wait(()=>{
                            if(!Events.TryTake(out var evt,400))return false;
                            if(evt==Deployment.Stop)return true;
                            if(update.Matches(evt)){pkg=evt.Package;return true;}
                            return false;
                        },150);
                        return pkg;
                    },version=>{
                        Note("Waiting for the updated package to settle...");
                        Thread.Sleep(3000);
                        if(cancel || Registered()!=version)return false;
                        bool warned=false;
                        return Wait(()=>{
                            if(Settled(version))return true;
                            if(!warned){ShowStep(w=>w.WaitingForExit());warned=true;}
                            return false;
                        },90);
                    },id=>Current(id)!=null,()=>cancel,Restore,(row,state)=>ShowStep(w=>w.Report(row,state)),AlreadyOpen);
                }catch(Exception ex){Note("Stopped: "+ex.GetType().Name);}
                Note(ok?"Restored":cancel?"Cancelled":"Recovery incomplete");
                ShowStep(w=>w.Complete(ok));
            });
            Application.Run(dialog);
        }
        dialog=null;
    }
    const string Query="*[System[(EventID=603 or EventID=400)]]";
    static void Forget(Dictionary<string,Live> tracked,string id) {
        tracked[id].App.Dispose();
        tracked.Remove(id);
    }
    static void Refresh(Dictionary<string,Live> tracked,IList<Profile> profiles){
        var ids=new HashSet<string>(profiles.Select(p=>p.Id),StringComparer.Ordinal);
        foreach(var id in tracked.Keys.Where(id=>!ids.Contains(id)).ToArray())Forget(tracked,id);
        foreach(var p in profiles){
            try{
                Live previous;
                if(tracked.TryGetValue(p.Id,out previous) && !previous.App.HasExited)continue;
                var found=Inspect(p);
                if(found!=null){
                    if(previous!=null)Forget(tracked,p.Id);
                    tracked.Add(p.Id,found);
                    Note("Tracking an isolated window");
                }else if(previous!=null && DateTime.UtcNow-previous.App.ExitTime.ToUniversalTime()>=TimeSpan.FromSeconds(12)){
                    // A late registration event can precede the process exit.
                    Forget(tracked,p.Id);
                }
            }catch(Exception ex){
                if(tracked.ContainsKey(p.Id))Forget(tracked,p.Id);
                Note("Tracking unavailable: "+ex.GetType().Name);
            }
        }
    }
    static void MonitorProfiles(){
        var tracked=new Dictionary<string,Live>(StringComparer.Ordinal);
        var files=new Deployment.PendingFiles();
        DateTime idle=DateTime.UtcNow;
        using(var watcher=new EventLogWatcher(new EventLogQuery(Channel,PathType.LogName,Query))){
            watcher.EventRecordWritten+=Receive;watcher.Enabled=true;
            Note("Listening for package registration");
            try{
                while(true){
                    Refresh(tracked,Active());
                    if(tracked.Count>0)idle=DateTime.UtcNow;
                    if(!files.Active(DateTime.UtcNow) && DateTime.UtcNow-idle>TimeSpan.FromMinutes(2))break;
                    if(!Events.TryTake(out var evt,2000))continue;
                    if(evt==Deployment.Stop)break;
                    List<RecoveryPlan.Target> before;
                    if(evt.Type==Deployment.Kind.FileFinish){
                        before=files.Complete(evt,Registered);
                        if(before==null)continue;
                    }else{
                        if(evt.Type==Deployment.Kind.StoreFinish)continue;
                        var profiles=Active();
                        Refresh(tracked,profiles);
                        before=RecoveryPlan.Capture(profiles,id=>
                            tracked.TryGetValue(id,out var live) && live.At(evt.When)?live.PackageName:null);
                        if(before.Count==0)continue;
                        if(evt.Type==Deployment.Kind.FileStart){files.Remember(evt,before);continue;}
                    }
                    files=new Deployment.PendingFiles();
                    Note("Registration started for "+before.Count+" active profiles");
                    ShowRecovery(before,evt);
                    foreach(var id in tracked.Keys.ToArray())Forget(tracked,id);
                    idle=DateTime.UtcNow;
                }
            }finally{foreach(var live in tracked.Values)live.App.Dispose();}
        }
    }
    static int Verify(){
        string current=Registered();
        if(!RecoveryPlan.Package(current))return 1;
        using(var watcher=new EventLogWatcher(new EventLogQuery(Channel,PathType.LogName,Query))){
            watcher.EventRecordWritten+=Receive; watcher.Enabled=true;
        }
        using(var reader=new EventLogReader(new EventLogQuery(Channel,PathType.LogName,Query){ReverseDirection=true})){
            var completions=new List<Deployment>();
            bool start=false;
            for(int n=0;n<500;n++){
                using(var e=reader.ReadEvent()){
                    if(e==null)break;
                    var value=Decode(e);
                    if(value==null)continue;
                    if(value.Package==current)completions.Add(value);
                    else if(completions.Any(value.Matches)){start=true;break;}
                }
            }
            Console.WriteLine("Registration and completion events matched: "+start);
            if(!start)return 2;
        }
        int confirmed=0;
        foreach(var profile in Active()){
            var live=Inspect(profile);
            if(live!=null){confirmed++;live.App.Dispose();}
        }
        Console.WriteLine("Verified running profiles: "+confirmed);
        return 0;
    }
    [STAThread] static int Main(string[] args){
        try{
            using var maintenance=Catalog.UseInstallation(BaseDir);
            if(File.Exists(Path.Combine(BaseDir,"ChatGPT Launchers","recovery.off")))return 0;
            if(args.Length==1 && args[0]=="--verify")return Verify();
            if(args.Length!=0)return 1;
            bool first;
            using(var mutex=new Mutex(true,@"Local\Envesko.ChatGPT.Recovery.1",out first)){
                if(!first)return 0;
                Application.EnableVisualStyles();
                MonitorProfiles();
            }
            return 0;
        }catch(Exception ex){Note("Watcher stopped: "+ex.GetType().Name);return 9;}
    }
}
