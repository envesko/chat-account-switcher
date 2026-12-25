# Called only after all requested guest phases exit successfully. Direct removal
# exercises the installed command but cannot verify the Installed apps entry.
function Complete-FreshRun([string]$Results){
    $log=Get-Content -LiteralPath (Join-Path $Results 'GuestFresh.txt') -ErrorAction Stop
    $finished=Join-Path $Results 'finished.txt'
    if($log -ccontains 'SKIP Windows Settings Installed apps page unavailable.'){
        [IO.File]::WriteAllText($finished,'PARTIAL_SETTINGS_UNAVAILABLE')
        throw 'The separate uninstall command succeeded. Removal from Windows Settings still needs verification.'
    }
    if($log -cnotcontains 'PASS removal through Windows Settings.'){
        [IO.File]::WriteAllText($finished,'INCOMPLETE_SETTINGS')
        throw 'The guest did not confirm Windows Settings removal.'
    }
    [IO.File]::WriteAllText($finished,'PASS')
}
