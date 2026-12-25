param([Parameter(Mandatory)][ValidateSet('Closed','Running')][string]$Mode)
$ErrorActionPreference='Stop'
if($env:USERNAME -ine 'WDAGUtilityAccount' -or
   ![Security.Principal.WindowsIdentity]::GetCurrent().Name.EndsWith('\WDAGUtilityAccount',[StringComparison]::OrdinalIgnoreCase) -or
   [Environment]::GetFolderPath('LocalApplicationData') -ine 'C:\Users\WDAGUtilityAccount\AppData\Local' -or
   $PSScriptRoot -ine 'C:\PmInput' -or !(Test-Path -LiteralPath C:\PmReports) -or
   !(Test-Path -LiteralPath C:\PmGuest\guest.ok) -or !(Test-Path -LiteralPath C:\PmGuest\GuestWizard.exe)){exit 1}

$shared='C:\Users\WDAGUtilityAccount\AppData\Local\Envesko\ChatGPT Launchers'
$guard=Join-Path $shared 'ThreadGuard.exe'
$status=Join-Path $shared 'handoff-status.txt'
$report='C:\PmReports\GuestCallbacks.txt'
$running=$Mode -eq 'Running'
$names='Personal','Business','Studio'
function Write-Result([string]$line){
    [IO.File]::AppendAllText($report,"$Mode $line"+[Environment]::NewLine)
}
function Confirm-Guard {
    for($item=$guard;$item;$item=[IO.Path]::GetDirectoryName($item)){
        if([IO.File]::GetAttributes($item) -band [IO.FileAttributes]::ReparsePoint){throw 'Redirected path.'}
    }
    $command=[Microsoft.Win32.Registry]::GetValue(
        'HKEY_CURRENT_USER\Software\Classes\Envesko.ChatGPT.ThreadGuard\shell\open\command','',$null)
    if($command -cne ('"'+$guard+'" "%1"')){throw 'Unexpected registration.'}
    $setup=[Reflection.Assembly]::ReflectionOnlyLoad([IO.File]::ReadAllBytes('C:\PmInput\ProfileSetup.exe'))
    $stream=$setup.GetManifestResourceStream('Payload.ThreadGuard.exe')
    try{$expected=(Get-FileHash -InputStream $stream).Hash}finally{$stream.Dispose()}
    if((Get-FileHash -LiteralPath $guard).Hash -cne $expected){throw 'Handler differs from the installer payload.'}
    $profiles=(Get-Content -LiteralPath "$shared\profiles.json" -Raw | ConvertFrom-Json).Profiles
    if($profiles.Count -ne 3 -or ($profiles.Name | Sort-Object) -join ',' -cne 'Business,Personal,Studio' -or
       @($profiles | Where-Object Archived).Count){throw 'Expected the three active synthetic profiles.'}
}
function Confirm-Diagnostic([string]$outcome,[string]$previous){
    $line=[IO.File]::ReadAllText($status)
    if($line -ceq $previous -or $line -cnotmatch ('\A\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{7}Z '+[regex]::Escape($outcome)+'\z')){
        throw 'Unexpected diagnostic format or result.'
    }
}
function Invoke-Dialog($child,[string]$heading,[string]$button,[string]$category){
    $owner=[System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty,[int]$child.Id)
    $direct=[System.Windows.Automation.TreeScope]::Children
    $buttonType=[System.Windows.Automation.ControlType]::Button
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while($clock.Elapsed.TotalSeconds -lt 25){
        if($child.WaitForExit(120)){throw 'Guard exited before its dialog.'}
        $windows=[System.Windows.Automation.AutomationElement]::RootElement.FindAll($direct,$owner)
        foreach($window in $windows){
            if($window.Current.Name -cne 'Chat Account Switcher' -or !$window.Current.IsEnabled){continue}
            $controls=$window.FindAll($direct,$owner)
            if(!($controls | Where-Object {$_.Current.Name -ceq $heading})){continue}
            $actions=$controls
            if($category){
                $buttons=@($window.FindAll([System.Windows.Automation.TreeScope]::Descendants,$owner) |
                    Where-Object {$_.Current.ControlType -eq $buttonType})
                foreach($name in $names){
                    $open=$running -and $name -ne 'Studio'
                    $label=if($open){"$name, Running"}else{"$name, Closed"}
                    $row=@($buttons | Where-Object {$_.Current.Name -ceq $label})
                    if($row.Count -ne 1 -or $row[0].Current.IsEnabled -ne ($open -or $category -eq 'Dot')){
                        throw 'Unexpected profile availability.'
                    }
                }
                if($button -in $names){$actions=$buttons}
            }
            $target=if($button -in $names){"$button, Running"}else{$button}
            $selected=@($actions | Where-Object {$_.Current.ControlType -eq $buttonType -and $_.Current.Name -ceq $target})
            if($selected.Count -ne 1 -or !$selected[0].Current.IsEnabled -or $child.HasExited){throw 'Missing action.'}
            $selected[0].GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
            return
        }
    }
    throw 'Dialog timeout.'
}
function Invoke-Case([string]$label,[string]$argument,[string]$outcome,[string]$heading='',[string]$button='Close',
                     [string]$category='',[int]$code=0){
    $script:phase=$label
    $prior=if([IO.File]::Exists($status)){[IO.File]::ReadAllText($status)}else{''}
    # Only the installed guard sees this synthetic argument. Never resolve a URI through the OS.
    $info=[Diagnostics.ProcessStartInfo]::new($guard,$argument)
    $info.UseShellExecute=$false
    $info.WorkingDirectory=$shared
    $child=[Diagnostics.Process]::Start($info)
    try{
        if($heading){Invoke-Dialog $child $heading $button $category}
        if(!$child.WaitForExit(18000) -or $child.ExitCode -ne $code){throw 'Unexpected guard exit.'}
        Confirm-Diagnostic $outcome $prior
        if(!$running -and (Get-Process -Name ChatGPT -ErrorAction SilentlyContinue)){throw 'Unexpected Desktop launch.'}
        Write-Result "PASS $label ($outcome)"
    }finally{
        if(!$child.HasExited){[void]$child.CloseMainWindow()}
        $child.Dispose()
    }
}

