# This file is for a disposable Windows Sandbox session only.
$ErrorActionPreference='Stop'
if($env:USERNAME -ine 'WDAGUtilityAccount' -or
   ![Security.Principal.WindowsIdentity]::GetCurrent().Name.EndsWith('\WDAGUtilityAccount',[StringComparison]::OrdinalIgnoreCase) -or
   [Environment]::GetFolderPath('LocalApplicationData') -ine 'C:\Users\WDAGUtilityAccount\AppData\Local' -or
   $PSScriptRoot -ine 'C:\PmInput' -or !(Test-Path -LiteralPath C:\PmReports) -or (Test-Path -LiteralPath C:\PmGuest)){exit 32}
function Write-GuestEvidence([string]$line){
    [IO.File]::AppendAllText('C:\PmReports\summary.txt',$line+[Environment]::NewLine)
}
$status='FAIL'
try{
    Write-GuestEvidence ("Sandbox desktop initialized. Windows "+[Environment]::OSVersion.Version.ToString())
    $guest='C:\PmGuest'
    [void][IO.Directory]::CreateDirectory($guest)
    [IO.File]::WriteAllText("$guest\guest.ok","Synthetic profile migration tests")
    $installer=Join-Path $guest 'ProfileSetup.exe'
    Copy-Item -LiteralPath "$PSScriptRoot\ProfileSetup.exe","$PSScriptRoot\GuestWizard.exe" -Destination $guest
    $digest=[IO.File]::ReadAllText("$PSScriptRoot\installer.sha256")
    if($digest -cnotmatch '\A[0-9A-F]{64}\z' -or (Get-FileHash -LiteralPath $installer).Hash -cne $digest){
        throw 'Installer changed between guest staging and deployment.'
    }
    Write-GuestEvidence "Verified guest installer SHA-256 $digest"
    . "$PSScriptRoot\GuestStore.ps1"
    $store=@(Get-AppxPackage -Name OpenAI.Codex)
    Write-GuestEvidence ("ChatGPT packages initially registered in Sandbox: "+$store.Count)
    if(Test-Path -LiteralPath "$PSScriptRoot\store.sha256"){
        if($store.Count){throw 'Store test requires a clean Sandbox.'}
        Install-GuestStore
        $store=@(Get-AppxPackage -Name OpenAI.Codex)
        if(!$store.Count){throw 'Guest installation did not register the app.'}
    }
    if($store.Count){
        $id=Get-GuestStoreIdentity
        Write-GuestEvidence ("Verified "+$id+" with Store signature, status Ok and all three required files.")
        [IO.File]::WriteAllText("$guest\store-id.txt",$id)
        [IO.File]::WriteAllText("$guest\association.txt",(Get-GuestAssociation))
    }
    $base=Join-Path $env:LOCALAPPDATA 'Envesko'
    if((Test-Path -LiteralPath $base) -or (Test-Path -LiteralPath 'HKCU:\Software\Classes\Envesko.ChatGPT.ThreadGuard')){throw 'Guest not clean.'}
    if(Test-Path -LiteralPath "$PSScriptRoot\GuestFresh.ps1"){
        if(!$store.Count -or !(Test-Path -LiteralPath "$PSScriptRoot\store.sha256")){throw 'Expected a verified clean Store deployment.'}
        Copy-Item -LiteralPath "$PSScriptRoot\GuestFreshSetup.exe","$PSScriptRoot\GuestFreshProfiles.exe","$PSScriptRoot\GuestSettings.exe" -Destination $guest
        $principal=[Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
        Write-GuestEvidence ("Clean Windows Sandbox account. Administrator token active: "+$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator))
        $status='STORE_READY'
        return
    }
    $shared=Join-Path $base 'ChatGPT Launchers'
    $old=Join-Path $PSScriptRoot 'legacy'
    [void][IO.Directory]::CreateDirectory($shared)
    foreach($file in 'ProfileManager.exe','ThreadGuard.exe','ChatDual.exe','Recovery.exe','profiles.json'){
        Copy-Item -LiteralPath "$old\$file" -Destination $shared
    }
    $shell=New-Object -ComObject WScript.Shell
    function New-GuestLink([string]$path,[string]$target,[string]$arguments){
        $shortcut=$shell.CreateShortcut($path)
        $shortcut.TargetPath=$target
        $shortcut.WorkingDirectory=Split-Path -Parent $target
        $shortcut.Arguments=$arguments
        $shortcut.Description='Original sample shortcut'
        $shortcut.Save()
    }
    $links=@()
    foreach($id in 'Personal','Business'){
        $folder=if($id -eq 'Personal'){'Codex Desktop'}else{'ChatGPT Second'}
        $location=Join-Path $base $folder
        foreach($name in 'Home','DesktopData'){
            [void][IO.Directory]::CreateDirectory("$location\$name")
            [IO.File]::WriteAllText("$location\$name\test.txt","synthetic $id $name")
        }
        foreach($file in 'Profile.ico','profile.id','ChatDual.before-manager.bak'){Copy-Item -LiteralPath "$old\$folder\$file" -Destination $location}
        Copy-Item -LiteralPath "$old\ChatDual.exe" -Destination $location
        $record=@($id,(Get-FileHash -LiteralPath "$location\Profile.ico").Hash,(Get-FileHash -LiteralPath "$location\ChatDual.exe").Hash)
        [IO.File]::WriteAllText("$location\profile.integration",($record -join [char]10)+[char]10)
        $link=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) "ChatGPT $id.lnk"
        New-GuestLink $link "$location\ChatDual.exe" ''
        $links+=$link
    }
    $programs=[Environment]::GetFolderPath('Programs')
    $chooser=Join-Path $programs 'ChatGPT - Choose Profile.lnk'
    New-GuestLink $chooser "$shared\ThreadGuard.exe" 'codex://launch'
    $links+=$chooser
    $handler='Software\Classes\Envesko.ChatGPT.ThreadGuard'
    $key=[Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($handler)
    $key.SetValue('','URL:Thread Guard')
    $key.SetValue('URL Protocol','')
    $command='"'+$shared+'\ThreadGuard.exe" "%1"'
    $sub=$key.CreateSubKey('shell\open\command')
    $sub.SetValue('',$command)
    $sub.Dispose()
    $key.Dispose()
    $app='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Envesko.ProfileManager'
    $start=Join-Path $programs 'Chat Account Switcher.lnk'
    $installed=Join-Path $shared 'ProfileSetup.exe'
    function Get-GuestSnapshot {
        $files=@(Get-ChildItem -LiteralPath $base -File -Recurse | Where-Object {$_.Name -notlike '*.lock' -and $_.Name -ne 'handoff-status.txt'} | ForEach-Object {$_.FullName})+$links
        foreach($file in ($files | Sort-Object)){$file+' '+(Get-FileHash -LiteralPath $file).Hash}
    }
    $baseline=@(Get-GuestSnapshot)
    function Confirm-GuestOriginal {
        if((Compare-Object $baseline @(Get-GuestSnapshot)) -or (Test-Path -LiteralPath $app) -or (Test-Path -LiteralPath $start)){throw 'Earlier installation changed.'}
    }
    function Confirm-GuestGuard {
        if([Microsoft.Win32.Registry]::GetValue('HKEY_CURRENT_USER\'+$handler+'\shell\open\command','',$null) -cne $command){throw 'Thread Guard registration changed.'}
    }
    function Invoke-GuestWizard([string]$mode,[string]$path=$installer){
        $lines=@(& "$guest\GuestWizard.exe" $path $mode)
        foreach($line in $lines){Write-GuestEvidence $line}
        if($LASTEXITCODE -ne 0){throw "Wizard test failed in $mode."}
        Confirm-GuestGuard
        if($store.Count){Confirm-GuestStore}
        Write-GuestEvidence ("Passed "+$mode)
    }
    Invoke-GuestWizard 'cancel'
    Confirm-GuestOriginal
    $watch=[Threading.Mutex]::new($true,'Local\Envesko.ChatGPT.Recovery.1')
    try{Invoke-GuestWizard 'busy'}finally{$watch.ReleaseMutex();$watch.Dispose()}
    Confirm-GuestOriginal
    if(!$store.Count){
        Invoke-GuestWizard 'blocked'
        Confirm-GuestOriginal
        Write-GuestEvidence 'No compatible Store app. Original files, shortcuts and registration preserved.'
        $status='PREREQUISITE'
    }else{
        if($baseline.Count -ne 22){throw 'Unexpected original guest file count.'}
        [IO.File]::WriteAllLines("$guest\before.txt",[string[]]$baseline)
        Write-GuestEvidence 'Store prerequisite verified. Native migration, repair and removal must still pass.'
        $status='STORE_READY'
    }
}catch{
    Write-GuestEvidence ("Guest test stopped at line "+$_.InvocationInfo.ScriptLineNumber+" ("+$_.Exception.Message+")")
}finally{
    [IO.File]::WriteAllText('C:\PmReports\finished.txt',$status)
}
