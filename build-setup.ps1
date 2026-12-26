# Compile the offline wizard separately. The native installer is built, never launched.
param([switch]$NoRebuild,[switch]$Test)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try{
    if(!$NoRebuild){ & .\live-build\build.ps1 }
    $fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    $sdk=(& dotnet --version).Trim()
    $compiler=Join-Path (Split-Path (Get-Command dotnet.exe).Source) "sdk\$sdk\Roslyn\bincore\csc.dll"
    $common=@('/nologo','/platform:x64','/deterministic','/optimize+','/nostdlib',"/lib:$fx",'/win32manifest:profiles.manifest','/win32icon:assets\App.ico',
        '/r:mscorlib.dll,System.dll,System.Core.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Web.Extensions.dll,System.Xml.dll')
    $base=@('src\AssemblyInfo.cs','src\Artwork.cs','src\Style.cs','src\Glass.cs','src\ProfileMenu.cs','src\Controls.cs','src\ProfileUI.cs','src\RecoveryWindow.cs','src\Integration.cs','src\Profiles.cs','src\Catalog.cs','src\Links.cs','src\Dispatch.cs','src\Editor.cs','src\Guide.cs','src\Health.cs','src\PackageProbe.cs','src\Manager.cs','setup\*.cs')
    New-Item -Path 'setup-bin','artifacts' -ItemType Directory -Force | Out-Null
    dotnet $compiler @common @base /target:winexe /main:SetupApp /define:SETUP_PREVIEW /out:setup-bin\ProfileSetupPreview.exe
    if($LASTEXITCODE){throw 'Setup demo compilation failed.'}
    $version=(Get-Item -LiteralPath 'setup-bin\ProfileSetupPreview.exe').VersionInfo.ProductVersion
    $resources=foreach($name in 'ProfileManager.exe','ThreadGuard.exe','ChatDual.exe','Recovery.exe'){
        $app=Get-Item -LiteralPath "live-build\bin\$name"
        if($app.VersionInfo.ProductVersion -cne $version -or $app.VersionInfo.ProductName -cne 'Chat Account Switcher for Windows'){throw "Rebuild $name first."}
        "/resource:live-build\bin\$name,Payload.$name"
    }
    dotnet $compiler @common @base @resources /r:System.Management.dll src\ThreadGuard.cs src\Taskbar.cs src\AccountProcesses.cs /target:winexe /main:SetupApp '/define:NATIVE;SETUP_NATIVE' /out:setup-bin\ProfileSetup.exe
    if($LASTEXITCODE){throw 'Native setup compilation failed.'}
    foreach($name in 'ProfileSetup.exe','ProfileSetupPreview.exe'){
        $path=(Get-Item -LiteralPath "setup-bin\$name").FullName
        $assembly=[Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes($path))
        $native=$name -eq 'ProfileSetup.exe'
        $expected=if($native){4}else{0}
        if($assembly.EntryPoint.DeclaringType.Name -ne 'SetupApp' -or $assembly.GetManifestResourceNames().Length -ne $expected -or
           ($null -ne $assembly.GetType('ThreadGuard')) -ne $native){throw 'Wrong setup entry point or payload.'}
        foreach($resource in $assembly.GetManifestResourceNames()){
            $stream=$assembly.GetManifestResourceStream($resource)
            try{
                $sha=[Security.Cryptography.SHA256]::Create()
                try{$actual=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','')}finally{$sha.Dispose()}
            }finally{$stream.Dispose()}
            $file=$resource.Substring('Payload.'.Length)
            if($actual -ne (Get-FileHash -LiteralPath "live-build\bin\$file").Hash){throw "Payload mismatch in $name"}
        }
        $hash=(Get-FileHash -LiteralPath $path).Hash.ToLowerInvariant()
        [IO.File]::WriteAllText($path+'.sha256',$hash+'  '+$name+[Environment]::NewLine)
        "Verified $name $version with $expected embedded programs"
    }
    if($Test){
        dotnet $compiler @common @base /target:exe /main:SetupTests '/define:SETUP_PREVIEW;SETUP_TESTS' /out:artifacts\SetupTests.exe verify\SetupTests.cs verify\MigrationTests.cs tests\GalleryCapture.cs
        if($LASTEXITCODE){throw 'Setup tests did not compile.'}
        & .\artifacts\SetupTests.exe
        if($LASTEXITCODE){throw 'Setup tests failed.'}
        python.exe .\setup_package.py $version
        if($LASTEXITCODE){throw 'Setup demo packaging failed.'}
    }
}finally{Pop-Location}
