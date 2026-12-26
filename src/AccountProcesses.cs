using System;
using System.Collections.Generic;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

// Win32_Process includes other signed-in accounts. Never persist owner IDs or
// command lines. The caller still has to verify every matching process.
internal sealed class AccountProcesses {
    readonly string sid;
    internal AccountProcesses(string sid){this.sid=sid;}
    static AccountProcesses Current(){
        using(var user=WindowsIdentity.GetCurrent())
            return new AccountProcesses(user.User.Value);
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
    // Another session may use the same account and storage. Only an identified
    // different owner can exclude a process from the usual conflict checks.
    internal bool Includes(string owner)=>string.IsNullOrEmpty(owner) ||
        string.Equals(owner,sid,StringComparison.OrdinalIgnoreCase);
    static IEnumerable<ManagementObject> Rows(string fields,string filter){
        using(var query=new ManagementObjectSearcher(
            "SELECT Handle"+fields+" FROM Win32_Process WHERE "+filter))
        using(var rows=query.Get())
        foreach(ManagementObject row in rows)
            using(row)yield return row;
    }
    internal static IEnumerable<ManagementObject> Desktop(){
        var account=Current();
        foreach(var row in Rows(",ProcessId,ParentProcessId,ExecutablePath,CommandLine","Name='ChatGPT.exe'"))
            if(account.Includes(Owner(row)))yield return row;
    }
    internal static bool AnyLauncherOrDesktop(){
        var account=Current();
        foreach(var row in Rows("","Name='ChatGPT.exe' OR Name='ChatDual.exe'"))
            if(account.Includes(Owner(row)))return true;
        return false;
    }
    [DllImport("kernel32.dll")]
    static extern SafeProcessHandle OpenProcess(uint access,bool inherit,int id);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(SafeProcessHandle process,uint flags,StringBuilder image,ref int capacity);

    // This query requires less access than reading another process's modules.
    internal static string ImagePath(int id){
        const uint QueryLimitedInformation=0x1000;
        using(var process=OpenProcess(QueryLimitedInformation,false,id)){
            if(process.IsInvalid)return null;
            int capacity=32768;
            var image=new StringBuilder(capacity);
            return QueryFullProcessImageName(process,0,image,ref capacity)?image.ToString():null;
        }
    }
    internal bool BlocksSetup(string root,string image,string owner){
        if(string.IsNullOrEmpty(image))return Includes(owner);
        return image.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    }
    internal static bool LegacyBusy(string root){
        try{
            var account=Current();
            const string names="Name='ThreadGuard.exe' OR Name='ProfileManager.exe' OR Name='ChatDual.exe' OR Name='Recovery.exe'";
            foreach(var row in Rows(",ProcessId,ExecutablePath",names)){
                string image=row["ExecutablePath"] as string;
                if(string.IsNullOrEmpty(image))image=ImagePath(Convert.ToInt32(row["ProcessId"]));
                if(account.BlocksSetup(root,image,string.IsNullOrEmpty(image)?Owner(row):null))
                    return true;
            }
            return false;
        }catch(Exception e) when(ProviderError(e)){return true;}
    }
}
