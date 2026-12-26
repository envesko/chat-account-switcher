using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
#if NATIVE
using Microsoft.Win32;
using System.IO;
#endif

// The snapshot never keeps a profile, a path, a command line or raw probe output.
internal sealed partial class Health {
    internal enum Guard { Unknown, Unregistered, Registered, Default, WrongTarget }
    internal enum Recovery { Unknown, Enabled, Disabled }
    const string Handler="Envesko.ChatGPT.ThreadGuard";
    internal bool Sample {get;}
    internal int ActiveProfiles {get;}
    internal Package Desktop {get;}
    internal Guard ThreadGuard {get;}
    internal Recovery Reopen {get;}
    internal string ManagerVersion {get;}
    internal string WindowsVersion {get;}
    internal string StoreVersion {get;}

    Health(bool sample,int count,Package desktop,Guard guard,Recovery reopen,string windows,string store){
        Sample=sample;
        ActiveProfiles=count;
        Desktop=desktop;
        ThreadGuard=guard;
        Reopen=reopen;
        WindowsVersion=windows;
        StoreVersion=store;
        string build=typeof(Health).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        ManagerVersion=Regex.IsMatch(build??"",@"\A[0-9]+(\.[0-9]+){2}(-preview\.[0-9]+)?\z")?build:"Unknown";
    }

    internal static Health Example(int count=2,Package desktop=Package.Compatible,
                                   Guard guard=Guard.Registered,Recovery reopen=Recovery.Disabled){
        return new Health(true,count,desktop,guard,reopen,"10.0.26100.100",
            desktop==Package.Compatible || desktop==Package.Incompatible?"26.1218.6710.0":"");
    }

    internal static Health Read(string root,int count){
#if NATIVE
        var desktop=ReadPackage(out string version);
        var windows=ReadWindows();
        var guard=Guard.Unknown;
        var reopen=Recovery.Unknown;
        try{
            var dir=Path.Combine(Catalog.LocalRoot(root),"ChatGPT Launchers");
            Integration.CheckFolder(dir);
            if(Integration.Exists(dir,true)){
                if(Integration.Exists(Path.Combine(dir,"recovery.off")))reopen=Recovery.Disabled;
                else if(Integration.Exists(Path.Combine(dir,"Recovery.exe")))reopen=Recovery.Enabled;
                guard=ReadGuard(Path.Combine(dir,"ThreadGuard.exe"));
            }
        }catch(SystemException){ /* An unavailable location or association stays unknown. */ }
        return new Health(false,count,desktop,guard,reopen,windows,version);
#else
        return Example(count);
#endif
    }

