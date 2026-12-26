# Compile isolated native programs without launching them or changing installed files.
$ErrorActionPreference='Stop'
Push-Location (Join-Path (Split-Path -Parent $PSScriptRoot) "src")
try {
    $fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    $sdk=(& dotnet --version).Trim()
    $compiler=Join-Path (Split-Path (Get-Command dotnet.exe).Source) "sdk\$sdk\Roslyn\bincore\csc.dll"
    $common=@('/nologo','/target:winexe','/platform:x64','/deterministic','/optimize+','/define:NATIVE','/nostdlib',"/lib:$fx",'/win32manifest:..\profiles.manifest','/win32icon:..\assets\App.ico',
        '/r:mscorlib.dll,System.dll,System.Core.dll,System.Management.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Xml.dll,System.Web.Extensions.dll',
        'AssemblyInfo.cs','Artwork.cs','Style.cs','Glass.cs','ProfileMenu.cs','Controls.cs','ProfileUI.cs','RecoveryWindow.cs','Integration.cs','Profiles.cs','Catalog.cs','Links.cs','Dispatch.cs','Editor.cs','Guide.cs','Health.cs','PackageProbe.cs','Taskbar.cs','AccountProcesses.cs','Manager.cs','ThreadGuard.cs')
    New-Item -Path ..\live-build\bin -ItemType Directory -Force | Out-Null
    dotnet $compiler @common /main:IsolatedCodex /out:..\live-build\bin\ChatDual.exe Launcher.cs
    if($LASTEXITCODE){throw 'Launcher compile failed'}
    dotnet $compiler @common /main:ManagerApp /out:..\live-build\bin\ProfileManager.exe
    if($LASTEXITCODE){throw 'Manager compile failed'}
    dotnet $compiler @common /main:ThreadGuard /out:..\live-build\bin\ThreadGuard.exe
    if($LASTEXITCODE){throw 'Callback compile failed'}
    dotnet $compiler @common /main:Recovery /out:..\live-build\bin\Recovery.exe Recovery.cs
    if($LASTEXITCODE){throw 'Recovery compile failed'}
} finally { Pop-Location }
