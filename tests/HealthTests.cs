using System;
using System.Drawing;
using System.Linq;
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
        CheckCompatibility();
        Console.WriteLine("Offline diagnostics passed package parsing, association states, compatibility guidance and restricted report checks.");
    }

    static void CheckCompatibility(){
        // Supply a snapshot directly so no Windows setting, profile or package is read.
        string Advice(Health state){
            using(var view=new ConnectionCheck(null,new Style(Appearance.Light,1.5f,1.25f),state)){
                string Field(string name)=>view.Controls.Find(name,true).Single().Text;
                var help=view.Controls.Find("compatibilityAdvice",true).Single();
                Check(help.GetPreferredSize(new Size(help.Width,0)).Height<=help.Height+2,"scaled advice clips");
                Check(Field("packageVersion")==(state.StoreVersion==""?"Unavailable":state.StoreVersion),"detected version");
                Check(view.Controls.OfType<Caption>().Any(c=>c.Text.Contains("Sample results")),"demo appears live");
                Check(!state.Report().Contains(help.Text) && state.Fields().Length==6,"instructions leaked into diagnostics");
                if(state.Reopen==Health.Recovery.Unknown)
                    Check(Field("recoveryStatus")=="Check setup","unknown recovery presented as enabled or disabled");
                return help.Text;
            }
        }
        var ready=Advice(Health.Example(2,Health.Package.Compatible,Health.Guard.Default));
        Check(ready.Contains("open profiles") && ready.Contains("running profile that started") &&
            ready.Contains("blocked"),"opening profiles and choosing the initiating window");
        var missing=Advice(Health.Example(1,Health.Package.Missing,Health.Guard.Default));
        Check(missing.Contains("Microsoft Store") && missing.Contains("blocked") &&
            !missing.Contains("open profiles"),"handler status independent of missing app");
        var incomplete=Advice(Health.Example(0,Health.Package.Incompatible,Health.Guard.Unregistered));
        Check(incomplete.Contains("repair ChatGPT") && incomplete.Contains("enable Thread Guard"),
            "separate app and handler repair steps");
        var unknown=Advice(Health.Example(0,Health.Package.Unknown,Health.Guard.Unknown,Health.Recovery.Unknown));
        Check(unknown.Contains("could not check") && unknown.Contains("Default apps") &&
            !unknown.Contains("Install ChatGPT"),"unknown app treated as missing");
    }
}
