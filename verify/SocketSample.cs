using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Net;
using System.Net.Sockets;

// Compiled only into the optional test observer. The process under test runs on
// a private desktop. Only query ownership for our own PID or its direct child.
internal static partial class WindowCheck {
    static int Endpoints(int pid,bool tcp) {
        string table=tcp?"MSFT_NetTCPConnection":"MSFT_NetUDPEndpoint";
        string query="SELECT OwningProcess FROM "+table+" WHERE OwningProcess="+pid.ToString(CultureInfo.InvariantCulture);
        using(var select=new ManagementObjectSearcher(@"root\StandardCimv2",query))
        using(var rows=select.Get())return rows.Count;
    }
    static void CheckSocketCounters() {
        using(var observer=Process.GetCurrentProcess()){
            int pid=observer.Id;
            int tcp=Endpoints(pid,true),udp=Endpoints(pid,false);
            var listener=new TcpListener(IPAddress.Loopback,0);
            try {
                listener.Start();
                using(var socket=new UdpClient(new IPEndPoint(IPAddress.Loopback,0))){
                    if(Endpoints(pid,true)<=tcp || Endpoints(pid,false)<=udp)
                        throw new InvalidOperationException("Could not detect both local control sockets.");
                }
            } finally { listener.Stop(); }
        }
        Console.WriteLine("Socket controls detected TCP and UDP on loopback in the observer.");
    }
    static void SampleChild(Child child,string scenario) {
        const int waiting=258;
        int count=0,tcp=0,udp=0;
        var watch=Stopwatch.StartNew();
        long last=0,gap=0;
        while(WaitForSingleObject(child.process,0)==waiting && watch.ElapsedMilliseconds<55000){
            int connections=Endpoints(child.pid,true);
            int bindings=Endpoints(child.pid,false);
            // Credit only full pairs taken while the original child was alive.
            if(WaitForSingleObject(child.process,0)!=waiting)break;
            ++count;
            tcp=Math.Max(tcp,connections);
            udp=Math.Max(udp,bindings);
            long now=watch.ElapsedMilliseconds;
            gap=Math.Max(gap,now-last);
            last=now;
            if(WaitForSingleObject(child.process,75)!=waiting)break;
        }
        long duration=watch.ElapsedMilliseconds;
        Console.WriteLine("Socket sample {0} pairs={1} elapsed_ms={2} max_gap_ms={3} peak_tcp={4} peak_udp={5}",
            Path.GetFileName(scenario),count,duration,Math.Max(gap,duration-last),tcp,udp);
        if(count==0 || WaitForSingleObject(child.process,0)!=0)
            throw new InvalidOperationException("Incomplete endpoint observation. Check the scenario duration and CIM provider.");
    }
}
