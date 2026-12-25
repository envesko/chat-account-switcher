$ErrorActionPreference='Stop'
if($env:USERNAME -ine 'WDAGUtilityAccount' -or
   ![Security.Principal.WindowsIdentity]::GetCurrent().Name.EndsWith('\WDAGUtilityAccount',[StringComparison]::OrdinalIgnoreCase) -or
   [Environment]::GetFolderPath('LocalApplicationData') -ine 'C:\Users\WDAGUtilityAccount\AppData\Local' -or
   $PSScriptRoot -ine 'C:\PmInput' -or !(Test-Path -LiteralPath C:\PmReports) -or
   !(Test-Path -LiteralPath C:\PmGuest\guest.ok) -or !(Test-Path -LiteralPath C:\PmGuest\GuestWizard.exe)){exit 32}

function Write-ShellResult([string]$line){[IO.File]::AppendAllText('C:\PmReports\GuestShell.txt',$line+[Environment]::NewLine)}
try{
    $dir=Join-Path $env:LOCALAPPDATA 'Envesko\ChatGPT Launchers'
    $prog=[Environment]::GetFolderPath('Programs')
    $start=Join-Path $prog 'Chat Account Switcher.lnk'
    $legacy=Join-Path $prog 'ChatGPT - Choose Profile.lnk'
    $handler=Join-Path $dir 'ThreadGuard.exe'
    $status=Join-Path $dir 'handoff-status.txt'
    $command='"'+$handler+'" "%1"'
    $receipt=Get-Content -LiteralPath "$dir\setup-state.json" -Raw | ConvertFrom-Json
    if($receipt.MigratedFrom -cne 'patch' -or $receipt.Files.'ThreadGuard.exe' -cne (Get-FileHash -LiteralPath $handler).Hash){throw 'Wrong test handler.'}
    foreach($key in 'codex','Envesko.ChatGPT.ThreadGuard'){
        if([Microsoft.Win32.Registry]::GetValue("HKEY_CURRENT_USER\Software\Classes\$key\shell\open\command",'',$null) -cne $command){throw 'Unexpected test handler.'}
    }
    if(Test-Path -LiteralPath 'HKCU:\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\codex\UserChoice'){throw 'Unexpected guest protocol default.'}
    $shell=New-Object -ComObject WScript.Shell
    if($shell.CreateShortcut($legacy).TargetPath -ine $handler -or $shell.CreateShortcut($legacy).Arguments -cne 'codex://launch' -or
       $shell.CreateShortcut($start).TargetPath -ine "$dir\ProfileManager.exe" -or $shell.CreateShortcut($start).Arguments){throw 'Unexpected shortcuts.'}
    function Test-NoGuestChat{
        if(Get-Process -Name ChatGPT,Codex -ErrorAction SilentlyContinue){throw 'Unexpected ChatGPT process in guest.'}
    }
    function Test-GuestActivation([string]$file,[string]$name,[string]$event,[string]$caption){
        Test-NoGuestChat
        if(Get-Process -Name $name -ErrorAction SilentlyContinue){throw "Guest $name already running."}
        $previous=if(Test-Path -LiteralPath $status){[IO.File]::ReadAllText($status)}else{''}
        # Exercise real ShellExecute inside the disconnected Sandbox session.
        $startInfo=New-Object System.Diagnostics.ProcessStartInfo
        $startInfo.UseShellExecute=$true
        $startInfo.FileName=$file
        $proc=[Diagnostics.Process]::Start($startInfo)
        $until=[DateTime]::UtcNow.AddSeconds(16)
        $eventOK=!$event
        $windowOK=!$caption
        do{
            Start-Sleep -Milliseconds 160
            if($event -and (Test-Path -LiteralPath $status)){
                $value=[IO.File]::ReadAllText($status)
                if($value -ne $previous -and $value.EndsWith(' '+$event)){$eventOK=$true}
            }
            if($caption){
                $windows=@(Get-Process -Name $name -ErrorAction SilentlyContinue | Where-Object {$_.Path -ieq "$dir\$name.exe" -and $_.MainWindowHandle -ne [IntPtr]::Zero})
                if($windows.Count -eq 1 -and $windows[0].MainWindowTitle -eq $caption){$windowOK=$true}
            }
            if($eventOK -and $windowOK){break}
        }while([DateTime]::UtcNow -lt $until)
        if(!$windowOK -or !$eventOK){throw "Guest activation did not match $name. Window matched $windowOK. Diagnostic matched $eventOK."}
        if($caption){
            $owned=$windows[0]
            if(!$owned.CloseMainWindow()){throw "Guest window could not close for $name."}
            if(!$owned.WaitForExit(3500)){
                $owned.Refresh()
                if($owned.Path -ine "$dir\$name.exe" -or !$owned.CloseMainWindow() -or !$owned.WaitForExit(3000)){throw "Guest window still open for $name."}
            }
        }elseif($proc -and !$proc.WaitForExit(5000)){throw 'Blocked thread launch remained running.'}
        if($proc){$proc.Dispose()}
        Test-NoGuestChat
        Write-ShellResult ("PASS "+$name+" "+$caption+" "+$event)
    }
    Test-GuestActivation $start 'ProfileManager' '' 'Chat Account Switcher'
    Test-GuestActivation $legacy 'ThreadGuard' 'Launch LaunchRequested' 'Chat Account Switcher'
    Test-GuestActivation 'codex://threads/synthetic-fixture' 'ThreadGuard' 'Thread Blocked' ''
    Test-GuestActivation 'codex://connector/oauth_callback/example?state=sample' 'ThreadGuard' 'Connector NoProfile' 'Chat Account Switcher'
    if([IO.File]::ReadAllText($status) -match 'sample|oauth|://|example'){throw 'Unexpected callback details in diagnostic.'}
    Write-ShellResult 'PASS no ChatGPT instance started and no callback contents retained in diagnostic.'
}catch{
    Write-ShellResult ("Stopped at guest shell line "+$_.InvocationInfo.ScriptLineNumber+" "+$_.Exception.Message)
    exit 1
}
