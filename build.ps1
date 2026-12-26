# Build the offline demo and run its isolated checks before optional packaging.
param([switch]$Package)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $fx = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    $sdk = (& dotnet --version).Trim()
    $compiler = Join-Path (Split-Path (Get-Command dotnet.exe).Source) "sdk\$sdk\Roslyn\bincore\csc.dll"
    if (!(Test-Path -LiteralPath $compiler)) { throw 'Install the .NET SDK with Roslyn.' }
    $refs = @('/nologo','/platform:x64','/deterministic','/nostdlib',"/lib:$fx",'/r:mscorlib.dll,System.dll,System.Core.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Xml.dll,System.Web.Extensions.dll')
    $offline = @('src\AssemblyInfo.cs','src\Glass.cs','src\ProfileMenu.cs','src\Controls.cs','src\Artwork.cs','src\Style.cs','src\ProfileUI.cs','src\RecoveryWindow.cs','src\Integration.cs','src\Profiles.cs','src\Catalog.cs','src\Links.cs','src\Dispatch.cs','src\Editor.cs','src\Guide.cs','src\Health.cs','src\PackageProbe.cs','src\Manager.cs')
    $native = @('/r:System.Management.dll','src\ThreadGuard.cs','src\Recovery.cs','src\Launcher.cs','src\Taskbar.cs','src\AccountProcesses.cs')
    New-Item -ItemType Directory -Force -Path artifacts,preview | Out-Null
    dotnet $compiler @refs @offline @native /target:library /define:NATIVE /out:artifacts\Native.dll
    if ($LASTEXITCODE) { throw 'Windows integration build failed.' }
    dotnet $compiler @refs @offline /optimize+ /target:winexe /win32manifest:profiles.manifest /win32icon:assets\App.ico /main:ManagerApp /out:preview\ProfileManagerPreview.exe
    if ($LASTEXITCODE) { throw 'Preview build failed.' }
    dotnet $compiler @refs @offline @native /target:exe /main:Checks /define:GUIDE_TESTS /out:artifacts\Checks.exe tests\*.cs
    if ($LASTEXITCODE) { throw 'Check build failed.' }
    $preview=Get-Item -LiteralPath 'preview\ProfileManagerPreview.exe'
    $builtHash=(Get-FileHash -LiteralPath $preview.FullName -Algorithm SHA256).Hash
    & .\artifacts\Checks.exe
    if ($LASTEXITCODE) { throw 'Isolated checks failed.' }
    if ($Package) {
        if ($preview.VersionInfo.ProductName -cne 'Chat Account Switcher Preview') {throw 'Unexpected demo product'}
        python.exe package.py $preview.VersionInfo.ProductVersion $builtHash
        if ($LASTEXITCODE) { throw 'Preview packaging failed.' }
    }
} finally { Pop-Location }
