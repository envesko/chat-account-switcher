using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.IO;
using System.Threading;

// Reuse the test desktop infrastructure. Never activate or switch desktops.
internal static partial class WindowCheck {
    [StructLayout(LayoutKind.Sequential)]
    struct Memory { public uint length,load; public ulong total,free,pt,pf,vt,vf,vx; }
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref Memory memory);
    delegate bool WindowProc(IntPtr window,IntPtr arg);
    [DllImport("user32")] static extern bool EnumDesktopWindows(IntPtr desk,WindowProc cb,IntPtr arg);
    [DllImport("user32")] static extern bool EnumChildWindows(IntPtr win,WindowProc cb,IntPtr arg);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr window,int msg,IntPtr len,StringBuilder data,int flags,int ms,out IntPtr result);
    [DllImport("kernel32",SetLastError=true)] static extern bool TerminateProcess(IntPtr process,uint code);

    static bool Explain(IntPtr window,IntPtr arg) {
        GetWindowThreadProcessId(window,out uint pid);
        if(pid!=(uint)arg.ToInt32() || !IsWindowVisible(window))return true;
        var buffer=new StringBuilder(512);
        SendMessageTimeout(window,13,new IntPtr(512),buffer,2,400,out var read);
        if(buffer.Length>0)Console.WriteLine("Sandbox client: "+buffer.ToString());
        return true;
    }
    internal static int Sandbox(){
        string cwd=AppDomain.CurrentDomain.BaseDirectory;
        string config=Path.Combine(cwd,"Migration.wsb");
        if(!File.Exists(config))return 2;
        var xml=new System.Xml.XmlDocument{XmlResolver=null};
        xml.Load(config);
        if(!uint.TryParse(xml.SelectSingleNode("/Configuration/MemoryInMB")?.InnerText,out var guestMiB) ||
            (guestMiB!=2048 && guestMiB!=3072))return 2;
        var memory=new Memory{length=(uint)Marshal.SizeOf(typeof(Memory))};
        if(!GlobalMemoryStatusEx(ref memory) || memory.free<(guestMiB+2048UL)*1024*1024){
            Console.WriteLine("Insufficient free memory for a separate test VM.");return 3;
        }
        foreach(string name in new[]{"WindowsSandbox","WindowsSandboxClient","WindowsSandboxRemoteSession"}){
            if(Process.GetProcessesByName(name).Length!=0){Console.WriteLine("Another Sandbox session is in use.");return 4;}
        }
        string desktop="ProfilesTestSandbox"+Guid.NewGuid().ToString("N");
        var desk=CreateDesktop(desktop,IntPtr.Zero,IntPtr.Zero,0,0xC7,IntPtr.Zero);
        if(desk==IntPtr.Zero){Console.WriteLine("Could not create an isolated desktop.");return 5;}
        try{
            var start=new Startup{cb=Marshal.SizeOf(typeof(Startup)),desktop=desktop,flags=1,show=0};
            string binary=Path.Combine(Environment.SystemDirectory,"WindowsSandbox.exe");
            var args=new StringBuilder("\""+binary+"\" \""+config+"\"");
            if(!CreateProcess(binary,args,IntPtr.Zero,IntPtr.Zero,false,0x08000000,IntPtr.Zero,cwd,ref start,out Child client)){
                Console.WriteLine("Windows Sandbox launch unavailable "+Marshal.GetLastWin32Error());return 6;
            }
            try{
                Console.WriteLine("Created a private Windows Sandbox client on a non-visible desktop.");
                string log=Path.Combine(cwd,"results","summary.txt"),done=Path.Combine(cwd,"results","finished.txt");
                var elapsed=Stopwatch.StartNew();
                bool closed=false;
                int attempts=0;
                while(elapsed.Elapsed.TotalSeconds<(File.Exists(log)?540:85)){
                    if(File.Exists(done)){
                        if(WaitForSingleObject(client.process,18000)==0)closed=true;
                        break;
                    }
                    if(!closed && WaitForSingleObject(client.process,1000)==0){
                        closed=true;
                        GetExitCodeProcess(client.process,out var exit);
                        Console.WriteLine("Sandbox client exited with "+exit);
                        if(exit!=0)break;
                    }
                    if(closed)Thread.Sleep(1000);
                    if(++attempts==16 && !closed && !File.Exists(log)){
                        EnumDesktopWindows(desk,(w,id)=>{Explain(w,id);EnumChildWindows(w,Explain,id);return true;},new IntPtr(client.pid));
                    }
                }
                if(!closed && WaitForSingleObject(client.process,0)!=0){
                    // This handle came from CreateProcess above, never a process lookup.
                    Console.WriteLine("Ending only this run's private client.");
                    if(!TerminateProcess(client.process,1) || WaitForSingleObject(client.process,5000)!=0)return 7;
                }
                if(File.Exists(log))Console.WriteLine(File.ReadAllText(log));
                if(!File.Exists(done)){Console.WriteLine("No guest completion marker.");return 8;}
                return File.ReadAllText(done).Trim()=="STORE_READY"?0:9;
            }finally{CloseHandle(client.process);CloseHandle(client.thread);}
        }finally{CloseDesktop(desk);}
    }
}
static class SandboxHost {
    static int Main()=>WindowCheck.Sandbox();
}
