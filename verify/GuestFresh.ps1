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

$installed=Join-Path $shared 'ProfileSetup.exe'
$start=Join-Path $programs 'Chat Account Switcher.lnk'
$app='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Envesko.ProfileManager'
$progId='HKEY_CURRENT_USER\Software\Classes\Envesko.ChatGPT.ThreadGuard\shell\open\command'
$capabilities='Software\Envesko\ProfileManager\Capabilities'
$regApps='HKEY_CURRENT_USER\Software\RegisteredApplications'
function Write-Check([string]$line){
    [IO.File]::AppendAllText('C:\PmReports\GuestFresh.txt',$line+[Environment]::NewLine)
}
function Invoke-Action([string]$tool,[string]$mode){
    Confirm-GuestStore
    $lines=@(& "$guest\GuestFresh$tool.exe" $mode)
    $result=$LASTEXITCODE
    foreach($line in $lines){Write-Check $line}
    if($result){throw "Failed $tool $mode."}
    Confirm-GuestStore
}
function Confirm-Installation {
    $entry=Get-ItemProperty -LiteralPath $app
    $receipt=Get-Content -LiteralPath "$shared\setup-state.json" -Raw | ConvertFrom-Json
    if($entry.UninstallString -cne ('"'+$installed+'" --uninstall') -or $entry.ModifyPath -cne ('"'+$installed+'"') -or
        $entry.DisplayName -cne 'Chat Account Switcher' -or $entry.DisplayVersion -cne $receipt.Version -or $entry.InstallLocation -ine $shared -or $receipt.MigratedFrom -or
        (Get-FileHash -LiteralPath $installed).Hash -ne (Get-FileHash -LiteralPath "$guest\ProfileSetup.exe").Hash -or
        !$receipt.Options.Recovery -or !$receipt.Options.Guard -or !$receipt.Options.Desktop -or
        (Test-Path -LiteralPath "$shared\recovery.off")){throw 'Installed apps or saved choices do not match.'}
    foreach($folder in $programs,$desktop){
        $link=Join-Path $folder 'Chat Account Switcher.lnk'
        if(!(Test-Path -LiteralPath $link) -or $shell.CreateShortcut($link).TargetPath -ine "$shared\ProfileManager.exe"){throw 'Manager shortcut mismatch.'}
    }
    if([Microsoft.Win32.Registry]::GetValue($progId,'',$null) -cne ('"'+$shared+'\ThreadGuard.exe" "%1"') -or
       [Microsoft.Win32.Registry]::GetValue($regApps,'Chat Account Switcher Thread Guard',$null) -cne $capabilities -or
       [Microsoft.Win32.Registry]::GetValue("HKEY_CURRENT_USER\$capabilities\URLAssociations",'codex',$null) -cne 'Envesko.ChatGPT.ThreadGuard'){
        throw 'Protocol advertisement missing.'
    }
    Write-Check 'PASS Windows app entry, both manager links, enabled recovery and advertised Thread Guard. Browser choice unchanged.'
}
function Confirm-Retained {
    foreach($path in $retained.Keys){
        if((Get-FileHash -LiteralPath $path).Hash -cne $retained[$path]){throw 'Retained data changed.'}
    }
}
function Confirm-Launchers {
    $hash=(Get-FileHash -LiteralPath "$shared\ChatDual.exe").Hash
    foreach($profile in $profiles){
        $target="$base\Profiles\$($profile.Id)\ChatDual.exe"
        if((Get-FileHash -LiteralPath $target).Hash -ne $hash){throw 'Launcher mismatch.'}
        foreach($folder in $desktop,$programs){
            $link=Join-Path $folder "ChatGPT $($profile.Name).lnk"
            if(!(Test-Path -LiteralPath $link) -or $shell.CreateShortcut($link).TargetPath -ine $target){throw 'Profile shortcut mismatch.'}
        }
    }
}
try{
    if((Test-Path -LiteralPath $base) -or (Test-Path -LiteralPath $app)){throw 'Expected a new installation.'}
    $settings=@(Get-AppxPackage -Name windows.immersivecontrolpanel -ErrorAction SilentlyContinue).Count
    Write-Check "Windows Settings package registrations in guest: $settings"
    Invoke-Action Setup cancel
    if((Test-Path -LiteralPath $base) -or (Test-Path -LiteralPath $app) -or (Test-Path -LiteralPath $start) -or
       (Test-Path -LiteralPath "$desktop\Chat Account Switcher.lnk") -or
       $null -ne [Microsoft.Win32.Registry]::GetValue($progId,'',$null) -or
       $null -ne [Microsoft.Win32.Registry]::GetValue($regApps,'Chat Account Switcher Thread Guard',$null)){
        throw 'Cancelling setup left installation files or Windows integration behind.'
    }
    Write-Check 'PASS cancelled setup left no application folder, manager shortcuts or registrations.'
    Invoke-Action Setup install
    Confirm-Installation
    Invoke-Action Profiles create
    $profiles=@((Get-Content -LiteralPath $catalog -Raw | ConvertFrom-Json).Profiles)
    if($profiles.Count -ne 3){throw 'Expected three profiles.'}
    Confirm-Launchers
    $retained=@{}
    $retained[$catalog]=(Get-FileHash -LiteralPath $catalog).Hash
    foreach($profile in $profiles){
        $folder="$base\Profiles\$($profile.Id)"
        $retained["$folder\profile.id"]=(Get-FileHash -LiteralPath "$folder\profile.id").Hash
        foreach($part in 'Home','DesktopData'){
            $file="$folder\$part\synthetic-test.txt"
            [IO.File]::WriteAllText($file,($profile.Name+' '+$part))
            $retained[$file]=(Get-FileHash -LiteralPath $file).Hash
        }
    }
    [IO.File]::Move($start,"$guest\start.before.lnk")
    $business=($profiles | Where-Object Name -eq 'Business').Id
    [IO.File]::Move("$base\Profiles\$business\ChatDual.exe","$guest\business.before.exe")
    Invoke-Action Setup repair
    Confirm-Installation
    Confirm-Launchers
    Confirm-Retained
    Write-Check 'PASS repair restored the missing Start shortcut and Business launcher with all three profile choices retained.'
    $temp=Join-Path $env:LOCALAPPDATA 'Temp'
    $old=@(Get-ChildItem -LiteralPath $temp -Filter 'ProfileManager-*.tmp' -File -Name)
    $result=@(& "$guest\GuestSettings.exe")
    $code=$LASTEXITCODE
    foreach($line in $result){Write-Check $line}
    if($code -eq 10 -and $result -ccontains 'SKIP Windows Settings Installed apps page unavailable.'){
        Write-Check 'Testing the registered uninstall command separately. Settings remains unverified.'
        Invoke-Action Setup uninstall
    }elseif($code -ne 0 -or $result -cnotcontains 'PASS removal through Windows Settings.'){
        throw 'Windows Settings removal failed.'
    }
    Confirm-GuestStore
    foreach($file in $start,"$desktop\Chat Account Switcher.lnk",$app,$installed,"$shared\setup-state.json","$shared\ChatDual.exe","$shared\ProfileManager.exe","$shared\ThreadGuard.exe","$shared\Recovery.exe"){
        if(Test-Path -LiteralPath $file){throw 'Managed setup file, shortcut or registration survived removal.'}
    }
    if($null -ne [Microsoft.Win32.Registry]::GetValue($progId,'',$null) -or
       $null -ne [Microsoft.Win32.Registry]::GetValue($regApps,'Chat Account Switcher Thread Guard',$null) -or
       $null -ne [Microsoft.Win32.Registry]::GetValue("HKEY_CURRENT_USER\$capabilities\URLAssociations",'codex',$null)){
        throw 'Managed protocol advertisement survived removal.'
    }
    foreach($profile in $profiles){
        if((Test-Path -LiteralPath "$base\Profiles\$($profile.Id)\ChatDual.exe") -or
           (Test-Path -LiteralPath "$desktop\ChatGPT $($profile.Name).lnk") -or
           (Test-Path -LiteralPath "$programs\ChatGPT $($profile.Name).lnk")){throw 'An owned profile launcher was left behind.'}
    }
    Confirm-Retained
    $limit=[DateTime]::UtcNow.AddSeconds(8)
    do{
        $new=@(Get-ChildItem -LiteralPath $temp -Filter 'ProfileManager-*.tmp' -File -Name | Where-Object {$_ -notin $old})
        if(!$new.Count){break}
        Start-Sleep -Milliseconds 150
    }while([DateTime]::UtcNow -lt $limit)
    if($new.Count){throw 'Temporary maintenance executable remained.'}
    Write-Check 'PASS removal cleared owned links, programs, registrations and temporary image. Profile catalog, three markers and six sample files matched.'
    Invoke-Action Setup reinstall
    Confirm-Installation
    Confirm-Launchers
    Confirm-Retained
    Invoke-Action Profiles reopen
    Write-Check 'PASS launch through Start after reinstall with original profile IDs, files and shortcuts.'
    Confirm-GuestStore
    [IO.File]::WriteAllText("$guest\fresh.ok",'verified')
    & "$PSScriptRoot\GuestCallbacks.ps1" -Mode Closed
    if($LASTEXITCODE){
        if(!(Test-Path -LiteralPath "$PSScriptRoot\GuestUpdate.ps1")){throw 'Closed-profile callback checks failed.'}
        [IO.File]::WriteAllText("$guest\callbacks-failed.txt",'Closed')
        Write-Check 'FAIL closed-profile callback checks. Continuing independent update checks.'
    }
    Confirm-GuestStore
}catch{
    Write-Check ("Stopped at line "+$_.InvocationInfo.ScriptLineNumber+" "+$_.Exception.Message)
    exit 1
}
