using System;
using System.Collections.Generic;
using System.Linq;

// Exercise the same snapshot and restore loop as the update monitor, without
// subscribing to system events, reading an installed profile or starting apps.
internal static class RecoveryTests {
    const string Before="OpenAI.Codex_26.1.2.3_x64__2p2nqsd0c76g0";
    const string After="OpenAI.Codex_26.1.2.4_x64__2p2nqsd0c76g0";
    const string Third="11111111111111111111111111111111";
    static void Require(bool ok,string failure){
        if(!ok)throw new InvalidOperationException("Recovery: "+failure);
    }
    static void PackageEvents(){
        var when=new DateTime(2026,1,1,0,0,0,DateTimeKind.Utc);
        var activity=Guid.NewGuid();
        var other=Guid.NewGuid();
        const string file=@"C:\Example\Update.msix";
        const string prior="OpenAI.Codex_26.1215.2850.0_x64__2p2nqsd0c76g0";
        const string newer="OpenAI.Codex_26.1218.6710.0_x64__2p2nqsd0c76g0";
        var start=Deployment.Parse(603,"1",file,when,activity);
        Deployment Finish(Guid id,int seconds=45,string package=newer)=>
            Deployment.Parse(400,"1",package,when.AddSeconds(seconds),id);
        var end=Finish(activity);
        var store=Deployment.Parse(603,"20",Deployment.Family,when,null);
        var registered=Deployment.Parse(400,"6",newer,when.AddSeconds(4),null);
        Require(store.Matches(registered) && start.Matches(end) && !store.Matches(end) && !start.Matches(registered),
            "Store and file deployment events must stay separate.");
        Require(start.Package==null && Deployment.Parse(603,"1",file,when,null)==null &&
            Deployment.Parse(603,"1",file,when,Guid.Empty)==null && Finish(Guid.Empty)==null &&
            Deployment.Parse(603,"1","Update.msix.tmp",when,activity)==null &&
            Deployment.Parse(603,"20","OtherApp",when,null)==null && Finish(activity,45,newer+".other")==null,
            "A path alone, missing activity or unrelated package cannot identify an update.");

        var targets=RecoveryPlan.Capture(new[]{
            new Profile{Id="Personal"},new Profile{Id="Business"},new Profile{Id=Third}
        },id=>id==Third?null:prior);
        string Unexpected()=>throw new InvalidOperationException("Unrelated events queried registration.");
        var files=new Deployment.PendingFiles();
        files.Remember(start,targets);
        files.Remember(start,targets.Take(1).ToList());
        files.Remember(Deployment.Parse(603,"1",file,when,other),targets.Skip(1).ToList());
        Require(files.Complete(registered,Unexpected)==null && files.Complete(Finish(Guid.NewGuid()),Unexpected)==null &&
            files.Active(when.AddSeconds(40)),"Interleaved events must leave the original snapshot intact.");
        var saved=files.Complete(end,()=>newer);
        var opened=new List<string>();
        Require(saved!=null && RecoveryPlan.Execute(saved,()=>end.Package,v=>v==newer,id=>true,()=>false,
            (target,v,check)=>{if(!check)opened.Add(target.Id);return Step.Ready;},(row,state)=>{}) &&
            opened.SequenceEqual(new[]{"Personal","Business"}) && files.Complete(end,Unexpected)==null,
            "Only the two previously running profiles may reopen, once, after the old processes are gone.");
        Require(!files.Active(when.AddSeconds(151)) && files.Complete(Finish(other),Unexpected)==null,
            "An expired deployment must release its snapshot.");
        foreach(var invalid in new[]{Finish(activity,-1),Finish(activity,151),Finish(activity,45,prior),Finish(activity,45,Before)}){
            files.Remember(start,targets);
            Require(files.Complete(invalid,Unexpected)==null,"Reordered, stale, same or older packages must stay silent.");
        }
        files.Remember(start,targets);
        Require(files.Complete(end,()=>prior)==null && files.Complete(end,Unexpected)==null,
            "An update registered for a different account cannot trigger recovery or be replayed.");
    }
    static void ManualReopen(){
        var targets=RecoveryPlan.Capture(new[]{
            new Profile{Id="Personal",Name="Personal"},
            new Profile{Id="Business",Name="Business"}
        },id=>Before);
        string image=@"C:\WindowsApps\"+After+@"\app\ChatGPT.exe";
        var processes=new RecoveryPlan.DesktopProcesses();
        processes.Add(100,90,image,"\""+image+"\" --user-data-dir=\"C:\\Example\\Personal\\DesktopData\"");
        processes.Add(101,100,image,"\""+image+"\" --type=utility");
        processes.Add(102,101,image,"\""+image+"\" --type=renderer");
        var ready=new Dictionary<int,string>{{100,image}};
        var calls=new List<string>();
        var rows=new Step[3];
        bool businessOpen=false;
        bool Resume()=>RecoveryPlan.Execute(targets,()=>After,v=>processes.AllReady(ready),
            id=>true,()=>false,(target,v,check)=>{
                calls.Add(target.Id+(check?" check":" open"));
                return Step.Ready;
            },(index,step)=>rows[index]=step,
            (id,v)=>v==After && (id=="Personal" || businessOpen));
        Require(Resume() && calls.SequenceEqual(new[]{"Business check","Business open"}) &&
            rows.All(step=>step==Step.Ready),"Only the closed profile should be checked and reopened.");

        calls.Clear();
        Require(RecoveryPlan.Execute(targets,()=>After,v=>processes.AllReady(ready),
            id=>true,()=>false,(target,v,check)=>{
                calls.Add(target.Id+(check?" check":" open"));
                businessOpen=true;
                return Step.Ready;
            },(index,step)=>rows[index]=step,(id,v)=>id=="Personal" || businessOpen) &&
            calls.SequenceEqual(new[]{"Business check"}) && rows[2]==Step.Ready,
            "A manual launch during the compatibility check must prevent a second launch.");

        calls.Clear();
        businessOpen=false;
        ready.Clear();
        Require(!Resume() && calls.Count==0,"An unverified window must block recovery.");
        ready[100]=image.Replace(After,Before);
        Require(!Resume() && calls.Count==0,"An old package must not qualify as a ready window.");
        ready[100]=image;
        processes.Add(200,90,image,"\""+image+"\"");
        Require(!Resume() && calls.Count==0,"A default window beside an isolated profile must block recovery.");

        var unknown=new RecoveryPlan.DesktopProcesses();
        unknown.Add(3,4,image,"ChatGPT.exe --type=renderer");
        Require(!unknown.AllReady(ready),"An orphan renderer must not be accepted.");
        unknown.Add(4,3,image,"ChatGPT.exe --type=utility");
        Require(!unknown.AllReady(ready),"A parent cycle must not be accepted.");
    }
    static void RegistrationTimeout(){
        var shell=System.IO.Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
        using(var probe=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(shell,
            "-NoProfile -NonInteractive -Command \"[Threading.Thread]::Sleep(15000)\""){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true})){
            try{
                Require(Recovery.ReadRegistration(probe,100)==null && probe.HasExited,
                    "Timed out package check left its test process running.");
            }finally{
                if(!probe.HasExited){probe.Kill();probe.WaitForExit(1500);}
            }
        }
    }
    internal static void Run(){
        RegistrationTimeout();
        PackageEvents();
        ManualReopen();
        var profiles=new List<Profile>{
            new Profile{Id="Business",Name="Work"},
            new Profile{Id="22222222222222222222222222222222",Name="Offline"},
            new Profile{Id=Third,Name="Studio"},
            new Profile{Id="33333333333333333333333333333333",Name="Archived",Archived=true},
            new Profile{Id="Personal",Name="Home"},
            new Profile{Id="44444444444444444444444444444444",Name="Unverified"}
        };
        var snapshot=RecoveryPlan.Capture(profiles,id=>
            id==profiles[1].Id?null:id==profiles[5].Id?Before+".invalid":Before);
        profiles[2].Name="Renamed";
        Require(snapshot.Select(t=>t.Id).SequenceEqual(new[]{"Business",Third,"Personal"}) &&
            snapshot[1].Name=="Studio","Only verified running profiles belong in the snapshot.");

        var opened=new List<string>();
        var rows=new Step[4];
        Action<int,Step> report=(row,status)=>rows[row]=status;
        bool ok=RecoveryPlan.Execute(snapshot,()=>After,v=>v==After,
            id=>profiles.Any(p=>p.Id==id && !p.Archived),()=>false,(target,v,check)=>{
                if(check && target.Id==Third)profiles[2].Archived=true;
                if(!check)opened.Add(target.Id);
                return v==After?Step.Ready:Step.Incomplete;
            },report);
        Require(ok && opened.SequenceEqual(new[]{"Business","Personal"}) &&
            rows.SequenceEqual(new[]{Step.Ready,Step.Ready,Step.Skipped,Step.Ready}),
            "An archive between check and launch must skip only that profile.");

        foreach(var when in new[]{Step.Checking,Step.Opening}){
            bool removed=false;
            opened.Clear();
            Array.Clear(rows,0,rows.Length);
            ok=RecoveryPlan.Execute(snapshot,()=>After,v=>true,id=>id!=Third||!removed,()=>false,(target,v,check)=>{
                if(target.Id==Third && removed)return Step.Skipped;
                if(!check)opened.Add(target.Id);
                return Step.Ready;
            },(index,status)=>{
                report(index,status);
                if(index==2 && status==when)removed=true;
            });
            Require(ok && removed && rows[2]==Step.Skipped && rows[3]==Step.Ready &&
                opened.SequenceEqual(new[]{"Business","Personal"}),"A late removal stopped later profiles.");
        }

        opened.Clear();
        Array.Clear(rows,0,rows.Length);
        ok=RecoveryPlan.Execute(snapshot,()=>After,v=>true,id=>true,()=>false,(target,v,check)=>{
            if(check)return Step.Ready;
            if(target.Id==Third)return Step.Incomplete;
            opened.Add(target.Id);
            return Step.Ready;
        },report);
        Require(!ok && opened.SequenceEqual(new[]{"Business"}) && rows[1]==Step.Ready &&
            rows[2]!=Step.Ready && rows[3]==Step.Waiting,
            "A failed launch should leave earlier profiles open and stop additional launches.");

        int attempts=0;
        bool stop=false;
        ok=RecoveryPlan.Execute(snapshot,()=>After,v=>true,id=>true,()=>stop,(target,v,check)=>{
            attempts++;
            stop=check;
            return Step.Ready;
        },report);
        Require(!ok && attempts==1,"Cancellation after validation must prevent launch.");

        foreach(var version in new[]{Before,null,After+".invalid",After}){
            ok=RecoveryPlan.Execute(snapshot,()=>version,v=>v!=After,id=>true,()=>false,
                (target,v,check)=>{throw new InvalidOperationException("Unexpected launch attempt.");},report);
            Require(!ok,"An unchanged, missing, invalid or unstable package must stop recovery.");
        }
        var empty=RecoveryPlan.Capture(profiles,id=>null);
        Require(!RecoveryPlan.Execute(empty,()=>{throw new InvalidOperationException("Unexpected wait.");},
            v=>true,id=>true,()=>false,(target,v,check)=>Step.Ready,report),
            "No previously running profiles means no recovery.");
    }
}
