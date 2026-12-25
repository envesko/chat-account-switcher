using System;
using System.Threading;

internal static class LauncherTests {
    internal static void Run(){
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
