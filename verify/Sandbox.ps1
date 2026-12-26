# The Store path never uses the fixture driver or shares a host account.
param([Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$ReleaseFolder,
      [Parameter(Mandatory)][ValidatePattern('\A[0-9a-fA-F]{64}\z')][string]$InstallerSha256,
      [switch]$CheckOnly,[switch]$PrepareOnly,[switch]$ExerciseFixture,[ValidateNotNullOrEmpty()][string]$StorePackage,
      [switch]$Fresh,[ValidateNotNullOrEmpty()][string]$UpdatePackage,[switch]$WaitForMemory)
$ErrorActionPreference='Stop'
if($CheckOnly -and ($PrepareOnly -or $ExerciseFixture -or $StorePackage -or $UpdatePackage -or $Fresh -or $WaitForMemory)){
    throw 'CheckOnly takes just the release folder and its independently recorded installer SHA-256.'
}
$release=Get-Item -LiteralPath $ReleaseFolder
if(!$release.PSIsContainer -or ($release.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Expected a release directory.'}
$package=Get-Item -LiteralPath (Join-Path $release.FullName 'ProfileSetup.exe')
$digest=$InstallerSha256.ToUpperInvariant()
$entry=$digest.ToLowerInvariant()+'  ProfileSetup.exe'
$manifest=[IO.File]::ReadAllLines((Join-Path $release.FullName 'SHA256SUMS'))
$listed=@($manifest | Where-Object {$_ -match '  ProfileSetup\.exe$'})
if($package.PSIsContainer -or ($package.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
   (Get-FileHash -LiteralPath $package.FullName).Hash -cne $digest -or
   [IO.File]::ReadAllText($package.FullName+'.sha256').TrimEnd() -cne $entry -or
   $listed.Count -ne 1 -or $listed[0] -cne $entry){
    throw 'The staged installer, release checksums and independently supplied SHA-256 must agree.'
}
if($StorePackage -and $ExerciseFixture){throw 'Choose the signed Store package or the simulated prerequisite, never both.'}
if(($Fresh -and !$StorePackage) -or ($UpdatePackage -and !$Fresh)){throw 'A fresh test needs a Store package. A ChatGPT update requires a fresh test.'}
if($StorePackage){$msix=Get-Item -LiteralPath $StorePackage}
if($UpdatePackage){$update=Get-Item -LiteralPath $UpdatePackage}
$root=Split-Path -Parent $PSScriptRoot
Push-Location $root
try{
    $work=Join-Path $root ('artifacts\guest-'+[Guid]::NewGuid().ToString('N').Substring(0,10))
    $inputDir=Join-Path $work 'input'
    $results=Join-Path $work 'results'
    $legacy=Join-Path $inputDir 'legacy'
    foreach($dir in $inputDir,$results,$legacy){[void][IO.Directory]::CreateDirectory($dir)}
    $staged=Join-Path $inputDir 'ProfileSetup.exe'
    [IO.File]::Copy($package.FullName,$staged)
    if((Get-FileHash -LiteralPath $staged).Hash -cne $digest){throw 'Installer changed during guest staging.'}
    $version=[Diagnostics.FileVersionInfo]::GetVersionInfo($staged).ProductVersion
    $candidate=Select-String -LiteralPath 'src\AssemblyInfo.cs' -Pattern 'AssemblyInformationalVersion\("([^"]+)"\)'
    $earlier=$version -ceq '0.3.0-preview.4'
    if(@($candidate).Count -ne 1 -or (!$CheckOnly -and $earlier) -or
       (!$earlier -and $version -cne $candidate.Matches[0].Groups[1].Value)){
        throw 'Choose the release matching this guest harness. Preview.4 is supported for CheckOnly.'
    }
    [IO.File]::WriteAllText("$inputDir\installer.sha256",$digest)
    [IO.File]::WriteAllText("$results\installer.sha256",$digest)
    $fx=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    $sdk=(& dotnet --version).Trim()
    $compiler=Join-Path (Split-Path (Get-Command dotnet.exe).Source) "sdk\$sdk\Roslyn\bincore\csc.dll"
    $flags=@('/nologo','/platform:x64','/target:exe','/nostdlib',"/lib:$fx",'/r:mscorlib.dll,System.dll,System.Core.dll,System.Windows.Forms.dll,System.Drawing.dll,System.Web.Extensions.dll','/win32manifest:profiles.manifest')
    dotnet $compiler @flags /r:System.Xml.dll,Accessibility.dll "/out:$work\SandboxHost.exe" /main:SandboxHost verify\WindowCheck.cs verify\DesktopAccess.cs verify\PreviewFlow.cs verify\SandboxHost.cs src\Catalog.cs
    if($LASTEXITCODE){throw 'Sandbox client harness compilation failed.'}
    $drivers=@("/lib:$fx\WPF",'/r:UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll','verify\GuestProduct.cs')
    if($earlier){$drivers+='/define:PREVIEW4'}
    dotnet $compiler @flags @drivers "/out:$inputDir\GuestWizard.exe" verify\GuestWizard.cs verify\GuestStandalone.cs
    if($LASTEXITCODE){throw 'Guest wizard harness compilation failed.'}
    if($Fresh -or $CheckOnly){
        foreach($name in 'GuestFreshSetup','GuestFreshProfiles','GuestSettings'){
            dotnet $compiler @flags @drivers "/out:$inputDir\$name.exe" "verify\$name.cs"
            if($LASTEXITCODE){throw "Failed to compile $name"}
        }
        Copy-Item -LiteralPath 'verify\GuestFresh.ps1','verify\GuestCallbacks.ps1' -Destination $inputDir
        if($UpdatePackage -or $CheckOnly){
            Copy-Item -LiteralPath 'verify\GuestUpdate.ps1' -Destination $inputDir
            dotnet $compiler /nologo /platform:x64 /target:library /nostdlib "/lib:$fx" /r:mscorlib.dll,System.dll "/out:$inputDir\Taskbar.dll" src\Taskbar.cs
            if($LASTEXITCODE){throw 'Failed to compile guest window identity check.'}
        }
    }
    # Only the locally compiled drivers run code here. Never load the installer
    # for execution, invoke its entry point or query Windows app registrations.
    $image=[Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes($staged))
    $checks=@('GuestWizard')
    if($Fresh -or $CheckOnly){$checks+='GuestFreshSetup'}
    foreach($script in Get-ChildItem -LiteralPath $PSScriptRoot -Filter 'Guest*.ps1' -File){
        $errors=$null
        [void][Management.Automation.Language.Parser]::ParseFile($script.FullName,[ref]$null,[ref]$errors)
        if($errors.Count){throw "Invalid guest script $($script.Name). $($errors[0].Message)"}
    }
    foreach($name in $checks){
        $driver=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$inputDir\$name.exe"))
        $driver.GetType('GuestProduct',$true).GetMethod('CheckMetadata').Invoke($null,[object[]]@($image))
    }
    "Verified guest inputs for $version. Installer SHA-256 $digest"
    if($CheckOnly){
        "Offline checks complete. No guest started. Evidence in $results"
        return
    }
    $nonce=[Guid]::NewGuid().ToString('N')
    [IO.File]::WriteAllText("$inputDir\run-id.txt",$nonce)
    foreach($script in 'GuestStart','GuestIdentity','GuestLifecycle','GuestStore','GuestShell','GuestRestore'){
        Copy-Item -LiteralPath "verify\$script.ps1" -Destination $inputDir
    }
    function Copy-GuestPackage($msix,[string]$filename,[string]$manifestName){
        if($msix.PSIsContainer -or $msix.Extension -ine '.msix' -or
           ($msix.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Expected an original ChatGPT x64 MSIX.'}
        $staged=Join-Path $inputDir $filename
        [IO.File]::Copy($msix.FullName,$staged)
        if((Get-AuthenticodeSignature -LiteralPath $staged).Status -ne 'Valid'){throw 'Invalid MSIX signature.'}
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip=[IO.Compression.ZipFile]::OpenRead($staged)
        try{
            $reader=[IO.StreamReader]::new($zip.GetEntry('AppxManifest.xml').Open())
            try{[xml]$manifest=$reader.ReadToEnd()}finally{$reader.Dispose()}
        }finally{$zip.Dispose()}
        $identity=$manifest.Package.Identity
        if($identity.Name -cne 'OpenAI.Codex' -or $identity.ProcessorArchitecture -ine 'x64' -or
           $identity.Publisher -ine 'CN=50BDFD77-8903-4850-9FFE-6E8522F64D5B'){throw 'Unexpected app identity.'}
        [IO.File]::WriteAllText("$inputDir\$manifestName",(Get-FileHash -LiteralPath $staged).Hash)
        return [version]$identity.Version
    }
    if($StorePackage){
        $initial=Copy-GuestPackage $msix 'ChatGPT.msix' 'store.sha256'
        "Verified ChatGPT MSIX $initial for the disposable guest."
        if($UpdatePackage){
            $later=Copy-GuestPackage $update 'Update.msix' 'update.sha256'
            if($later -le $initial){throw 'Expected a newer Windows package.'}
            "Verified ChatGPT MSIX update to $later."
        }
    }
    if(!$Fresh){
        $fixture=Join-Path $root 'artifacts\legacy\sample'
        $prior=Join-Path $root 'artifacts\legacy\patch'
        foreach($name in 'ChatDual.exe','ThreadGuard.exe','ProfileManager.exe','Recovery.exe'){
            Copy-Item -LiteralPath (Join-Path $prior $name) -Destination $legacy
        }
        Copy-Item -LiteralPath "$fixture\ChatGPT Launchers\profiles.json" -Destination $legacy
        foreach($folder in 'Codex Desktop','ChatGPT Second'){
            $dir=Join-Path $legacy $folder
            [void][IO.Directory]::CreateDirectory($dir)
            foreach($file in 'Profile.ico','profile.id','ChatDual.before-manager.bak'){
                Copy-Item -LiteralPath "$fixture\$folder\$file" -Destination $dir
            }
        }
    }
    $source=[Security.SecurityElement]::Escape($inputDir)
    $output=[Security.SecurityElement]::Escape($results)
    # Allow more memory for simultaneous desktop windows. Keep the full host reserve.
    $guestMiB=if($StorePackage -and !$UpdatePackage){2048}else{3072}
    $xml=@"
<Configuration>
  <Networking>Disable</Networking>
  <VGpu>Disable</VGpu>
  <AudioInput>Disable</AudioInput>
  <VideoInput>Disable</VideoInput>
  <PrinterRedirection>Disable</PrinterRedirection>
  <ClipboardRedirection>Disable</ClipboardRedirection>
  <MemoryInMB>$guestMiB</MemoryInMB>
  <MappedFolders>
    <MappedFolder><HostFolder>$source</HostFolder><SandboxFolder>C:\PmInput</SandboxFolder><ReadOnly>true</ReadOnly></MappedFolder>
    <MappedFolder><HostFolder>$output</HostFolder><SandboxFolder>C:\PmReports</SandboxFolder><ReadOnly>false</ReadOnly></MappedFolder>
  </MappedFolders>
  <LogonCommand><Command>powershell.exe -NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File C:\PmInput\GuestStart.ps1</Command></LogonCommand>
</Configuration>
"@
    [IO.File]::WriteAllText("$work\Migration.wsb",$xml)
    "Staged $work"
    if($PrepareOnly){return}
    $bundle=Get-AppxPackage -Name MicrosoftWindows.WindowsSandbox
    if($bundle.PackageFamilyName -cne 'MicrosoftWindows.WindowsSandbox_cw5n1h2txyewy' -or
        $bundle.Status -ne 'Ok' -or $bundle.SignatureKind -notin 'Store','System'){
        throw 'The Windows Sandbox CLI is required for guest cleanup. No guest was launched.'
    }
    $cli=Join-Path $bundle.InstallLocation 'wsb.exe'
    function Get-GuestIds {
        $json=& $cli list --raw
        if($LASTEXITCODE){throw 'Cannot list the test environments.'}
        ($json | Out-String | ConvertFrom-Json).WindowsSandboxEnvironments | ForEach-Object {if($_.Id){$_.Id}}
    }
    function Invoke-GuestCheck([string]$name){
        $line="powershell.exe -NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File C:\PmInput\$name.ps1"
        $json=& $cli exec --id $guestId --run-as ExistingLogin --command $line --raw
        if($LASTEXITCODE -or ($json | Out-String | ConvertFrom-Json).ExitCode -ne 0){
            throw "Guest check $name failed. See $results."
        }
    }
    if($WaitForMemory){
        # Wait only after staging, so copying an MSIX cannot consume the reserve.
        $minimum=$guestMiB+2200
        if((Get-CimInstance Win32_PerfFormattedData_PerfOS_Memory -Property AvailableMBytes).AvailableMBytes -lt $minimum){
            $tag='ProfileManagerSandbox-'+[Guid]::NewGuid().ToString('N')
            try{
                "Waiting for $minimum MiB available before starting a private Sandbox."
                Register-CimIndicationEvent -SourceIdentifier $tag -Query "SELECT * FROM __InstanceModificationEvent WITHIN 12 WHERE TargetInstance ISA 'Win32_PerfFormattedData_PerfOS_Memory' AND TargetInstance.AvailableMBytes >= $minimum" | Out-Null
                if(!(Wait-Event -SourceIdentifier $tag -Timeout 720)){throw 'Not enough memory. No guest was started.'}
            }finally{Unregister-Event -SourceIdentifier $tag -ErrorAction SilentlyContinue}
        }
    }
    if(@(Get-GuestIds).Count){throw 'Another Sandbox already exists. No test guest was launched.'}
    $identified=$false
    try{
        & "$work\SandboxHost.exe"
        $wizardExit=$LASTEXITCODE
        if($wizardExit -eq 3){throw "Sandbox needs $guestMiB MiB plus a 2 GiB host reserve. No guest was started."}
        $sessions=@(Get-GuestIds)
        if($sessions.Count -ne 1){throw 'Cannot uniquely identify the new Sandbox. Check the guest state.'}
        $guestId=$sessions[0]
        Invoke-GuestCheck 'GuestIdentity'
        if([IO.File]::ReadAllText("$results\run-confirmation.txt") -cne $nonce){throw 'Sandbox identity mismatch.'}
        $identified=$true
        $verdict=[IO.File]::ReadAllText("$results\finished.txt").Trim()
        if($wizardExit -eq 0 -and $verdict -eq 'STORE_READY'){
            if($Fresh){
                $phases=@('GuestFresh')
                if($UpdatePackage){$phases+='GuestUpdate'}
                foreach($phase in $phases){
                    try{Invoke-GuestCheck $phase}
                    finally{
                        foreach($report in $phase,'GuestCallbacks'){
                            if(Test-Path -LiteralPath "$results\$report.txt"){Get-Content -LiteralPath "$results\$report.txt"}
                        }
                    }
                }
                . "$PSScriptRoot\FreshResult.ps1"
                Complete-FreshRun $results
                return
            }
            foreach($phase in 'GuestLifecycle','GuestRestore'){
                Invoke-GuestCheck $phase
                Get-Content -LiteralPath "$results\$phase.txt"
            }
            [IO.File]::WriteAllText("$results\finished.txt",'PASS')
            'Store-backed native migration, repair and uninstall passed.'
            return
        }
        if($StorePackage -or $wizardExit -ne 9 -or $verdict -ne 'PREREQUISITE'){throw "Guest tests incomplete. See $results."}
        if(!$ExerciseFixture){throw 'The guest has no compatible Store package. Only refusal checks ran.'}
        & "$PSScriptRoot\BuildGuestFixture.ps1" -Run (Split-Path -Leaf $work) -InstallerSha256 $digest
        foreach($phase in 'GuestLifecycle','GuestShell','GuestRestore'){
            Invoke-GuestCheck $phase
            Get-Content -LiteralPath "$results\$phase.txt"
        }
        Write-Warning 'The isolated Windows checks passed with a test prerequisite. Positive Store-backed wizard acceptance is still pending.'
    }finally{
        if($identified){
            & $cli stop --id $guestId --raw
            if($LASTEXITCODE -or @(Get-GuestIds) -contains $guestId){throw 'Test guest cleanup could not be confirmed.'}
            'Test guest removed.'
        }
    }
}finally{Pop-Location}
