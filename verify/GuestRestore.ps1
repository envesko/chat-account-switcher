$ErrorActionPreference='Stop'
if($env:USERNAME -ine 'WDAGUtilityAccount' -or
   ![Security.Principal.WindowsIdentity]::GetCurrent().Name.EndsWith('\WDAGUtilityAccount',[StringComparison]::OrdinalIgnoreCase) -or
   [Environment]::GetFolderPath('LocalApplicationData') -ine 'C:\Users\WDAGUtilityAccount\AppData\Local' -or
   $PSScriptRoot -ine 'C:\PmInput' -or !(Test-Path -LiteralPath C:\PmReports) -or
   !(Test-Path -LiteralPath C:\PmGuest\guest.ok) -or !(Test-Path -LiteralPath C:\PmGuest\GuestWizard.exe)){exit 32}

. "$PSScriptRoot\GuestStore.ps1"
$storeBacked=[IO.File]::ReadAllText('C:\PmReports\finished.txt').Trim() -eq 'STORE_READY'
$dir=Join-Path $env:LOCALAPPDATA 'Envesko'
$shared=Join-Path $dir 'ChatGPT Launchers'
$installed=Join-Path $shared 'ProfileSetup.exe'
$start=Join-Path ([Environment]::GetFolderPath('Programs')) 'Chat Account Switcher.lnk'
$chooser=Join-Path ([Environment]::GetFolderPath('Programs')) 'ChatGPT - Choose Profile.lnk'
$links=@($chooser)
foreach($name in 'Personal','Business'){$links+=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) "ChatGPT $name.lnk"}
$app='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Envesko.ProfileManager'
$command='"'+$shared+'\ThreadGuard.exe" "%1"'
function Write-Restore([string]$line){[IO.File]::AppendAllText('C:\PmReports\GuestRestore.txt',$line+[Environment]::NewLine)}
function Test-GuestHandler {
    $keys=@('Envesko.ChatGPT.ThreadGuard')
    if($storeBacked){Confirm-GuestStore}else{$keys+='codex'}
    foreach($key in $keys){
        if([Microsoft.Win32.Registry]::GetValue("HKEY_CURRENT_USER\Software\Classes\$key\shell\open\command",'',$null) -cne $command){throw 'Guest protocol command changed.'}
    }
}
function Get-GuestTempFiles {
    Get-ChildItem -LiteralPath $temp -Force -File | Where-Object {
        $_.Name -like 'ProfileManager-*.tmp' -or $_.Extension -eq '.exe' -or $_.Length -eq $imageLength
    } | ForEach-Object { $_.Name }
}
try{
    if((Get-FileHash -LiteralPath $installed).Hash -cne (Get-FileHash -LiteralPath 'C:\PmGuest\ProfileSetup.exe').Hash -or
        (Get-ItemProperty -LiteralPath $app).UninstallString -cne ('"'+$installed+'" --uninstall')){throw 'The registered maintenance program is not the original installer.'}
    if(Get-Process -Name ProfileManager,ThreadGuard,ChatDual,Recovery,ChatGPT,Codex -ErrorAction SilentlyContinue){throw 'Test windows must be closed before restoring the previous version.'}
    Test-GuestHandler
    $before=[IO.File]::ReadAllLines('C:\PmGuest\before.txt')
    if($before.Count -ne 22){throw 'Unexpected original file list.'}
    $linksBefore=@($links | ForEach-Object {$_+' '+(Get-FileHash -LiteralPath $_).Hash})
    if(@($linksBefore | Where-Object {$_ -notin $before}).Count){Write-Restore 'Link bytes changed before uninstall following shell activation.'}
    $temp=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Temp'
    [void][IO.Directory]::CreateDirectory($temp)
    if((Get-Item -LiteralPath $temp -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected guest Temp.'}
    $imageLength=(Get-Item -LiteralPath $installed).Length
    # Two matching names. One even contains the exact same installer bytes.
    # Neither belongs to the uninstaller. The disposable guest owns both.
    $text=Join-Path $temp ("ProfileManager-"+[guid]::NewGuid().ToString('N')+".tmp")
    $copy=Join-Path $temp ("ProfileManager-"+[guid]::NewGuid().ToString('N')+".tmp")
    [IO.File]::Copy('C:\PmGuest\guest.ok',$text)
    [IO.File]::Copy($installed,$copy)
    $sentinels=@($text,$copy | ForEach-Object {(Get-FileHash -LiteralPath $_).Hash})
    $originalTemp=@(Get-GuestTempFiles)
    $lines=@(& 'C:\PmGuest\GuestWizard.exe' $installed uninstall)
    $code=$LASTEXITCODE
    foreach($line in $lines){Write-Restore $line}
    if($code){throw 'Original uninstaller did not complete.'}
    Test-GuestHandler
    if((Test-Path -LiteralPath $app) -or (Test-Path -LiteralPath $start) -or (Test-Path -LiteralPath $installed)){throw 'Uninstall left managed integration behind.'}
    $paths=@(Get-ChildItem -LiteralPath $dir -File -Recurse | Where-Object {$_.Name -notlike '*.lock' -and $_.Name -ne 'handoff-status.txt'} | ForEach-Object {$_.FullName})+$links
    $after=@(foreach($file in ($paths | Sort-Object)){$file+' '+(Get-FileHash -LiteralPath $file).Hash})
    $diff=@(Compare-Object $before $after)
    if($diff.Count){
        foreach($line in $diff){Write-Restore ($line.SideIndicator+' '+[IO.Path]::GetFileName($line.InputObject.Split(' ')[-2]))}
        throw 'Restored fixture differs from the original snapshot.'
    }
    Write-Restore 'PASS all 22 files matched. Original shared programs, two launchers, profile markers, records, icons, retained backups, data samples and three shortcuts restored byte for byte.'
    Write-Restore 'PASS Windows Installed apps registration, new manager shortcut and maintenance executable removed. Guest protocol commands preserved.'
    $limit=[DateTime]::UtcNow.AddSeconds(8)
    do{
        $leftovers=@(Get-GuestTempFiles | Where-Object {$_ -notin $originalTemp})
        if(!$leftovers.Count){break}
        Start-Sleep -Milliseconds 150
    }while([DateTime]::UtcNow -lt $limit)
    Write-Restore ("New temporary images after process exit: "+$leftovers.Count)
    if($leftovers.Count){throw 'Uninstall left temporary files behind.'}
    $current=@($text,$copy | ForEach-Object {(Get-FileHash -LiteralPath $_).Hash})
    if($sentinels.Count -ne 2 -or $current[0] -cne $sentinels[0] -or $current[1] -cne $sentinels[1]){throw 'Uninstall changed an unrelated matching Temp file.'}
    Write-Restore 'PASS zero new temporary executables. Both matching Temp files survived unchanged, including an identical installer copy.'
    if($storeBacked){
        Test-GuestHandler
        Write-Restore 'PASS Store package, browser choice and Thread Guard registration retained after uninstall.'
    }
}catch{
    Write-Restore ("Stopped at guest restore line "+$_.InvocationInfo.ScriptLineNumber+" "+$_.Exception.Message)
    exit 1
}
