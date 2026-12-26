$ErrorActionPreference='Stop'
if($env:USERNAME -ine 'WDAGUtilityAccount' -or
   ![Security.Principal.WindowsIdentity]::GetCurrent().Name.EndsWith('\WDAGUtilityAccount',[StringComparison]::OrdinalIgnoreCase) -or
   [Environment]::GetFolderPath('LocalApplicationData') -ine 'C:\Users\WDAGUtilityAccount\AppData\Local' -or
   $PSScriptRoot -ine 'C:\PmInput' -or !(Test-Path -LiteralPath C:\PmReports) -or
   !(Test-Path -LiteralPath C:\PmGuest\guest.ok) -or !(Test-Path -LiteralPath C:\PmGuest\GuestWizard.exe) -or
   [IO.File]::ReadAllText('C:\PmReports\finished.txt').Trim() -cne 'STORE_READY'){exit 32}
. "$PSScriptRoot\GuestStore.ps1"
$guest='C:\PmGuest'
$base=Join-Path $env:LOCALAPPDATA 'Envesko'
$shared=Join-Path $base 'ChatGPT Launchers'
$programs=[Environment]::GetFolderPath('Programs')
$desktop=[Environment]::GetFolderPath('DesktopDirectory')
$catalog=Join-Path $shared 'profiles.json'
$shell=New-Object -ComObject WScript.Shell

$phase='preflight'
function Write-Update([string]$line){
    [IO.File]::AppendAllText('C:\PmReports\GuestUpdate.txt',$line+[Environment]::NewLine)
}
function Wait-Check([int]$seconds,[scriptblock]$ready,[string]$reason){
    $time=[Diagnostics.Stopwatch]::StartNew()
    do{
        if(& $ready){return}
        Start-Sleep -Milliseconds 400
    }while($time.Elapsed.TotalSeconds -lt $seconds)
    throw $reason
}
# The launcher and monitor write these files while the guest polls them.
# Allow an in-progress write to finish without blocking either process.
function Read-GuestState([string]$file){
    if(!(Test-Path -LiteralPath $file)){return}
    try{$stream=[IO.File]::Open($file,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::ReadWrite)}
    catch [IO.FileNotFoundException]{return}
    try{
        $reader=[IO.StreamReader]::new($stream)
        try{$reader.ReadToEnd()}finally{$reader.Dispose()}
    }finally{$stream.Dispose()}
}
function Get-LaunchStep([string]$folder){
    $line=Read-GuestState "$folder\launch-status.txt"
    if($line -match '^\S+ (blocked|isolated-started|isolated-already-open|checking-package|starting-package|compatibility-verified)'){return $Matches[1]}
    'pending'
}
function Test-Compatibility([string]$name){
    $folder=$roots[$name]
    $launch=Start-Process -FilePath "$folder\ChatDual.exe" -ArgumentList '--check' -WorkingDirectory $folder -WindowStyle Hidden -PassThru
    if(!$launch.WaitForExit(35000) -or $launch.ExitCode -ne 0){throw "Compatibility process failed ($name)."}
    Wait-Check 35 {
        $step=Get-LaunchStep $folder
        if($step -eq 'blocked'){throw 'Package failed the launcher storage check.'}
        $step -eq 'compatibility-verified'
    } 'No compatibility marker.'
    if([IO.File]::ReadAllText("$folder\compatible-package.txt") -cne ('isolation-dual-v1/'+(Get-GuestStoreIdentity)) -or
       (Get-ChildItem -LiteralPath $folder -Filter 'probe-*') -or (Test-Path -LiteralPath "$folder\desktop.pid")){throw 'Unexpected compatibility probe state.'}
    Write-Update "PASS $name compatibility and storage check completed without opening Desktop."
}
function Get-Window([string]$name,[string]$version){
    $folder=$roots[$name]
    $stamp=Read-GuestState "$folder\desktop.pid"
    if(!$stamp -or $stamp -notmatch '^(\d+) (\d+)$'){return}
    $p=Get-Process -Id ([int]$Matches[1]) -ErrorAction SilentlyContinue
    if(!$p -or $p.HasExited -or $p.ProcessName -ine 'ChatGPT' -or $p.MainWindowHandle -eq [IntPtr]::Zero -or
       $stamp -cne ($p.Id.ToString()+' '+$p.StartTime.ToUniversalTime().Ticks) -or !$p.Responding -or
       !$p.Path.EndsWith("\$version\app\ChatGPT.exe",[StringComparison]::OrdinalIgnoreCase)){return}
    try{
        if([TaskbarProfile]::Read($p.MainWindowHandle,5) -cne ('Envesko.ChatGPT.'+$ids[$name]) -or
           [TaskbarProfile]::Read($p.MainWindowHandle,3) -ine "$folder\Profile.ico,0"){return}
    }catch [Runtime.InteropServices.COMException]{return}
    $stamp
}
function Open-GuestWindow([string[]]$names,[string]$version){
    $requests=foreach($name in $names){
        $link=Join-Path $desktop "ChatGPT $name.lnk"
        $entry=$shell.CreateShortcut($link)
        if($entry.TargetPath -ine "$($roots[$name])\ChatDual.exe" -or $entry.Arguments){throw 'Unexpected profile link.'}
        [Diagnostics.ProcessStartInfo]::new($link)
    }
    # Dispatch both shortcuts before waiting for either taskbar identity.
    foreach($request in $requests){
        $child=[Diagnostics.Process]::Start($request)
        if($child){$child.Dispose()}
    }
    foreach($name in $names){
        Wait-Check 75 {
            if((Get-LaunchStep $roots[$name]) -eq 'blocked'){throw 'Launcher stopped.'}
            [bool](Get-Window $name $version)
        } 'Profile did not acquire its taskbar identity.'
        Write-Update "PASS $name shortcut opened its own responsive ChatGPT process with a profile-specific taskbar ID and icon."
    }
}
function Confirm-WindowPair([string]$version){
    $one=Get-Window 'Personal' $version
    $two=Get-Window 'Business' $version
    if(!$one -or !$two -or $one -eq $two -or (Test-Path -LiteralPath ($roots.Studio+'\desktop.pid'))){throw 'Wrong live profile set.'}
    # Only compare locally. Never persist process arguments.
    $main=@(Get-CimInstance Win32_Process -Filter "Name='ChatGPT.exe'" | Where-Object {$_.CommandLine -notlike '* --type=*'})
    if($main.Count -ne 2){throw 'Unexpected additional Desktop instance.'}
    foreach($name in 'Personal','Business'){
        $window=Get-Window $name $version
        if(!$window){throw 'Profile window closed during verification.'}
        $windowId=[int]($window -split ' ')[0]
        $row=@($main | Where-Object ProcessId -eq $windowId)
        if($row.Count -ne 1 -or $row[0].CommandLine -cne ('"'+$row[0].ExecutablePath+'" --user-data-dir="'+$roots[$name]+'\DesktopData"')){
            throw 'Unexpected user-data directory.'
        }
    }
    Write-Update 'PASS exactly two isolated windows. Separate data paths, Studio closed, no default instance.'
}