    static bool Same(string a,string b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    // TaskbarProfile.Handler returns a hexadecimal HRESULT if Windows cannot resolve the association.
    static bool FailedLookup(string value)=>string.IsNullOrEmpty(value) || Regex.IsMatch(value,@"\A[0-9a-fA-F]{1,8}\z");
    internal static Guard GuardResult(string expected,string registered,string selected,string effective,
                                      bool installed,bool offered){
        if(registered!=null && (!installed || !Same(registered,expected)))return Guard.WrongTarget;
        if(Same(selected,Handler)){
            if(registered==null)return Guard.WrongTarget;
            if(FailedLookup(effective))return Guard.Unknown;
            return Same(effective,expected)?Guard.Default:Guard.WrongTarget;
        }
        // ERROR_NO_ASSOCIATION is a known absence of a default, unlike an unreadable setting.
        if(FailedLookup(selected) && !Same(selected,"80070483"))return Guard.Unknown;
        if(registered==null)return offered?Guard.WrongTarget:Guard.Unregistered;
        return offered?Guard.Registered:Guard.Unknown;
    }

#if NATIVE
    static Guard ReadGuard(string file){
        string Value(string path,string name){
            using(var key=Registry.CurrentUser.OpenSubKey(path,false)){
                return key?.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
            }
        }
        const string capabilities=@"Software\Envesko\ProfileManager\Capabilities";
        var registered=Value(@"Software\Classes\"+Handler+@"\shell\open\command","");
        var selected=TaskbarProfile.Handler(20);
        var effective=Same(selected,Handler)?TaskbarProfile.Handler(1):null;
        bool offered=(Same(Value(@"Software\RegisteredApplications","Chat Account Switcher Thread Guard"),capabilities) ||
                      Same(Value(@"Software\RegisteredApplications","Profile Manager Thread Guard"),capabilities)) &&
                     Same(Value(capabilities+@"\URLAssociations","codex"),Handler);
        return GuardResult("\""+file+"\" \"%1\"",registered,selected,effective,Integration.Exists(file),offered);
    }

    // A legacy app manifest can cause Environment.OSVersion to report an earlier Windows version.
    static string ReadWindows(){
        try{
            using(var key=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion",false)){
                if(key?.GetValue("CurrentMajorVersionNumber") is int major &&
                   key.GetValue("CurrentMinorVersionNumber") is int minor &&
                   int.TryParse(key.GetValue("CurrentBuildNumber") as string,NumberStyles.None,CultureInfo.InvariantCulture,out int build) &&
                   key.GetValue("UBR") is int revision)
                    return new Version(major,minor,build,revision).ToString();
            }
        }catch(SystemException){ /* Do not include exception details in diagnostics. */ }
        return "Unknown";
    }
#endif

    // Export a fixed list of facts, never a serialized object or local log.
    internal string ReportTitle=>Sample?"Sample diagnostics (simulated)":"Chat Account Switcher diagnostics";
    internal (string Name,string Value)[] Fields(){
        string package=Desktop==Package.Compatible?"Package checks passed":Desktop.ToString();
        string guard=ThreadGuard==Guard.Default?"Default for Codex links":
                     ThreadGuard==Guard.Registered?"Registered, another or no default":
                     ThreadGuard==Guard.WrongTarget?"Registration mismatch":ThreadGuard.ToString();
        return new[]{
            ("Manager version",ManagerVersion),
            ("Windows version",WindowsVersion),
            ("ChatGPT Desktop",(StoreVersion==""?"":StoreVersion+"  ")+package),
            ("Thread Guard",guard),
            ("Update recovery",Reopen.ToString()),
            ("Active profiles",ActiveProfiles.ToString(CultureInfo.InvariantCulture))
        };
    }
    internal string Report()=>ReportTitle+Environment.NewLine+
        string.Join(Environment.NewLine,Fields().Select(item=>item.Name+"    "+item.Value));

    // The package and protocol checks are independent. Windows can still route
    // thread links to Thread Guard while ChatGPT is missing or updating.
    internal static string CompatibilityAdvice(Package desktop,Guard guard){
        string launch;
        switch(desktop){
            case Package.Compatible:
                launch="ChatGPT has the files needed to open profiles.";break;
            case Package.Missing:
                launch="Install ChatGPT from the Microsoft Store, then check again.";break;
            case Package.Incompatible:
                launch="Finish any ChatGPT update or repair ChatGPT in Windows Settings, then check again.";break;
            default:
                launch="Windows could not check ChatGPT. Finish any pending Store update and try again.";break;
        }
        string links;
        switch(guard){
            case Guard.Default:
                links="Browser links to threads are blocked. For a reconnect, choose the running profile that started it.";break;
            case Guard.Registered:
                links="For reconnects, choose Thread Guard for codex in Default apps. This also blocks browser links to threads.";break;
            case Guard.Unregistered:
                links="For reconnects, close the switcher. In setup, choose Repair and enable Thread Guard for Codex links.";break;
            case Guard.WrongTarget:
                links="Thread Guard is incomplete or points elsewhere. Check the installation before changing the default.";break;
            default:
                links="Windows could not confirm the link handler. Check codex in Default apps.";break;
        }
        return launch+Environment.NewLine+links;
    }
}
