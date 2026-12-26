using System;
using System.IO;
#if SETUP_NATIVE
using System.Runtime.InteropServices;
#endif

internal static class SetupRegistry {
    const string Uninstall=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Envesko.ProfileManager";
    const string Handler="Envesko.ChatGPT.ThreadGuard";
    const string Protocol=@"Software\Classes\"+Handler;
    const string Command=Protocol+@"\shell\open\command";
    const string Icon=Protocol+@"\DefaultIcon";
    const string Capabilities=@"Software\Envesko\ProfileManager\Capabilities";
    const string Associations=Capabilities+@"\URLAssociations";
    const string Registered=@"Software\RegisteredApplications";
    const string GuardSuffix=" Thread Guard";

    internal const string GuardCommand=Command;
    internal static bool GuardValue(string key)=>key!=null && key!=Uninstall;
    internal static string CommandFor(SetupPlan plan)=>"\""+Path.Combine(plan.InstallDir,"ThreadGuard.exe")+"\" \"%1\"";
    internal static bool Existing(SetupPlan plan){
        var current=plan.ReadValue(Command,"");
        var expected=CommandFor(plan);
        bool matches=string.Equals(current,expected,StringComparison.OrdinalIgnoreCase);
        bool conflict=current!=null && !matches;
#if SETUP_NATIVE
        if(string.Equals(TaskbarProfile.Handler(20),Handler,StringComparison.OrdinalIgnoreCase))
            conflict|=!matches || !string.Equals(TaskbarProfile.Handler(1),expected,StringComparison.OrdinalIgnoreCase);
#endif
        if(conflict)throw new InvalidOperationException("The current Thread Guard registration points elsewhere. Check the original installation before continuing.");
        return matches;
    }

    // The transaction journal can refer only to these per-user values.
    internal static bool Allowed(string key,string name) {
        switch(key) {
            case Uninstall:
                return name=="DisplayName" || name=="DisplayVersion" || name=="DisplayIcon" ||
                       name=="InstallLocation" || name=="ModifyPath" || name=="UninstallString";
            case Protocol: return name=="" || name=="URL Protocol";
            case Command:
            case Icon: return name=="";
            case Capabilities: return name=="ApplicationName" || name=="ApplicationDescription" || name=="ApplicationIcon";
            case Associations: return name=="codex";
            case Registered: return name==SetupPayload.Name+GuardSuffix || name==SetupPayload.LegacyName+GuardSuffix;
            default: return false;
        }
    }

    internal static void CheckDefault(string current) {
        if(string.Equals(current,Handler,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Thread Guard still opens Codex links. In Windows Settings, open Apps, then Default apps. Choose another app for Codex links and try again.");
    }

#if SETUP_TESTS && !SETUP_NATIVE
    internal static string SampleDefault;
#endif
    internal static void CheckGuardRemoval(){
#if SETUP_NATIVE
        CheckDefault(TaskbarProfile.Handler(20));
        // The shell may already report a fallback after a command is removed.
        // Also check the user's explicit choice. Never write the association.
        using(var choice=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\codex\UserChoice"))
            CheckDefault(choice?.GetValue("ProgId") as string);
#elif SETUP_TESTS
        CheckDefault(SampleDefault);
#endif
    }

    internal static void Plan(SetupPlan plan,bool wasInstalled,bool hadGuard,bool removing,
                              bool guard,string version,string previousVersion) {
        bool register=guard && !removing;
        if(hadGuard && !register)CheckGuardRemoval();
        string title=SetupPayload.NameFor(version);
        string priorTitle=wasInstalled?SetupPayload.NameFor(previousVersion):title;
        string guardName=title+GuardSuffix;
        string priorGuard=priorTitle+GuardSuffix;
        void Set(string key,string name,string value,string prior=null) {
            bool app=key==Uninstall;
            bool owned=app?wasInstalled:hadGuard && (key!=Registered || name==priorGuard);
            prior=prior??value;
            string current=plan.ReadValue(key,name);
            if(current!=null && (!owned || current!=prior))
                throw new InvalidOperationException(app?
                    "A different installation uses this Windows app entry. Its settings were left in place.":
                    "Another registration uses the Thread Guard name. Its settings were left in place.");
            // Missing owned entries may be repaired. An empty string is a real value.
            string desired=(app?!removing:register)?value:null;
            if(current!=desired)plan.Value(key,name,current,desired);
        }

        string Program(string file)=>"\""+Path.Combine(plan.InstallDir,file)+"\"";
        string setup=Program("ProfileSetup.exe");
        Set(Uninstall,"InstallLocation",plan.InstallDir);
        Set(Uninstall,"DisplayIcon",Program("ProfileManager.exe")+",0");
        Set(Uninstall,"ModifyPath",setup);
        Set(Uninstall,"UninstallString",setup+" --uninstall");
        Set(Uninstall,"DisplayVersion",version,previousVersion);
        Set(Uninstall,"DisplayName",title,priorTitle);

        // Advertising a handler lets the user choose it in Windows Default apps.
        // Never write the codex scheme itself or change the user's default.
        if(!hadGuard && !register)return;
        string executable=Program("ThreadGuard.exe");
        if(hadGuard && (!register || priorGuard!=guardName))
            Set(Registered,priorGuard,null,Capabilities);
        Set(Protocol,"","URL:"+guardName,"URL:"+priorGuard);
        Set(Protocol,"URL Protocol","");
        Set(Icon,"",executable+",0");
        Set(Command,"",CommandFor(plan));
        Set(Capabilities,"ApplicationName",guardName,priorGuard);
        Set(Capabilities,"ApplicationDescription","Choose a profile for browser connections and block browser links to Codex threads.");
        Set(Capabilities,"ApplicationIcon",executable+",0");
        Set(Associations,"codex",Handler);
        if(register)Set(Registered,guardName,Capabilities);
    }

#if SETUP_NATIVE
    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int events,uint flags,IntPtr item1,IntPtr item2);
#endif
    internal static void Notify(bool preview) {
#if SETUP_NATIVE
        const int AssociationChanged=0x08000000;
        if(!preview)SHChangeNotify(AssociationChanged,0,IntPtr.Zero,IntPtr.Zero);
#endif
    }
}
