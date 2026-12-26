$ErrorActionPreference='Stop'
if($env:USERNAME -ine 'WDAGUtilityAccount' -or
   ![Security.Principal.WindowsIdentity]::GetCurrent().Name.EndsWith('\WDAGUtilityAccount',[StringComparison]::OrdinalIgnoreCase) -or
   [Environment]::GetFolderPath('LocalApplicationData') -ine 'C:\Users\WDAGUtilityAccount\AppData\Local' -or
   $PSScriptRoot -ine 'C:\PmInput' -or !(Test-Path -LiteralPath C:\PmReports) -or
   !(Test-Path -LiteralPath C:\PmGuest\guest.ok) -or !(Test-Path -LiteralPath C:\PmGuest\GuestWizard.exe)){exit 32}

. "$PSScriptRoot\GuestStore.ps1"
$guest='C:\PmGuest'
$base=Join-Path $env:LOCALAPPDATA 'Envesko'
$shared=Join-Path $base 'ChatGPT Launchers'
$installed=Join-Path $shared 'ProfileSetup.exe'
$start=Join-Path ([Environment]::GetFolderPath('Programs')) 'Chat Account Switcher.lnk'
$chooser=Join-Path ([Environment]::GetFolderPath('Programs')) 'ChatGPT - Choose Profile.lnk'
$links=@($chooser)
foreach($name in 'Personal','Business'){$links+=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) "ChatGPT $name.lnk"}
$guard="$shared\ThreadGuard.exe"
$command='"'+$guard+'" "%1"'
$uninstall='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Envesko.ProfileManager'
$hive=[Microsoft.Win32.Registry]::CurrentUser
$progId='Software\Classes\Envesko.ChatGPT.ThreadGuard'
$scheme='Software\Classes\codex'
$menu=New-Object -ComObject WScript.Shell
function Write-GuestResult([string]$text){
    [IO.File]::AppendAllText('C:\PmReports\GuestLifecycle.txt',$text+[Environment]::NewLine)
}
function Get-FixtureSnapshot {
    $paths=@(Get-ChildItem -LiteralPath $base -File -Recurse | Where-Object {$_.Name -notlike '*.lock' -and $_.Name -ne 'handoff-status.txt'} | ForEach-Object {$_.FullName})+$links
    foreach($file in ($paths | Sort-Object)){$file+' '+(Get-FileHash -LiteralPath $file).Hash}
}
function Confirm-Handler([string]$key){
    $path="HKEY_CURRENT_USER\$key\shell\open\command"
    if([Microsoft.Win32.Registry]::GetValue($path,'',$null) -cne $command){throw 'Unexpected browser handler.'}
}
function Invoke-GuestTest([string]$phase){
    if($storeBacked){
        Confirm-GuestStore
        $path=if($phase -eq 'migrate'){"$guest\ProfileSetup.exe"}else{$installed}
        $lines=@(& "$guest\GuestWizard.exe" $path $phase 2>&1)
    }elseif($phase -in 'prepare','repair'){
        $lines=@(& "$guest\GuestFixture.exe" $phase 2>&1)
    }else{
        $lines=@(& "$guest\GuestWizard.exe" $installed $phase 2>&1)
    }
    $exitCode=$LASTEXITCODE
    foreach($line in $lines){Write-GuestResult $line}
    if($exitCode -ne 0){throw "Failed test $phase."}
    Confirm-Handler $progId
    if($storeBacked){Confirm-GuestStore}else{Confirm-Handler $scheme}
}
function Confirm-Installation {
    $entry=Get-ItemProperty -LiteralPath $uninstall
    $receipt=Get-Content -LiteralPath "$shared\setup-state.json" -Raw | ConvertFrom-Json
    if($entry.UninstallString -cne ('"'+$installed+'" --uninstall') -or $entry.ModifyPath -cne ('"'+$installed+'"') -or
        $entry.DisplayName -cne 'Chat Account Switcher' -or $entry.DisplayVersion -cne $receipt.Version -or $entry.InstallLocation -ine $shared -or $receipt.MigratedFrom -ne 'patch' -or
        (Get-FileHash -LiteralPath $installed).Hash -ne (Get-FileHash -LiteralPath "$guest\ProfileSetup.exe").Hash -or
        !(Test-Path -LiteralPath $start) -or $menu.CreateShortcut($start).TargetPath -ine "$shared\ProfileManager.exe"){throw 'Windows app registration or shortcut mismatch.'}
    foreach($name in 'ChatDual.exe','ProfileManager.exe','Recovery.exe','ThreadGuard.exe'){
        if((Get-FileHash -LiteralPath "$shared\Migration backup\$name.original").Hash -ne (Get-FileHash -LiteralPath "$PSScriptRoot\legacy\$name").Hash){throw 'Backup content mismatch.'}
    }
    foreach($id in 'Personal','Business'){
        $folder=if($id -eq 'Personal'){'Codex Desktop'}else{'ChatGPT Second'}
        $shortcut=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) "ChatGPT $id.lnk"
        $file=$menu.CreateShortcut($shortcut)
        if($file.TargetPath -ine "$base\$folder\ChatDual.exe" -or $file.Arguments -or (Get-FileHash -LiteralPath $file.TargetPath).Hash -ne (Get-FileHash -LiteralPath "$shared\ChatDual.exe").Hash){throw 'Profile shortcut target mismatch.'}
    }
}
try{
    $stage=[IO.File]::ReadAllText('C:\PmReports\finished.txt').Trim()
    if($stage -notin 'STORE_READY','PREREQUISITE'){throw 'Unexpected guest state.'}
    $storeBacked=$stage -eq 'STORE_READY'
    if($storeBacked){
        Confirm-GuestStore
        if((Test-Path -LiteralPath "$PSScriptRoot\GuestFixture.exe") -or (Test-Path -LiteralPath $installed) -or
           (Test-Path -LiteralPath $uninstall) -or (Test-Path -LiteralPath $start)){throw 'Expected a clean native migration test.'}
    }
    Confirm-Handler $progId
    if(!(Test-Path -LiteralPath "$guest\before.txt")){
        if((Test-Path -LiteralPath $start) -or (Test-Path -LiteralPath $uninstall) -or (Test-Path -LiteralPath $installed)){throw 'Expected an unmanaged installation.'}
        $original=@(Get-FixtureSnapshot)
        if($original.Count -ne 22){throw "Earlier fixture contained $($original.Count) files."}
        [IO.File]::WriteAllLines("$guest\before.txt",[string[]]$original)
    }
    $before=[IO.File]::ReadAllLines("$guest\before.txt")
    # Only provision an unclaimed protocol in the fresh guest. No UserChoice edits.
    if(!$storeBacked -and !(Test-Path -LiteralPath "HKCU:\$scheme")){
        if(Test-Path -LiteralPath 'HKCU:\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\codex\UserChoice'){throw 'A protocol default exists.'}
        $key=$hive.CreateSubKey($scheme)
        $key.SetValue('','URL:Guest Codex')
        $key.SetValue('URL Protocol','')
        $open=$key.CreateSubKey('shell\open\command')
        $open.SetValue('',$command)
        $open.Dispose()
        $key.Dispose()
    }
    if(!$storeBacked){
        Confirm-Handler $scheme
        Copy-Item -LiteralPath "$PSScriptRoot\GuestFixture.exe" -Destination $guest -Force
    }
    if(!(Test-Path -LiteralPath $installed)){
        if(Compare-Object $before @(Get-FixtureSnapshot)){throw 'Fixture changed before migration.'}
        if($storeBacked){Invoke-GuestTest 'migrate'}else{Invoke-GuestTest 'prepare'}
    }
    Confirm-Installation
    Write-GuestResult 'PASS Installed apps entry, new Start shortcut, both profile shortcut targets, original handler and four backups.'
    if($storeBacked){
        # Invoke only the test handler, never the system URI resolver with a real Store app present.
        $guard=Start-Process -FilePath "$shared\ThreadGuard.exe" -ArgumentList 'codex://threads/synthetic' -WindowStyle Hidden -PassThru
        if(!$guard.WaitForExit(8000) -or $guard.ExitCode -ne 0 -or !(Get-Content -LiteralPath "$shared\handoff-status.txt" -Raw).EndsWith(' Thread Blocked')){throw 'Synthetic browser thread link was not blocked.'}
        Confirm-GuestStore
        Write-GuestResult 'PASS Thread Guard blocked the synthetic thread. Store registration and browser choice preserved.'
    }
    if(!(Test-Path -LiteralPath "$guest\before-repair.lnk")){
        [IO.File]::Move($start,"$guest\before-repair.lnk")
        [IO.File]::Move("$base\ChatGPT Second\ChatDual.exe","$guest\before-repair.launcher")
        Invoke-GuestTest 'repair'
        Confirm-Installation
        Write-GuestResult 'PASS repaired Start shortcut and Business launcher.'
    }
    Invoke-GuestTest 'uninstall-cancel'
    Confirm-Installation
    Write-GuestResult 'PASS original installer left the migrated installation intact after Cancel.'
    Write-GuestResult 'READY for removal.'
}catch{
    Write-GuestResult ("Stopped at line "+$_.InvocationInfo.ScriptLineNumber+" "+$_.Exception.Message)
    exit 1
}
