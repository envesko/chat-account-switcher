# Build a restricted test driver. Neither the installer nor its sources are edited.
param([Parameter(Mandatory)][ValidatePattern('^guest-[a-f0-9]{10}$')][string]$Run,
      [Parameter(Mandatory)][ValidatePattern('\A[0-9a-fA-F]{64}\z')][string]$InstallerSha256)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $work=Join-Path $root "artifacts\$Run"
    if([IO.File]::ReadAllText("$work\results\finished.txt").Trim() -cne 'PREREQUISITE'){throw 'Requires a guest that tested the actual missing Store prerequisite.'}
    $trial=Join-Path $work ('fixture-'+[Guid]::NewGuid().ToString('N').Substring(0,8))
    [void][IO.Directory]::CreateDirectory($trial)
    $package=Join-Path $work 'input\ProfileSetup.exe'
    $digest=(Get-FileHash -LiteralPath $package).Hash
    if($digest -ine $InstallerSha256){throw 'Wrong installer.'}
    $assembly=[Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes($package))
    $res=foreach($name in 'ProfileManager.exe','ThreadGuard.exe','ChatDual.exe','Recovery.exe'){
        $stream=$assembly.GetManifestResourceStream("Payload.$name")
        $file=Join-Path $trial ($name+'.payload')
        $output=[IO.File]::Open($file,[IO.FileMode]::CreateNew)
        try{$stream.CopyTo($output)}finally{$output.Dispose();$stream.Dispose()}
        "/resource:$file,Payload.$name"
    }
    $service=[IO.File]::ReadAllText("$root\setup\SetupService.cs")
    $call='if(!remove)payload.CheckDesktop();'
    if([regex]::Matches($service,[regex]::Escape($call)).Count -ne 1){throw 'Unexpected prerequisite call.'}
    [IO.File]::WriteAllText("$trial\SetupService.cs",$service.Replace($call,'GuestFixture.CheckFixture(root);'))
    [IO.File]::WriteAllText("$trial\Driver.cs",[IO.File]::ReadAllText("$root\verify\GuestFixture.cs").Replace('##CANDIDATE##',$digest))
    $version=(Get-Item -LiteralPath $package).VersionInfo.ProductVersion
    if($version -notmatch '^\d+\.\d+\.\d+-preview\.\d+$'){throw 'Wrong version.'}
    [IO.File]::WriteAllText("$trial\FixtureVersion.cs",'[assembly:System.Reflection.AssemblyProduct("Sandbox test driver")][assembly:System.Reflection.AssemblyInformationalVersion("'+$version+'")]')
    $fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    $sdk=(& dotnet --version).Trim()
    $compiler=Join-Path (Split-Path (Get-Command dotnet.exe).Source) "sdk\$sdk\Roslyn\bincore\csc.dll"
    $refs='/r:mscorlib.dll,System.dll,System.Drawing.dll,System.Core.dll,System.Web.Extensions.dll,System.Xml.dll,System.Management.dll'
    $files='src\PackageProbe.cs','src\Artwork.cs','src\Integration.cs','src\Catalog.cs','src\Taskbar.cs','src\AccountProcesses.cs','setup\SetupPlan.cs','setup\MaintenanceCleanup.cs','setup\SetupRegistry.cs','setup\SetupModel.cs','setup\LegacyBuild.cs'
    dotnet $compiler /nologo /nostdlib /platform:x64 /target:exe /main:GuestFixture '/define:NATIVE;SETUP_NATIVE' "/lib:$fx" $refs @res @files "/out:$work\input\GuestFixture.exe" "$trial\*.cs"
    if($LASTEXITCODE){throw 'Guest harness did not compile.'}
    "Built for guest fixture only, candidate $digest"
} finally {Pop-Location}
