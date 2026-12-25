using System;
using System.Text.RegularExpressions;

internal static class HealthTests {
    static void Check(bool ok,string issue){
        if(!ok)throw new Exception("Diagnostics: "+issue);
    }
    internal static void Run(){
        const string build="26.1218.6710.0";
        const string fakePath=@"C:\Samples\Private Name\Example";
        const string callback="codex://connector/oauth_callback/example?state=fictional";
        Check(Health.PackageResult(0,build,out string version)==Health.Package.Compatible && version==build,"package checks");
        Check(Health.PackageResult(30,"",out version)==Health.Package.Missing && version=="","missing package");
        Check(Health.PackageResult(31,"",out version)==Health.Package.Incompatible && version=="","wrong package family");
        Check(Health.PackageResult(31,build,out version)==Health.Package.Incompatible && version==build,"unavailable package");
        Check(Health.PackageResult(32,build,out version)==Health.Package.Incompatible && version==build,"missing package file");
        Check(Health.PackageResult(33,build,out version)==Health.Package.Unknown && version=="","failed probe");
        foreach(var text in new[]{null,"",fakePath,callback,build+"\r\n"+callback,"1.2.3","1.2.3.65536","1.2.3.4\n"}){
            Check(Health.PackageResult(0,text,out version)==Health.Package.Unknown && version=="","unexpected probe output");
        }

        const string name="Envesko.ChatGPT.ThreadGuard";
        const string command="\""+fakePath+"\\ThreadGuard.exe\" \"%1\"";
        Health.Guard Get(string saved,string selected,string current,bool installed=true,bool offered=true)=>
            Health.GuardResult(command,saved,selected,current,installed,offered);
        Check(Get(command,name,command)==Health.Guard.Default,"correct association");
        Check(Get(command,name.ToUpperInvariant(),command.ToLowerInvariant(),true,false)==Health.Guard.Default,"independent handler");
        Check(Get(command,"Another.Handler",null)==Health.Guard.Registered,"another default");
        Check(Get(command,"80070483",null)==Health.Guard.Registered,"no default");
        Check(Get(null,"Another.Handler",null,true,false)==Health.Guard.Unregistered,"registration disabled");
        Check(Get(command,"80070005",null)==Health.Guard.Unknown,"association check unavailable");
        Check(Get(command,name,"80070005")==Health.Guard.Unknown,"command resolution unavailable");
        Check(Get(command,name,command,false)==Health.Guard.WrongTarget,"missing executable");
        Check(Get(null,name,command)==Health.Guard.WrongTarget,"missing registration");
        Check(Get(command,name,command+" extra")==Health.Guard.WrongTarget,"effective command mismatch");
        Check(Get(callback,"Another.Handler",null)==Health.Guard.WrongTarget,"unexpected registration");
        Check(Get(command,"Another.Handler",null,true,false)==Health.Guard.Unknown,"registration not advertised");

        var demo=Health.Read(fakePath,3);
        var report=demo.Report();
        Check(demo.Sample && report.StartsWith("Sample diagnostics") && report.Contains("simulated"),"sample disclosure");
        Check(report==Health.Read(callback,3).Report() && !report.Contains(fakePath) && !report.Contains(callback),"arbitrary input excluded");
        Check(Regex.IsMatch(demo.ManagerVersion,@"\A[0-9]+\.[0-9]+\.[0-9]+-preview\.[0-9]+\z"),"manager version");
        Check(report.Contains(demo.WindowsVersion) && report.Contains(demo.StoreVersion) && report.Contains(demo.ManagerVersion),"versions");
        Check(report.Split(new[]{Environment.NewLine},StringSplitOptions.None).Length==7 &&
            report.EndsWith("3") && !report.Contains("\\") && !report.Contains("@") && !report.Contains("://"),"bounded fields");
        var missing=Health.Example(0,Health.Package.Missing,Health.Guard.WrongTarget,Health.Recovery.Unknown).Report();
        Check(missing.Contains("Missing") && missing.Contains("Registration mismatch") && missing.Contains("Unknown") &&
            !missing.Contains(demo.StoreVersion) && !missing.Contains("passed"),"incomplete setup");
        Console.WriteLine("Offline diagnostics passed package parsing, association states and restricted report checks.");
    }
}
