using System;
using System.IO;
using System.Management;
using System.Security.Principal;
using System.Threading;

internal static class LauncherTests {
    static void CheckAccountScope(){
        // Only query this test process. Other accounts and inaccessible rows
        // below are fixtures, with no dependency on running desktop apps.
        using(var self=System.Diagnostics.Process.GetCurrentProcess())
        using(var user=WindowsIdentity.GetCurrent())
        using(var query=new ManagementObjectSearcher("SELECT Handle FROM Win32_Process WHERE ProcessId="+self.Id))
        using(var rows=query.Get()){
            if(rows.Count!=1)throw new Exception("Test process not found.");
            foreach(ManagementObject row in rows)using(row){
                if(AccountProcesses.Owner(row)!=user.User.Value)
                    throw new Exception("Windows did not confirm the test process owner.");
                if(!string.Equals(AccountProcesses.ImagePath(self.Id),self.MainModule.FileName,StringComparison.OrdinalIgnoreCase))
                    throw new Exception("The limited Windows path lookup did not identify the test process.");
            }
        }
        var account=new AccountProcesses("current");
        var scan=new RecoveryPlan.DesktopProcesses();
        var ready=new System.Collections.Generic.Dictionary<int,string>{{1,"desktop.exe"}};
        void Add(int pid,string owner,string image,string command){
            if(account.Includes(owner))scan.Add(pid,1,image,command);
        }
        Add(1,"current","desktop.exe","app");
        Add(2,"other","desktop.exe","unmanaged");
        Add(3,"other",null,null);
        if(!scan.AllReady(ready))throw new Exception("Another Windows account prevented recovery.");
        Add(4,null,null,null);
        if(scan.AllReady(ready))throw new Exception("A missing owner hid an unverifiable process.");
        scan=new RecoveryPlan.DesktopProcesses();
        Add(5,"current","desktop.exe","unmanaged");
        if(scan.AllReady(ready))throw new Exception("Unmanaged local process was ignored.");
        const string root=@"C:\Sample";
        if(!account.BlocksSetup(root,@"C:\Sample\Recovery.exe","other") ||
           account.BlocksSetup(root,@"C:\Sample2\Recovery.exe",null) ||
           account.BlocksSetup(root,null,"other") || !account.BlocksSetup(root,null,null))
            throw new Exception("Migration did not respect the installation boundary.");
        Console.WriteLine("Test process owner, simulated account switching and migration scope passed.");
    }
    // Stand in for a launcher that has checked the catalog but has not yet
    // published its PID. A pending edit must check again once it owns the file.
    static bool RejectPendingEdit(bool remove){
        var root=Path.GetFullPath(Path.Combine("artifacts","pending-"+Guid.NewGuid().ToString("N").Substring(0,8)));
        var profiles=new Profiles(root);
        var selected=profiles.Add(new Profile{Name="Studio",Icon="star",Accent="#1A2B3C",Desktop=true});
        var edit=selected.Copy();
        edit.Archived=true;
        Exception failure=null;
        var pending=new Thread(()=>{
            try{if(remove)profiles.Remove(selected);else profiles.Save(edit);}
            catch(Exception ex){failure=ex;}
        }){IsBackground=true};
        using(profiles.Store.Writer()){
            pending.Start();
            if(!SpinWait.SpinUntil(()=>(pending.ThreadState&ThreadState.WaitSleepJoin)!=0,2000))
                throw new TimeoutException("Profile edit did not wait for the launcher.");
            if(!profiles.Open(selected))throw new Exception("Sample launch failed.");
        }
        if(!pending.Join(5000))throw new TimeoutException("Profile edit remained blocked.");
        return failure is InvalidOperationException && failure.Message.Contains("Close this profile") &&
            profiles.Current(selected.Id)?.Archived==false &&
            File.Exists(Path.Combine(root,"MockWindows","Desktop","ChatGPT Studio.shortcut"));
    }
    internal static void Run(){
        CheckAccountScope();
        bool archive=RejectPendingEdit(false),remove=RejectPendingEdit(true);
        if(!archive || !remove)throw new Exception("Starting profile protected from archive="+archive+", removal="+remove);
        Console.WriteLine("Pending archive and removal respected a launch in progress.");
        // Hold a private gate while the second request tries a zero-budget
        // wait, then let its queued retry run. Neither path starts Desktop.
        using var gate=new Mutex(false);
        using var attempted=new ManualResetEvent(false);
        Exception failure=null;
        int launches=0;
        var second=new Thread(()=>{
            try{
                try{
                    IsolatedCodex.RunSerialized(gate,0,()=>launches++);
                    throw new Exception("A busy launcher reported success.");
                }catch(InvalidOperationException ex){
                    if(!ex.Message.Contains("try this shortcut again"))throw;
                }
                attempted.Set();
                IsolatedCodex.RunSerialized(gate,5000,()=>{
                    if(launches!=1)throw new Exception("A queued launch overlapped the first profile.");
                    launches++;
                });
            }catch(Exception ex){failure=ex;attempted.Set();}
        }){IsBackground=true};
        IsolatedCodex.RunSerialized(gate,0,()=>{
            second.Start();
            if(!attempted.WaitOne(5000))throw new TimeoutException("No second launch attempt.");
            launches++;
        });
        if(!second.Join(6000))throw new TimeoutException("The queued profile remained blocked.");
        if(failure!=null)throw new Exception("Launcher contention failed.",failure);
        if(launches!=2)throw new Exception("Both profiles must launch exactly once.");
        Console.WriteLine("Launcher contention, busy failure and queued retry passed.");
    }
}
