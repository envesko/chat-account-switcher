using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;

// Integration harness for the disposable Windows Sandbox account only.
// It provisions the real binaries and receipt to exercise maintenance when
// the guest has no Store. It cannot be distributed as a setup program.
internal static class GuestFixture {
    const string Guest=@"C:\PmGuest";
    const string Candidate=Guest+@"\ProfileSetup.exe";
    const string Root=@"C:\Users\WDAGUtilityAccount\AppData\Local\Envesko";
    static void Require(bool condition,string reason){
        if(!condition)throw new InvalidOperationException(reason);
    }
    internal static void CheckFixture(string root){
        Require(root==Root && Environment.UserName=="WDAGUtilityAccount" &&
            WindowsIdentity.GetCurrent().Name.EndsWith(@"\WDAGUtilityAccount",StringComparison.OrdinalIgnoreCase) &&
            Assembly.GetExecutingAssembly().Location==Guest+@"\GuestFixture.exe" &&
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)==Path.GetDirectoryName(Root) &&
            File.Exists(Guest+@"\guest.ok") && File.Exists(@"C:\PmInput\legacy\profiles.json") &&
            File.Exists(@"C:\PmReports\finished.txt") &&
            File.ReadAllText(@"C:\PmReports\finished.txt").Trim()=="PREREQUISITE","Missing guest isolation or prerequisite evidence.");
        Integration.CheckFolder(Guest);
        Integration.CheckFolder(Root);
        Require(Integration.Digest(Candidate)=="##CANDIDATE##","Wrong installer.");
        Require(Integration.Digest(Path.Combine(Root,"ChatGPT Launchers","profiles.json"))==
            Integration.Digest(@"C:\PmInput\legacy\profiles.json"),"Only synthetic profiles are allowed.");
    }
    static string[] Snapshot()=>Directory.GetFiles(Root,"*",SearchOption.AllDirectories)
        .Where(s=>!s.EndsWith(".lock")).OrderBy(s=>s).Select(s=>s+Integration.Digest(s)).ToArray();
    [STAThread] static int Main(string[] args){
        try{
            CheckFixture(Root);
            Require(args.Length==1 && (args[0]=="prepare" || args[0]=="repair"),"Expected prepare or repair.");
            bool repair=args[0]=="repair";
            var payload=new SetupPayload();
            payload.Files["ProfileSetup.exe"]=File.ReadAllBytes(Candidate);
            var svc=new SetupService(Root,payload);
            var info=svc.Inspect();
            Require(info.Previous!=null && info.Count==2 && info.ExistingGuard &&
                info.Origin.Id=="patch" && (repair?info.Migrated:info.Migrate),"Unexpected guest fixture.");
            var plan=new SetupPlan(Root);
            var choice=TaskbarProfile.Handler(1);
            Require(choice==SetupRegistry.CommandFor(plan),"Unexpected guest protocol command.");
            if(!repair){
                var before=Snapshot();
                bool restored=false;
                using(var held=File.OpenRead(Path.Combine(svc.Folder,"ThreadGuard.exe"))){
                    try{svc.Apply(info,SetupAction.Migrate,info.Options,_=>{});}
                    catch(InvalidOperationException ex)when(ex.Message.Contains("restored")){restored=true;}
                }
                Require(restored && before.SequenceEqual(Snapshot()) && svc.Inspect().Migrate,"Locked-file rollback failed.");
                Console.WriteLine("PASS Windows file in use after first replacement and automatic rollback");
            }
            svc.Apply(info,repair?SetupAction.Repair:SetupAction.Migrate,info.Options,_=>{});
            Require(svc.Inspect().Migrated && TaskbarProfile.Handler(1)==choice,"Lost migration or browser association.");
            foreach(var pair in payload.Files)
                Require(Integration.Digest(Path.Combine(svc.Folder,pair.Key))==Integration.Digest(pair.Value),"Payload mismatch.");
            foreach(var p in plan.Profiles)
                Require(Integration.Digest(Path.Combine(p.Root(Root),"ChatDual.exe"))==
                    Integration.Digest(payload.Files["ChatDual.exe"]),"Launcher mismatch.");
            Console.WriteLine("PASS native "+args[0]+" with guest-only prerequisite fixture. Verified four payloads, setup, profile launchers and protocol.");
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.ToString());return 1;}
    }
}
