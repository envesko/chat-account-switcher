using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal sealed class DesktopProfile : IProfile {
    const string Family="OpenAI.Codex_2p2nqsd0c76g0";
    readonly string root,launcher,marker,ui,home;
    readonly string baseDir,id;
    readonly Func<bool> anyLauncherOrDesktop;
    DateTime requested;
    internal DesktopProfile(Profile profile,string baseDir,Func<bool> anyLauncherOrDesktop=null){
        this.baseDir=baseDir;
        this.id=profile.Id;
        this.anyLauncherOrDesktop=anyLauncherOrDesktop ?? AccountProcesses.AnyLauncherOrDesktop;
        root=profile.Root(baseDir);
        launcher=Path.Combine(root,"ChatDual.exe");
        marker=profile.Marker;
        ui=Path.Combine(root,"DesktopData");
        home=Path.Combine(root,"Home");
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern int GetPackageFamilyName(IntPtr process,ref uint length,StringBuilder name);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int command);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern bool FlashWindow(IntPtr window,bool invert);

    static bool Regular(string path,bool directory=false){
        var flags=File.GetAttributes(path);
        return (flags&FileAttributes.ReparsePoint)==0 && ((flags&FileAttributes.Directory)!=0)==directory;
    }
    bool ValidRoot(){
        var catalog=new Catalog(baseDir);
        var entry=catalog.Active.Find(p=>p.Id==id);
        if(entry==null || !catalog.ValidateStorage(entry))return false;
        string profile=Path.Combine(root,"profile.id");
        return Regular(Path.GetDirectoryName(root),true) && Regular(root,true) && Regular(home,true) &&
               Regular(ui,true) && Regular(profile) && File.ReadAllText(profile)==marker && Regular(launcher);
    }
    // The PID file is a hint. Confirm the package, start time and exact isolated
    // storage directory before offering either profile as a return destination.
    Snapshot Inspect(out Process verified){
        verified=null;
        Process proc=null;
        var closed=new Snapshot(ProfileStatus.Closed);
        var unavailable=new Snapshot(ProfileStatus.Unavailable);
        try {
            if(!ValidRoot())return unavailable;
            string pidFile=Catalog.DesktopState(root);
            // An interrupted launch can leave only part of the stamp. Do not
            // guess its owner or allow removal while the child could be alive.
            Snapshot Unverified(Snapshot normal){
                if(!pidFile.EndsWith(".pending",StringComparison.Ordinal))return normal;
                return anyLauncherOrDesktop()?unavailable:closed;
            }
            if(!File.Exists(pidFile))return Unverified(closed);
            if(!Regular(pidFile))return unavailable;
            string saved=File.ReadAllText(pidFile).Trim();
            if(!int.TryParse(saved.Split(' ')[0],out int id)||id<=0)return Unverified(unavailable);
            try { proc=Process.GetProcessById(id); }catch(ArgumentException){return Unverified(closed);}
            if(proc.HasExited || proc.ProcessName!="ChatGPT" ||
               saved!=id+" "+proc.StartTime.ToUniversalTime().Ticks)return Unverified(closed);
            uint length=256;
            var family=new StringBuilder((int)length);
            string exe=proc.MainModule.FileName;
            if(GetPackageFamilyName(proc.Handle,ref length,family)!=0 || family.ToString()!=Family ||
               !exe.EndsWith(@"\app\ChatGPT.exe",StringComparison.OrdinalIgnoreCase))return unavailable;
            string expected="\""+exe+"\" --user-data-dir=\""+ui+"\"";
            using(var search=new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE ProcessId="+id))
            using(var rows=search.Get())
            foreach(ManagementObject row in rows){
                if((string)row["CommandLine"]!=expected || proc.HasExited || !proc.Responding)return unavailable;
                verified=proc;
                proc=null;
                return new Snapshot(ProfileStatus.Running,saved);
            }
            return unavailable;
        } catch {return unavailable;} finally {proc?.Dispose();}
    }
    public Snapshot Inspect() {
        var result=Inspect(out Process p);
        p?.Dispose();
        return result;
    }
    public bool Launch(){
        try{
            if(!ValidRoot())return false;
            requested=DateTime.UtcNow;
            using(var child=Process.Start(new ProcessStartInfo(launcher){UseShellExecute=false,WorkingDirectory=root}))
                return child!=null;
        }catch{return false;}
    }
    public Snapshot WaitForOpen() {
        var timer=Stopwatch.StartNew();
        string note=Path.Combine(root,"launch-status.txt");
        while(timer.Elapsed.TotalSeconds<LaunchTiming.BootstrapMs/1000+LaunchTiming.WindowSeconds) {
            Thread.Sleep(400);
            var state=Inspect(out Process p);
            using(p)if(state.Status==ProfileStatus.Running && p.MainWindowHandle!=IntPtr.Zero)return state;
            try{
                if(File.Exists(note) && Regular(note) && File.GetLastWriteTimeUtc(note)>=requested &&
                    File.ReadAllText(note).Contains(" blocked "))break;
            }catch(IOException){ /* The launcher may still be writing the status. */ }
            catch(UnauthorizedAccessException){break;}
        }
        return new Snapshot(ProfileStatus.Unavailable);
    }
    // Serialize the final inspection and dispatch with other switcher launches
    // and profile edits. Desktop accepts a directory, not a process handle.
    // Never hold the writer while waiting for its response or focusing a window.
    internal static Process StartDelivery(Catalog catalog,Snapshot expected,Func<Snapshot> inspect,Func<Process> start){
        using(catalog.Writer()){
            return expected.Same(inspect())?start():null;
        }
    }
    public bool Forward(Snapshot expected,string url) {
        var actual=Inspect(out Process proc);
        using(proc){
            if(!expected.Same(actual))return false;
            var info=new ProcessStartInfo(proc.MainModule.FileName,"--user-data-dir=\""+ui+"\" \""+url+"\""){UseShellExecute=false,WorkingDirectory=root};
            var env=info.EnvironmentVariables;
            env.Clear();
            foreach(string key in "SystemRoot windir SystemDrive ProgramFiles ProgramFiles(x86) ProgramW6432 ProgramData CommonProgramFiles CommonProgramFiles(x86) CommonProgramW6432 ComSpec Path PATHEXT LOCALAPPDATA APPDATA USERPROFILE HOMEDRIVE HOMEPATH USERNAME USERDOMAIN PUBLIC ALLUSERSPROFILE TEMP TMP OS PROCESSOR_ARCHITECTURE NUMBER_OF_PROCESSORS SESSIONNAME".Split(' ')) {
                string value=Environment.GetEnvironmentVariable(key);
                if(value!=null) env[key]=value;
            }
            env["CODEX_HOME"]=env["CODEX_SQLITE_HOME"]=home;
            env["CODEX_ELECTRON_USER_DATA_PATH"]=ui;
            env["CODEX_APP_SERVER_USE_LOCAL_DAEMON"]="0";
            env["CODEX_APP_SERVER_FORCE_CLI"]="1";
            using(var child=StartDelivery(new Catalog(baseDir),expected,Inspect,()=>proc.HasExited?null:Process.Start(info)))
                if(child==null || !child.WaitForExit(10000) || child.ExitCode!=0 || proc.HasExited) return false;
            proc.Refresh();
            IntPtr window=proc.MainWindowHandle;
            if(window!=IntPtr.Zero) {
                if(IsIconic(window)) ShowWindowAsync(window,9);
                if(!SetForegroundWindow(window)) FlashWindow(window,true);
            }
            return true;
        }
    }
}

public static class ThreadGuard {
    public enum Route { Block, Choose, OpenProfile, Notice }
    public static Route Classify(string input) {
        var link=Links.Read(input);
        if(link.Initial==Outcome.Blocked)return Route.Block;
        if(link.Initial!=Outcome.Prompt)return Route.Notice;
        return link.RequiresRunning ? Route.Choose : Route.OpenProfile;
    }
    // Retain only the most recent event. No profile, service name, raw URL,
    // identifiers, provider messages, command lines or exception text.
    static void Record(Handoff link,Outcome status){
        try {
            string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"handoff-status.txt");
            if(File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return;
            File.WriteAllText(path,link.Diagnostic(status,DateTime.UtcNow));
        }catch{}
    }
    static int Finish(Handoff link,Outcome status,string profile=null){
        Record(link,status);
        if(Feedback.Describe(status,link.Intent,profile,out string title,out string detail)){
            ProfileUI.Explain(title,detail);
            return status==Outcome.Cancelled || status==Outcome.Denied ? 0:1;
        }
        return 0;
    }
    [STAThread] public static int Main(string[] args) {
        var link=Links.Read(args.Length==1?args[0]:null);
        if(link.Initial==Outcome.Blocked){Record(link,Outcome.Blocked);return 0;}
        Application.EnableVisualStyles();
        if(link.Initial!=Outcome.Prompt)return Finish(link,link.Initial);
        try {
            var profiles=new Profiles(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Envesko"));
            using var maintenance=Catalog.UseInstallation(profiles.BaseDir);
            if(link.Intent==Intent.Open){
                Record(link,Outcome.LaunchRequested);
                return ManagerApp.ShowManager(profiles);
            }
            var rows=profiles.Rows();
            using(var picker=new Chooser(link,Style.Desktop(),rows)){
                bool none=!rows.Exists(r=>r.State.CanChoose(link));
                picker.Shown+=(s,e)=>Record(link,none?Outcome.NoProfile:Outcome.Prompt);
                if(picker.ShowDialog()!=DialogResult.OK || picker.Selected==null)
                    return Finish(link,none?Outcome.NoProfile:Outcome.Dismissed);
                Outcome outcome;
                try{outcome=profiles.Send(args[0],picker.Selected);}catch{outcome=Outcome.Unconfirmed;}
                return Finish(link,outcome,picker.Selected.Profile.Name);
            }
        } catch {
            Record(link,Outcome.Unavailable);
            ProfileUI.Explain("Profiles unavailable","Open the profile manager to check your settings. No link was retried.");
            return 1;
        }
    }
}
