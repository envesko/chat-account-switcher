param([switch]$Preview,[switch]$MeasureTraffic)
$ErrorActionPreference='Stop'
$here=Split-Path -Parent $PSScriptRoot
Push-Location $here
try {
    $guard=Join-Path $here 'live-build\bin\ThreadGuard.exe'
    if(!$Preview -and !(Test-Path -LiteralPath $guard -PathType Leaf)){throw 'Build the native programs with live-build\build.ps1 before verifying windows.'}
    New-Item -ItemType Directory -Path artifacts -Force | Out-Null
    $fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    $sdk=(& dotnet --version).Trim()
    $csc=Join-Path (Split-Path (Get-Command dotnet.exe).Source) "sdk\$sdk\Roslyn\bincore\csc.dll"
    # Only the harness includes the offline sample seeder. The UI comes from the native build.
    $sample=@()
    if($MeasureTraffic){$sample=@('/define:SOCKET_SAMPLE','/r:System.Management.dll','verify\SocketSample.cs')}
    dotnet $csc /nologo /platform:x64 /target:exe /nostdlib "/lib:$fx" /r:mscorlib.dll,System.dll,System.Core.dll,System.Windows.Forms.dll,System.Drawing.dll,System.Web.Extensions.dll,Accessibility.dll /win32manifest:profiles.manifest /out:artifacts\WindowCheck.exe verify\WindowCheck.cs verify\DesktopAccess.cs verify\PreviewFlow.cs src\Catalog.cs @sample
    if($LASTEXITCODE){throw 'Window tests did not build'}
    if($Preview){
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $exe=Get-Item -LiteralPath 'preview\ProfileManagerPreview.exe'
        $package=Join-Path $here "dist\ChatAccountSwitcher-ManagerDemo-$($exe.VersionInfo.ProductVersion)-win-x64.zip"
        $digest=Get-FileHash -LiteralPath $package
        if(([IO.File]::ReadAllText("$package.sha256").Trim()) -cne ($digest.Hash.ToLowerInvariant()+'  '+(Split-Path $package -Leaf))){throw 'Unexpected archive hash'}
        $folder=Join-Path $here ('artifacts\demo-'+[Guid]::NewGuid().ToString('N').Substring(0,10))
        $zip=[IO.Compression.ZipFile]::OpenRead($package)
        try{
            if(($zip.Entries.FullName -join '|') -cne 'ProfileManagerPreview.exe|Gallery.html|README.md'){throw 'Unexpected archive contents'}
            [IO.Compression.ZipFileExtensions]::ExtractToDirectory($zip,$folder)
        }finally{$zip.Dispose()}
        if((Get-FileHash -LiteralPath $exe.FullName).Hash -ne (Get-FileHash -LiteralPath "$folder\ProfileManagerPreview.exe").Hash){throw 'Unexpected demo executable'}
        Copy-Item -LiteralPath '.\artifacts\WindowCheck.exe' -Destination $folder
        & "$folder\WindowCheck.exe" preview "$here\artifacts\preview-flow"
    }else{
        & .\artifacts\WindowCheck.exe timeout-probe "$here\artifacts\timeout"
        if($LASTEXITCODE){throw 'Private test timeout cleanup failed'}
        & .\artifacts\WindowCheck.exe $guard "$here\artifacts\candidate"
    }
    if($LASTEXITCODE){throw "Window check failed with exit code $LASTEXITCODE"}
} finally { Pop-Location }
