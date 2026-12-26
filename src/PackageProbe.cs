using System;
using System.Text.RegularExpressions;
#if NATIVE
using System.Diagnostics;
using System.IO;
#endif

// Setup and the status page use the same prerequisite. This check never starts Desktop.
internal sealed partial class Health {
    internal enum Package { Unknown, Missing, Incompatible, Compatible }

    internal static Package PackageResult(int exitCode,string output,out string version){
        version="";
        if(exitCode==30)return Package.Missing;
        if(exitCode!=0 && exitCode!=31 && exitCode!=32)return Package.Unknown;
        if(exitCode==31 && string.IsNullOrEmpty(output))return Package.Incompatible;
        // Only a single numeric package version can reach the UI or the report.
        if(!Regex.IsMatch(output??"",@"\A[0-9]{1,5}(\.[0-9]{1,5}){3}\z") ||
           !Version.TryParse(output,out var parsed) || parsed.Major>65535 || parsed.Minor>65535 ||
           parsed.Build>65535 || parsed.Revision>65535)return Package.Unknown;
        version=parsed.ToString();
        return exitCode==0?Package.Compatible:Package.Incompatible;
    }

#if NATIVE
    internal const string PackageScript=@"$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue';
        try {
            $p=@(Get-AppxPackage -Name OpenAI.Codex);
            if($p.Count -eq 0){exit 30};
            if($p.Count -ne 1 -or $p[0].PackageFamilyName -cne 'OpenAI.Codex_2p2nqsd0c76g0'){exit 31};
            [Console]::Out.Write([string]$p[0].Version);
            if($p[0].Status -ne 'Ok' -or $p[0].SignatureKind -ne 'Store'){exit 31};
            foreach($item in 'app\ChatGPT.exe','app\resources\codex.exe','app\resources\app.asar'){
                if(!(Test-Path -LiteralPath (Join-Path $p[0].InstallLocation $item) -PathType Leaf)){exit 32}
            }
            exit 0
        } catch {exit 33}";

    internal static Package ReadPackage(out string version){
        version="";
        try{
            string shell=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe");
            using(var p=Process.Start(new ProcessStartInfo(shell,"-NoProfile -NonInteractive -WindowStyle Hidden -Command \""+PackageScript+"\""){
                UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                RedirectStandardOutput=true,RedirectStandardError=true})){
                if(p==null)return Package.Unknown;
                p.BeginErrorReadLine();
                var output=p.StandardOutput.ReadToEndAsync();
                if(!p.WaitForExit(25000)){
                    p.Kill();
                    return Package.Unknown;
                }
                if(!output.Wait(1000))return Package.Unknown;
                return PackageResult(p.ExitCode,output.Result,out version);
            }
        }catch(SystemException){return Package.Unknown;}
        catch(AggregateException){return Package.Unknown;}
    }
#endif
}
