param([switch]$MeasureTraffic)
$ErrorActionPreference='Stop'
$here=Split-Path -Parent $PSScriptRoot
Push-Location $here
try {
    $preview=Get-Item -LiteralPath 'setup-bin\ProfileSetupPreview.exe'
    if($preview.VersionInfo.ProductName -cne 'Chat Account Switcher Setup Preview'){
        throw 'Build the offline setup preview before running this check.'
    }
    $work=Join-Path $here ('artifacts\setup-run-'+[Guid]::NewGuid().ToString('N').Substring(0,10))
    New-Item -ItemType Directory -Path $work | Out-Null
    $fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    $sdk=(& dotnet --version).Trim()
    $compiler=Join-Path (Split-Path (Get-Command dotnet.exe).Source) "sdk\$sdk\Roslyn\bincore\csc.dll"
    $harness=Join-Path $work 'SetupFlow.exe'
    $sample=@()
    if($MeasureTraffic){$sample=@('/define:SOCKET_SAMPLE','/r:System.Management.dll','verify\SocketSample.cs')}
    dotnet $compiler /nologo /platform:x64 /target:exe /define:SETUP_FLOW /nostdlib "/lib:$fx" /r:mscorlib.dll,System.dll,System.Core.dll,System.Windows.Forms.dll,System.Drawing.dll,System.Web.Extensions.dll,Accessibility.dll /win32manifest:profiles.manifest "/out:$harness" verify\WindowCheck.cs verify\DesktopAccess.cs verify\PreviewFlow.cs verify\SetupFlow.cs src\Catalog.cs @sample
    if($LASTEXITCODE){throw 'Setup flow checks did not build.'}
    foreach($scenario in 'setup','migration-cancel','migration'){
        $folder=$work
        if($scenario -ne 'setup'){
            # Leave room for the demo's 64-character registry filenames on Windows.
            $folder=Join-Path $here ('artifacts\mig-'+[Guid]::NewGuid().ToString('N').Substring(0,10))
            New-Item -ItemType Directory -Path $folder | Out-Null
            Copy-Item -LiteralPath $harness -Destination $folder
        }
        Copy-Item -LiteralPath $preview.FullName -Destination $folder
        $test=Join-Path $folder 'SetupFlow.exe'
        & $test $scenario "$here\artifacts\$scenario-flow"
        if($LASTEXITCODE){throw "Private desktop $scenario flow failed with exit code $LASTEXITCODE"}
    }
} finally { Pop-Location }
