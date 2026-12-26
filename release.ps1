# Build an isolated, unsigned candidate or check a previously assembled folder.
[CmdletBinding(DefaultParameterSetName='Build')]
param(
    [Parameter(ParameterSetName='Build')][switch]$PrivateDesktop,
    [Parameter(ParameterSetName='Build')][switch]$MeasureTraffic,
    [Parameter(ParameterSetName='Check', Mandatory=$true)][string]$Verify
)
$ErrorActionPreference='Stop'
if($MeasureTraffic -and !$PrivateDesktop){throw 'Traffic measurement requires -PrivateDesktop.'}

function Confirm-ReleaseProgram([string]$File, [string]$Product, [string]$Version) {
    $metadata=(Get-Item -LiteralPath $File).VersionInfo
    if($metadata.ProductName -cne $Product -or $metadata.ProductVersion -cne $Version -or
       $metadata.CompanyName -cne 'Envesko') {
        throw "Unexpected product or version for $File"
    }
}

function Confirm-ReleaseFolder([string]$Folder, [string]$Version) {
    $installer=Join-Path $Folder 'ProfileSetup.exe'
    Confirm-ReleaseProgram $installer 'Chat Account Switcher Setup' $Version
    python.exe "$PSScriptRoot\release_package.py" verify $Folder $Version
    if($LASTEXITCODE){throw 'Release verification failed.'}
    $app=[Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes($installer))
    $expected='Payload.ChatDual.exe|Payload.ProfileManager.exe|Payload.Recovery.exe|Payload.ThreadGuard.exe'
    if($app.EntryPoint.DeclaringType.Name -cne 'SetupApp' -or
       (($app.GetManifestResourceNames() | Sort-Object) -join '|') -cne $expected) {
        throw 'Unexpected setup program or embedded resources.'
    }
}

if($PSCmdlet.ParameterSetName -eq 'Check'){
    $folder=(Resolve-Path -LiteralPath $Verify).ProviderPath
    $version=(Get-Item -LiteralPath "$folder\ProfileSetup.exe").VersionInfo.ProductVersion
    Confirm-ReleaseFolder $folder $version
    "Verified Chat Account Switcher $version in $folder"
    return
}

# Start with source only. No local binaries, screenshots, private profiles or prior reports.
$work=Join-Path $PSScriptRoot ('artifacts\r-'+[Guid]::NewGuid().ToString('N').Substring(0,10))
[void][IO.Directory]::CreateDirectory((Split-Path -Parent $work))
New-Item -ItemType Directory -Path $work | Out-Null
"Clean build directory $work"
$inputs=@(
    'build.ps1','build-setup.ps1','live-build\build.ps1','profiles.manifest',
    'package.py','setup_package.py','release_package.py','docs\Preview.md','docs\SetupPreview.md',
    'README.md','QUICKSTART.md','PRIVACY.md','SUPPORT.md','SECURITY.md','RELEASE-NOTES.md','LICENSE',
    'verify\PackageCheck.py','verify\ReleaseCheck.py','verify\SetupTests.cs','verify\MigrationTests.cs',
    'verify\FreshResult.ps1','verify\FreshResultTests.ps1','verify\SetupShortcut.ps1',
    'verify\SetupFlow.cs','verify\SetupFlow.ps1','verify\WindowCheck.cs','verify\WindowCheck.ps1','verify\PreviewFlow.cs',
    'verify\DesktopAccess.cs','verify\SocketSample.cs'
)
foreach($dir in 'assets','src','setup','tests'){
    foreach($file in Get-ChildItem -LiteralPath "$PSScriptRoot\$dir" -File){
        if($file.Extension -eq '.cs' -or ($dir -eq 'assets' -and $file.Extension -eq '.ico')){
            $inputs+="$dir\$($file.Name)"
        }
    }
}
foreach($item in $inputs){
    $target=Join-Path $work $item
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $target))
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $item) -Destination $target
}

Push-Location -LiteralPath $work
try {
    $attribute=Select-String -LiteralPath 'src\AssemblyInfo.cs' -Pattern 'AssemblyInformationalVersion\("([^"]+)"\)'
    if(@($attribute).Count -ne 1){throw 'Expected a single version in AssemblyInfo.cs.'}
    $version=$attribute.Matches[0].Groups[1].Value
    & .\build.ps1 -Package
    Confirm-ReleaseProgram 'preview\ProfileManagerPreview.exe' 'Chat Account Switcher Preview' $version
    python.exe .\verify\PackageCheck.py $version
    if($LASTEXITCODE){throw 'Manager demo checks failed.'}

    & .\build-setup.ps1 -Test
    $installer='setup-bin\ProfileSetup.exe'
    Confirm-ReleaseProgram $installer 'Chat Account Switcher Setup' $version
    Confirm-ReleaseProgram 'setup-bin\ProfileSetupPreview.exe' 'Chat Account Switcher Setup Preview' $version
    $hash=(Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash
    & .\verify\FreshResultTests.ps1
    & .\verify\SetupShortcut.ps1
    python.exe .\verify\ReleaseCheck.py
    if($LASTEXITCODE){throw 'Release packaging checks failed.'}
    if($PrivateDesktop){
        & .\verify\WindowCheck.ps1 -Preview -MeasureTraffic:$MeasureTraffic
        & .\verify\WindowCheck.ps1 -MeasureTraffic:$MeasureTraffic
        & .\verify\SetupFlow.ps1 -MeasureTraffic:$MeasureTraffic
    }else{
        'Skipped private desktop UI checks. Add -PrivateDesktop to include them.'
    }

    $dist=Join-Path $PSScriptRoot 'dist'
    $name=python.exe .\release_package.py stage $dist $version $hash
    if($LASTEXITCODE -or @($name).Count -ne 1){throw 'Could not assemble release.'}
    $folder=Join-Path $dist $name
    # Build setup has already loaded the installer for reflection. Inspect the
    # staged bytes in a fresh process so .NET Framework cannot reuse that load.
    Confirm-ReleaseProgram (Join-Path $folder 'ProfileSetup.exe') 'Chat Account Switcher Setup' $version
    & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File $PSCommandPath -Verify $folder
    if($LASTEXITCODE){throw 'Staged release verification failed.'}
    # Guest metadata verification also needs its own assembly load context.
    # CheckOnly never starts Windows Sandbox or reads a Windows profile.
    & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File "$PSScriptRoot\verify\Sandbox.ps1" -CheckOnly -ReleaseFolder $folder -InstallerSha256 $hash
    if($LASTEXITCODE){throw 'Guest driver checks failed.'}
    "Verified local candidate $folder"
    "Installer SHA-256 $hash"
} finally {
    Pop-Location
}
