#if SETUP_NATIVE
using System;
using System.Diagnostics;
using System.IO;

internal static class MaintenanceCleanup {
    // The script is fixed. Paths and the journal fingerprint are supplied as data.
    // Open the parent process handle before acknowledging so PID reuse is irrelevant.
    const string AfterExit=@"
$ErrorActionPreference='Stop'
$owner=[Diagnostics.Process]::GetProcessById([int]$env:PM_UNINSTALL_PID)
$null=$owner.Handle
$path=$env:PM_UNINSTALL_FILE
$expected=$env:PM_UNINSTALL_HASH
if([IO.Path]::GetFileName($path) -cnotmatch '^ProfileManager-[0-9a-f]{32}\.tmp$' -or
    $expected -cnotmatch '^[0-9A-F]{64}$' -or [IO.File]::Exists($path)){exit 1}
[Console]::WriteLine('ready')
if([Console]::ReadLine() -cne 'moved'){exit 0}
$owner.WaitForExit()
$owner.Dispose()
for($i=0;$i -lt 40;$i++){
    try{
        for($item=$path;$item;$item=[IO.Path]::GetDirectoryName($item)){
            if([IO.File]::GetAttributes($item) -band [IO.FileAttributes]::ReparsePoint){exit 2}
        }
        $stream=[IO.File]::OpenRead($path)
        try{
            $sha=[Security.Cryptography.SHA256]::Create()
            try{$digest=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','')}
            finally{$sha.Dispose()}
        }finally{$stream.Dispose()}
        if($digest -cne $expected){exit 3}
        [IO.File]::Delete($path)
        exit 0
    }catch [IO.FileNotFoundException]{exit 0}
     catch [IO.DirectoryNotFoundException]{exit 0}
     catch [IO.IOException],[UnauthorizedAccessException]{[Threading.Thread]::Sleep(125)}
}
exit 4";

    internal static void Retire(string path,string expected){
        if(!string.Equals(Path.GetFileName(path),"ProfileSetup.exe",StringComparison.OrdinalIgnoreCase) ||
           expected==null || SetupPlan.Fingerprint(path)!=expected)throw new IOException("The maintenance file changed.");
        string temp=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Temp");
        Integration.CheckFolder(temp);
        Directory.CreateDirectory(temp);
        Integration.CheckFolder(temp);
        string retired=Path.Combine(temp,"ProfileManager-"+Guid.NewGuid().ToString("N")+".tmp");
        string system=Environment.GetFolderPath(Environment.SpecialFolder.System);
        string shell=Path.Combine(system,@"WindowsPowerShell\v1.0\powershell.exe");
        var start=new ProcessStartInfo(shell,"-NoProfile -NonInteractive -WindowStyle Hidden -Command \""+AfterExit+"\""){
            UseShellExecute=false,WorkingDirectory=system,RedirectStandardOutput=true,RedirectStandardInput=true,
            CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
        };
        using(var owner=Process.GetCurrentProcess())
            start.EnvironmentVariables["PM_UNINSTALL_PID"]=owner.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        start.EnvironmentVariables["PM_UNINSTALL_FILE"]=retired;
        start.EnvironmentVariables["PM_UNINSTALL_HASH"]=expected;

        // Keep the original path intact until a worker is ready. Any failure
        // here returns through setup's existing rollback and recovery journal.
        using(var worker=Process.Start(start)){
            var ready=worker.StandardOutput.ReadLineAsync();
            if(!ready.Wait(10000) || ready.Result!="ready" || worker.HasExited)
                throw new IOException("Could not prepare maintenance cleanup.");
            using(var signal=worker.StandardInput){
                if(SetupPlan.Fingerprint(path)!=expected)throw new IOException("The maintenance file changed.");
                File.Move(path,retired);
                try{signal.WriteLine("moved");signal.Flush();}
                catch{File.Move(retired,path);throw;}
            }
        }
    }
}
#endif
