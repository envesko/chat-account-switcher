using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;

// Win32_Process includes other signed-in accounts. Never persist owner IDs or
// command lines. The caller still has to verify every matching process.
internal sealed class AccountProcesses {
    readonly string sid;
    readonly int session;

    internal AccountProcesses(string sid,int session){
        this.sid=sid;
        this.session=session;
    }
    static AccountProcesses Current(){
        using(var user=WindowsIdentity.GetCurrent())
        using(var process=Process.GetCurrentProcess())
            return new AccountProcesses(user.User.Value,process.SessionId);
    }
    static bool ProviderError(Exception e)=>e is ManagementException || e is COMException ||
        e is UnauthorizedAccessException || e is System.ComponentModel.Win32Exception;

    internal static string Owner(ManagementObject row){
        try{
            using(var result=row.InvokeMethod("GetOwnerSid",null,null)){
                if(result!=null && result["ReturnValue"] is uint status && status==0)
                    return result["Sid"] as string;
            }
        }catch(Exception e) when(ProviderError(e)){}
        return null;
    }
    internal bool Includes(string owner,uint? otherSession){
        if(!string.IsNullOrEmpty(owner))return string.Equals(owner,sid,StringComparison.OrdinalIgnoreCase);
        // A protected process may deny the lookup. Keep uncertain processes
        // in this session subject to all the usual conflict checks.
        return !otherSession.HasValue || otherSession.Value==session;
    }
    static IEnumerable<ManagementObject> Rows(string fields,string filter){
        using(var query=new ManagementObjectSearcher(
            "SELECT Handle,SessionId"+fields+" FROM Win32_Process WHERE "+filter))
        using(var rows=query.Get())
        foreach(ManagementObject row in rows)
            using(row)yield return row;
    }
    internal static IEnumerable<ManagementObject> Desktop(){
        var account=Current();
        foreach(var row in Rows(",ProcessId,ParentProcessId,ExecutablePath,CommandLine","Name='ChatGPT.exe'"))
            if(account.Includes(Owner(row),row["SessionId"] as uint?))yield return row;
    }
    internal static bool AnyLauncherOrDesktop(){
        var account=Current();
        foreach(var row in Rows("","Name='ChatGPT.exe' OR Name='ChatDual.exe'"))
            if(account.Includes(Owner(row),row["SessionId"] as uint?))return true;
        return false;
    }
    internal bool BlocksSetup(string root,string image,string owner,uint? otherSession){
        if(string.IsNullOrEmpty(image))return Includes(owner,otherSession);
        return image.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    }
    internal static bool LegacyBusy(string root){
        try{
            var account=Current();
            const string names="Name='ThreadGuard.exe' OR Name='ProfileManager.exe' OR Name='ChatDual.exe' OR Name='Recovery.exe'";
            foreach(var row in Rows(",ExecutablePath",names)){
                string image=row["ExecutablePath"] as string;
                if(account.BlocksSetup(root,image,string.IsNullOrEmpty(image)?Owner(row):null,row["SessionId"] as uint?))
                    return true;
            }
            return false;
        }catch(Exception e) when(ProviderError(e)){return true;}
    }
}
