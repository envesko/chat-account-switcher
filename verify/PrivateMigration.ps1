# Run only the scoped native test harness. The distributable installer is read as a resource container.
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$root=Split-Path -Parent $PSScriptRoot
$seed=Join-Path $root 'artifacts\legacy\sample'
$work=Join-Path $root ('artifacts\private-'+[Guid]::NewGuid().ToString('N').Substring(0,12))

function Assert-OrdinaryPath([string]$path){
    for($item=Get-Item -LiteralPath $path -Force; $item; $item=$item.Parent){
        if(($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0){throw "Redirected test folder $path"}
    }
}
function Edit-PrivateSource([string]$body,[string]$search,[string]$replacement,[int]$expected=1){
    if([regex]::Matches($body,[regex]::Escape($search)).Count -ne $expected){
        throw "Unexpected source layout for $search. Review the isolation boundary."
    }
    return $body.Replace($search,$replacement)
}
Assert-OrdinaryPath (Join-Path $root 'artifacts')
Assert-OrdinaryPath $seed
New-Item -ItemType Directory -Path $work | Out-Null
$source=Join-Path $work 'src'
$inputDir=Join-Path $work 'sample'
New-Item -ItemType Directory -Path $source,$inputDir | Out-Null
foreach($folder in 'ChatGPT Launchers','Codex Desktop','ChatGPT Second'){
    $from=Join-Path $seed $folder
    Assert-OrdinaryPath $from
    $dest=Join-Path $inputDir $folder
    New-Item -ItemType Directory -Path $dest | Out-Null
    if($folder -eq 'ChatGPT Launchers'){
        $names=@('profiles.json','ProfileManager.exe','ChatDual.exe','ThreadGuard.exe','Recovery.exe')
    }else{
        $names=@('profile.id','profile.integration','ChatDual.exe','ChatDual.before-manager.bak','Profile.ico')
        foreach($part in 'Home','DesktopData'){New-Item -ItemType Directory -Path (Join-Path $dest $part) | Out-Null}
    }
    foreach($name in $names){
        $file=Get-Item -LiteralPath (Join-Path $from $name)
        if($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Invalid sample file'}
        [IO.File]::Copy($file.FullName,(Join-Path $dest $name))
    }
}
# No UI, launcher, callback or recovery source is compiled into this program.
$inputs='src\AssemblyInfo.cs','src\PackageProbe.cs','src\Artwork.cs','src\Catalog.cs','src\Integration.cs',
        'setup\MaintenanceCleanup.cs','setup\LegacyBuild.cs','setup\SetupModel.cs','setup\SetupService.cs','setup\SetupRegistry.cs','setup\SetupPlan.cs'
foreach($relative in $inputs){
    $s=[IO.File]::ReadAllText((Join-Path $root $relative)).Replace([Environment]::NewLine,[string][char]10)
    switch($relative){
        'src\AssemblyInfo.cs' {
            $s=Edit-PrivateSource $s 'AssemblyProduct("Chat Account Switcher Setup")' 'AssemblyProduct("Private native migration check")'
        }
        'src\Integration.cs' {
            $match='else dir=Environment.GetFolderPath(kind=="Desktop"?Environment.SpecialFolder.DesktopDirectory:'+[char]10+
                '            kind=="StartMenu"?Environment.SpecialFolder.Programs:Environment.SpecialFolder.Startup);'
            $s=Edit-PrivateSource $s $match 'else dir=PrivateMigration.LinkFolder(kind);'
        }
        'setup\LegacyBuild.cs' {
            $s=Edit-PrivateSource $s 'new Mutex(false,name)' 'new Mutex(false,PrivateMigration.Scope(name))'
            $s=Edit-PrivateSource $s 'if(AccountProcesses.LegacyBusy(root))throw new InvalidOperationException(Busy);' ''
        }
        'setup\SetupRegistry.cs' {
            $s=Edit-PrivateSource $s 'TaskbarProfile.Handler(' 'PrivateMigration.SelectedHandler(' 3
            $s=Edit-PrivateSource $s 'Microsoft.Win32.Registry.CurrentUser.OpenSubKey(' 'PrivateMigration.Hive.OpenSubKey('
            $s=Edit-PrivateSource $s 'if(!preview)SHChangeNotify(AssociationChanged,0,IntPtr.Zero,IntPtr.Zero);' 'if(!preview)PrivateMigration.Notification(AssociationChanged);'
            $declaration='    [DllImport("shell32.dll")]'+[char]10+'    static extern void SHChangeNotify(int events,uint flags,IntPtr item1,IntPtr item2);'
            $s=Edit-PrivateSource $s $declaration ''
        }
        'setup\MaintenanceCleanup.cs' {
            $s=Edit-PrivateSource $s 'Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Temp")' 'PrivateMigration.Retired'
        }
        'setup\SetupPlan.cs' {
            $s=Edit-PrivateSource $s 'Registry.CurrentUser.' 'PrivateMigration.Hive.' 4
        }
    }
    if(($s.Replace('SetupRegistry.','')) -match '\bRegistry\.|RegistryKey\.OpenBaseKey|HKEY_CURRENT_USER|SHChangeNotify|GetProcessesByName|AccountProcesses\.|Win32_Process|GetFolderPath\((?!Environment.SpecialFolder.System\))'){
        throw "Unscoped Windows integration in $relative"
    }
    if($relative -notin 'src\PackageProbe.cs','setup\MaintenanceCleanup.cs' -and $s.Contains('Process.Start(')){throw "Unexpected launch in $relative"}
    [IO.File]::WriteAllText((Join-Path $source (Split-Path -Leaf $relative)),$s)
}
$driver=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PrivateMigration.cs'))
$driver=Edit-PrivateSource $driver '##PRIVATE_WORK##' $work
[IO.File]::WriteAllText((Join-Path $source 'PrivateMigration.cs'),$driver)
$exe=Join-Path $root 'setup-bin\ProfileSetup.exe'
$expectedHash=([IO.File]::ReadAllText($exe+'.sha256').Trim() -split '\s+')[0]
if((Get-FileHash -LiteralPath $exe).Hash -ne $expectedHash){throw 'Unexpected candidate checksum.'}
$container=[Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes($exe))
$resources=foreach($name in 'ProfileManager.exe','ThreadGuard.exe','ChatDual.exe','Recovery.exe'){
    $file=Join-Path $work "$name.payload"
    $stream=$container.GetManifestResourceStream("Payload.$name")
    if(!$stream){throw "Candidate missing $name"}
    $dest=[IO.File]::Open($file,[IO.FileMode]::CreateNew)
    try{$stream.CopyTo($dest)}finally{$dest.Dispose();$stream.Dispose()}
    if((Get-FileHash -LiteralPath $file).Hash -ne (Get-FileHash -LiteralPath (Join-Path $root "live-build\bin\$name")).Hash){throw "Mismatched $name"}
    "/resource:$file,Payload.$name"
}
$fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$sdk=(& dotnet --version).Trim()
$compiler=Join-Path (Split-Path (Get-Command dotnet.exe).Source) "sdk\$sdk\Roslyn\bincore\csc.dll"
$harness=Join-Path $work 'PrivateMigration.exe'
$refs='/r:mscorlib.dll,System.dll,System.Drawing.dll,System.Core.dll,System.Web.Extensions.dll,System.Xml.dll'
dotnet $compiler /nologo /deterministic /nostdlib /platform:x64 /target:exe /main:PrivateMigration '/define:NATIVE;SETUP_NATIVE;SETUP_TESTS' "/lib:$fx" $refs @resources "/out:$harness" "$source\*.cs"
if($LASTEXITCODE){throw 'Private migration verification did not compile.'}
"Test folder $work"
"Read embedded programs from candidate $expectedHash"
$temp=Join-Path $work 'Retired'
[void][IO.Directory]::CreateDirectory($temp)
$decoy=Join-Path $temp ('ProfileManager-'+[guid]::NewGuid().ToString('N')+'.tmp')
[IO.File]::WriteAllText($decoy,'Unrelated temporary file')
$priorHash=(Get-FileHash -LiteralPath $decoy).Hash
& $harness
if($LASTEXITCODE){throw 'Private migration verification failed.'}
$timeout=[DateTime]::UtcNow.AddSeconds(8)
do {
    $retained=@(Get-ChildItem -LiteralPath $temp -File -Force)
    if($retained.Count -eq 1){break}
    Start-Sleep -Milliseconds 100
}while([DateTime]::UtcNow -lt $timeout)
if($retained.Count -ne 1 -or !(Test-Path -LiteralPath $decoy) -or (Get-FileHash -LiteralPath $decoy).Hash -ne $priorHash){
    throw "Expected only the unrelated file after exit. Found $($retained.Count) files."
}
'PASS  No new retired image after exit. Unrelated temporary file preserved.'
