using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal enum SetupAction { Install, Migrate, Upgrade, Repair, Remove, Recover }
internal sealed class SetupOptions {
    public bool Desktop {get;set;}
    public bool Recovery {get;set;}
    public bool Guard {get;set;}
}
internal sealed class SetupInfo {
    internal bool Preview,Interrupted,Installed,Upgrade,Downgrade,Migrate,Migrated,ExistingGuard;
    internal LegacyBuild Origin;
    internal string Version,Previous;
    internal int Count;
    internal SetupOptions Options=new SetupOptions();
    internal string Revision;
}
internal sealed class SetupReceipt {
    public int Format {get;set;}
    public string MigratedFrom {get;set;}
    public bool OriginalStartLink {get;set;}
    public bool OriginalDesktopLink {get;set;}
    public string Version {get;set;}
    public Dictionary<string,string> Files {get;set;}
    public SetupOptions Options {get;set;}
}
internal sealed class SetupPayload {
    // The display names changed in preview.5. Receipts, program paths, shell
    // IDs and the existing startup link keep their original identities.
    internal const string LegacyName="Profile Manager";
    internal const string Name="Chat Account Switcher";
    internal static string NameFor(string version)=>
        Order(version).CompareTo(new Version(0,3,0,5))<0?LegacyName:Name;
    #if !SETUP_NATIVE
    internal static string NextDemo {
        get {
            var current=Order(Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion);
            return current.ToString(3)+"-preview."+(current.Revision+1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
#endif
    internal static readonly string[] Programs={"ProfileManager.exe","ThreadGuard.exe","ChatDual.exe","Recovery.exe","ProfileSetup.exe"};
    internal readonly Dictionary<string,byte[]> Files=new Dictionary<string,byte[]>();
    internal readonly string Version;
    internal static bool Preview {
        get {
#if SETUP_NATIVE
            return false;
#else
            return true;
#endif
        }
    }
    internal static Version Order(string version){
        var m=Regex.Match(version??"",@"^(\d+\.\d+\.\d+)-preview\.(\d+)$");
        if(!m.Success || !System.Version.TryParse(m.Groups[1].Value+"."+m.Groups[2].Value,out var order))
            throw new InvalidDataException("Unsupported setup version.");
        return order;
    }
    internal SetupPayload()
#if !SETUP_NATIVE
        :this(Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion){}
    internal SetupPayload(string version)
#endif
    {
#if SETUP_NATIVE
        var assembly=Assembly.GetExecutingAssembly();
        Version=assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;
        foreach(string name in Programs){
            if(name=="ProfileSetup.exe"){Files[name]=File.ReadAllBytes(assembly.Location);continue;}
            using(var input=assembly.GetManifestResourceStream("Payload."+name))
            using(var buffer=new MemoryStream()){
                if(input==null)throw new InvalidDataException("Setup is missing an application file.");
                input.CopyTo(buffer);
                Files[name]=buffer.ToArray();
            }
        }
#else
        Version=version;
        foreach(string name in Programs)Files[name]=Encoding.UTF8.GetBytes("Offline sample "+name+" "+version);
#endif
        Order(Version);
    }
    internal void CheckDesktop(){
#if SETUP_NATIVE
        if(Health.ReadPackage(out _)!=Health.Package.Compatible)
            throw new InvalidOperationException("Setup needs a compatible Microsoft Store installation of ChatGPT. Install or finish updating ChatGPT, then try again.");
#endif
    }
}
