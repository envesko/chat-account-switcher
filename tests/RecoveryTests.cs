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
                return true;
            },(index,step)=>rows[index]=step,
            (id,v)=>v==After && (id=="Personal" || businessOpen));
        Require(Resume() && calls.SequenceEqual(new[]{"Business check","Business open"}) &&
            rows.All(step=>step==Step.Ready),"Only the closed profile should be checked and reopened.");

        calls.Clear();
        Require(RecoveryPlan.Execute(targets,()=>After,v=>processes.AllReady(ready),
            id=>true,()=>false,(target,v,check)=>{
                calls.Add(target.Id+(check?" check":" open"));
                businessOpen=true;
                return true;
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
    internal static void Run(){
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
                return v==After;
            },report);
        Require(ok && opened.SequenceEqual(new[]{"Business","Personal"}) &&
            rows.SequenceEqual(new[]{Step.Ready,Step.Ready,Step.Skipped,Step.Ready}),
            "An archive between check and launch must skip only that profile.");

        opened.Clear();
        Array.Clear(rows,0,rows.Length);
        ok=RecoveryPlan.Execute(snapshot,()=>After,v=>true,id=>true,()=>false,(target,v,check)=>{
            if(check)return true;
            if(target.Id==Third)return false;
            opened.Add(target.Id);
            return true;
        },report);
        Require(!ok && opened.SequenceEqual(new[]{"Business"}) && rows[1]==Step.Ready &&
            rows[2]!=Step.Ready && rows[3]==Step.Waiting,
            "A failed launch should leave earlier profiles open and stop additional launches.");

        int attempts=0;
        bool stop=false;
        ok=RecoveryPlan.Execute(snapshot,()=>After,v=>true,id=>true,()=>stop,(target,v,check)=>{
            attempts++;
            stop=check;
            return true;
        },report);
        Require(!ok && attempts==1,"Cancellation after validation must prevent launch.");

        foreach(var version in new[]{Before,null,After+".invalid",After}){
            ok=RecoveryPlan.Execute(snapshot,()=>version,v=>v!=After,id=>true,()=>false,
                (target,v,check)=>{throw new InvalidOperationException("Unexpected launch attempt.");},report);
            Require(!ok,"An unchanged, missing, invalid or unstable package must stop recovery.");
        }
        var empty=RecoveryPlan.Capture(profiles,id=>null);
        Require(!RecoveryPlan.Execute(empty,()=>{throw new InvalidOperationException("Unexpected wait.");},
            v=>true,id=>true,()=>false,(target,v,check)=>true,report),
            "No previously running profiles means no recovery.");
    }
}