function Read-Recovery {
    Read-GuestState "$shared\recovery.log"
}
function Show-Deployment([datetime]$since){
    $records=@(Get-WinEvent -FilterHashtable @{LogName='Microsoft-Windows-AppXDeploymentServer/Operational';Id=603,400;StartTime=$since} -ErrorAction SilentlyContinue)
    $starts=@{}
    $matched=$false
    [array]::Reverse($records)
    foreach($event in $records){
        if($event.Properties.Count -lt 2){continue}
        $value=[string]$event.Properties[1].Value
        if([string]$event.Properties[0].Value -notmatch '^\d+$'){continue}
        # AppX can identify an offline deployment by its source file. Keep only
        # the classification so the report never includes a path or URL.
        if($value -match 'OpenAI\.Codex_' -or $value -match '(?:^|[\\/])Update\.msix$'){
            $kind=if($value -ceq 'OpenAI.Codex_2p2nqsd0c76g0'){'family'}elseif($value -cmatch '^OpenAI\.Codex_[0-9.]+_x64__2p2nqsd0c76g0$'){'package'}else{'path'}
            Write-Update ("Guest event "+$event.Id+" operation "+$event.Properties[0].Value+" target "+$kind)
            if([string]$event.Properties[0].Value -eq '1' -and $event.ActivityId -and $event.ActivityId -ne [guid]::Empty){
                if($event.Id -eq 603 -and $value -match '(?:^|[\\/])Update\.msix$'){$starts[$event.ActivityId]=$event.TimeCreated}
                if($event.Id -eq 400 -and $kind -eq 'package' -and $starts.ContainsKey($event.ActivityId)){
                    $elapsed=($event.TimeCreated-$starts[$event.ActivityId]).TotalSeconds
                    Write-Update ("Guest MSIX deployment duration in seconds "+[math]::Ceiling($elapsed))
                    $matched=$true
                }
            }
        }
    }
    Write-Update ("Guest MSIX events shared a nonempty activity ID: "+$matched)
}
try{
    if(!(Test-Path -LiteralPath "$guest\fresh.ok") -or !(Test-Path -LiteralPath "$PSScriptRoot\update.sha256") -or
       (Test-Path -LiteralPath "$shared\recovery.off") -or (Get-Process -Name Recovery,ChatGPT,Codex -ErrorAction SilentlyContinue)){
        throw 'A completed clean test and idle guest are required.'
    }
    Confirm-GuestStore
    $before=Get-GuestStoreIdentity
    $expected=[IO.File]::ReadAllText("$PSScriptRoot\update.sha256").Trim()
    $file="$guest\Update.msix"
    [IO.File]::Copy("$PSScriptRoot\Update.msix",$file)
    if($expected -cnotmatch '^[0-9A-F]{64}$' -or (Get-FileHash -LiteralPath $file).Hash -cne $expected){throw 'Wrong update bytes.'}
    [void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$PSScriptRoot\Taskbar.dll"))
    $profiles=@((Get-Content -LiteralPath $catalog -Raw | ConvertFrom-Json).Profiles)
    if($profiles.Count -ne 3 -or ($profiles.Name | Sort-Object) -join ',' -cne 'Business,Personal,Studio'){throw 'Expected the three new profiles.'}
    $roots=@{}
    $ids=@{}
    foreach($p in $profiles){
        if($p.Id -cnotmatch '^[0-9a-f]{32}$' -or $p.Archived){throw 'Expected newly created profile records.'}
        $ids[$p.Name]=$p.Id
        $roots[$p.Name]="$base\Profiles\$($p.Id)"
    }
    $phase='Personal compatibility'
    Test-Compatibility Personal
    $phase='Business compatibility'
    Test-Compatibility Business
    $phase='back-to-back initial profile launches'
    Open-GuestWindow @('Personal','Business') $before
    Confirm-WindowPair $before
    $phase='recovery monitor'
    Wait-Check 15 {([regex]::Matches([string](Read-Recovery),'Tracking an isolated window')).Count -ge 2} 'Watcher did not track both profiles.'
    $watchers=@(Get-Process -Name Recovery -ErrorAction SilentlyContinue)
    if($watchers.Count -ne 1 -or $watchers[0].Path -ine "$shared\Recovery.exe"){throw 'Expected one installed watcher.'}
    Write-Update 'PASS a single recovery watcher observed both live guest profiles.'
    $phase='synthetic callback'
    & "$PSScriptRoot\GuestCallbacks.ps1" -Mode Running
    $callbackOK=$LASTEXITCODE -eq 0
    if(!$callbackOK){Write-Update 'FAIL synthetic callback checks. Checking recovery independently.'}
    $phase='pre-update identity'
    Confirm-WindowPair $before
    $old=@((Get-Window Personal $before),(Get-Window Business $before))
    if((Get-GuestStoreIdentity) -cne $before -or $watchers[0].HasExited){throw 'Unexpected package or watcher change.'}
    $phase='guest package update'
    $since=Get-Date
    Write-Update "Updating only the synthetic guest package from $before. SHA-256 $expected"
    # Windows closes the two verified guest windows as part of MSIX deployment.
    Add-AppxPackage -Path $file -ForceApplicationShutdown -ErrorAction Stop
    $after=Get-GuestStoreIdentity
    if($after -eq $before -or [version]($after.Split('_')[1]) -le [version]($before.Split('_')[1])){throw 'Version did not increase.'}
    Write-Update "PASS Windows registered $after with a valid Store identity."
    Show-Deployment $since
    $phase='automatic recovery'
    $detected=$true
    try{Wait-Check 20 {(Read-Recovery) -match 'Registration started for 2 active profiles'} 'Missing recovery event.'}
    catch{$detected=$false}
    if($detected){
        Wait-Check 210 {(Read-Recovery) -match 'Restored|Recovery incomplete|Cancelled'} 'No recovery result.'
        if([string](Read-Recovery) -notmatch 'Restored'){throw 'Automatic recovery did not complete.'}
        Confirm-WindowPair $after
        foreach($name in 'Personal','Business'){
            $replacement=Get-Window $name $after
            if(!$replacement -or $replacement -cin $old){throw 'Expected a new process.'}
        }
        Write-Update 'PASS automatic recovery reopened only the two previous profiles on the newer build.'
    }else{
        Write-Update 'NOT CONFIRMED no matching registration start was observed for both windows.'
        if(!(Get-Process -Name ChatGPT -ErrorAction SilentlyContinue) -and (Read-Recovery) -notmatch 'Registration started'){
            $phase='manual recovery'
            Open-GuestWindow Personal $after
            Open-GuestWindow Business $after
            Confirm-WindowPair $after
            Write-Update 'PASS manual reopen on the updated package.'
        }
    }
    if(!$detected -or !$callbackOK -or (Test-Path -LiteralPath "$guest\callbacks-failed.txt")){exit 1}
}catch{
    Write-Update ("STOP "+$phase+" at line "+$_.InvocationInfo.ScriptLineNumber+" "+$_.Exception.GetType().Name+" HRESULT "+$_.Exception.HResult)
    if($_.Exception -is [Management.Automation.RuntimeException] -and $_.Exception.Message -match '^[a-zA-Z .()]+$'){
        Write-Update $_.Exception.Message
    }
    if($roots){
        foreach($name in 'Personal','Business','Studio'){
            if($roots[$name]){Write-Update ($name+' last launch state '+(Get-LaunchStep $roots[$name]))}
        }
    }
    if($phase -eq 'guest package update' -and $since){Show-Deployment $since}
    exit 1
}finally{
    foreach($line in ([string](Read-Recovery) -split '\r?\n')){
        if($line -match '^\S+ (Listening for package registration|Tracking an isolated window|Registration started for [0-9]+ active profiles|Waiting for the updated package to settle\.\.\.|Checking profile storage isolation|Opening an isolated profile|Restored|Cancelled|Recovery incomplete|Watcher stopped: \w+|Tracking unavailable: \w+|Stopped: \w+)$'){
            Write-Update ('Watcher: '+$Matches[1])
        }
    }
}
