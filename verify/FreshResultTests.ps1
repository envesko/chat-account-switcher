$ErrorActionPreference='Stop'
. "$PSScriptRoot\FreshResult.ps1"
$folder=Join-Path (Split-Path -Parent $PSScriptRoot) ('artifacts\settings-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($folder)
function Test-FreshResult([string[]]$Lines,[string]$Expected){
    [IO.File]::WriteAllLines("$folder\GuestFresh.txt",$Lines)
    [IO.File]::WriteAllText("$folder\finished.txt",'STORE_READY')
    $failed=$false
    try{Complete-FreshRun $folder}catch{$failed=$true}
    if([IO.File]::ReadAllText("$folder\finished.txt") -cne $Expected -or $failed -ne ($Expected -ne 'PASS')){
        throw "Wrong Settings result. Expected $Expected."
    }
}
$success='PASS removal through Windows Settings.'
$skip='SKIP Windows Settings Installed apps page unavailable.'
Test-FreshResult @($success,'PASS removal cleared owned links') 'PASS'
Test-FreshResult @($skip,'PASS uninstall ran in a separate process.') 'PARTIAL_SETTINGS_UNAVAILABLE'
Test-FreshResult @('FAIL | find the exact Chat Account Switcher list item') 'INCOMPLETE_SETTINGS'
Test-FreshResult @('PASS uninstall ran in a separate process.') 'INCOMPLETE_SETTINGS'
Test-FreshResult @($skip,$success) 'PARTIAL_SETTINGS_UNAVAILABLE'
'Windows Settings verdicts passed for UI confirmation, fallback, missing evidence and mixed results.'