$phase='preflight'
try{
    Add-Type -AssemblyName WindowsBase,UIAutomationTypes,UIAutomationClient
    Confirm-Guard
    if(Get-Process -Name ThreadGuard -ErrorAction SilentlyContinue){throw 'Another guard is active.'}
    if($running -ne [bool](Get-Process -Name ChatGPT -ErrorAction SilentlyContinue)){throw 'Wrong Desktop state.'}
    $callback='codex://connector/oauth_callback/example'
    $sample=$callback+'?state=sample'
    Invoke-Case 'blocked thread' 'codex://threads/synthetic' 'Thread Blocked'
    Invoke-Case 'blocked nested thread' ($callback+'?thread_id=sample') 'Connector Blocked'
    if(!$running){
        Invoke-Case 'access denied' ($callback+'?error=access_denied') 'Connector Denied' ("Access wasn"+[char]0x2019+"t granted")
        Invoke-Case 'expired' ($callback+'?error=expired') 'Connector Expired' 'Connection request expired' -code 1
        Invoke-Case 'provider cancellation' ($callback+'?error=cancelled') 'Connector Cancelled' 'Connection canceled'
        Invoke-Case 'no running profiles' $sample 'Connector NoProfile' 'Finish connecting' 'Close' 'Connector'
        Invoke-Case 'cancel Dot' 'codex://dots' 'Dot Dismissed' 'Open Dot' 'Cancel' 'Dot'
    }else{
        Invoke-Case 'cancel chooser' $sample 'Connector Dismissed' 'Finish connecting' 'Cancel' 'Connector'
        foreach($name in 'Personal','Business'){
            Invoke-Case "transport only to $name" $sample 'Connector CallbackSent' 'Finish connecting' $name 'Connector'
        }
    }
    exit 0
}catch{
    # Never include a URL, command line, arbitrary exception detail or dialog text.
    Write-Result ("FAIL $phase at line "+$_.InvocationInfo.ScriptLineNumber+' '+$_.Exception.GetType().Name)
    exit 1
}
