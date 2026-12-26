# Loaded only in a disposable guest. The Windows package manager performs
# the installation. Do not register loose files or change certificate trust.
function Install-GuestStore {
    if($PSScriptRoot -ine 'C:\PmInput' -or $env:USERNAME -ine 'WDAGUtilityAccount' -or
       ![Security.Principal.WindowsIdentity]::GetCurrent().Name.EndsWith('\WDAGUtilityAccount',[StringComparison]::OrdinalIgnoreCase) -or
       [Environment]::GetFolderPath('LocalApplicationData') -ine 'C:\Users\WDAGUtilityAccount\AppData\Local' -or
       !(Test-Path -LiteralPath C:\PmGuest\guest.ok) -or !(Test-Path -LiteralPath C:\PmGuest\GuestWizard.exe)){
        throw 'Windows Sandbox required.'
    }
    $expected=[IO.File]::ReadAllText('C:\PmInput\store.sha256').Trim()
    $file='C:\PmGuest\ChatGPT.msix'
    [IO.File]::Copy('C:\PmInput\ChatGPT.msix',$file)
    if($expected -cnotmatch '^[0-9A-F]{64}$' -or (Get-FileHash -LiteralPath $file).Hash -cne $expected){
        throw 'MSIX changed while staging.'
    }
    Write-GuestEvidence ("Installing the verified MSIX in the guest. SHA-256 "+$expected)
    Add-AppxPackage -Path $file -ErrorAction Stop
}

function Get-GuestStoreIdentity {
    $apps=@(Get-AppxPackage -Name OpenAI.Codex -ErrorAction Stop)
    if($apps.Count -ne 1 -or $apps[0].PackageFamilyName -cne 'OpenAI.Codex_2p2nqsd0c76g0' -or
       $apps[0].SignatureKind -ne 'Store' -or $apps[0].Status -ne 'Ok' -or $apps[0].Architecture -ne 'X64'){
        throw 'Expected a single healthy Store-signed x64 installation of OpenAI.Codex.'
    }
    foreach($part in 'app\ChatGPT.exe','app\resources\codex.exe','app\resources\app.asar'){
        if(!(Test-Path -LiteralPath (Join-Path $apps[0].InstallLocation $part) -PathType Leaf)){
            throw "Store package is missing $part."
        }
    }
    $apps[0].PackageFullName
}

function Get-GuestAssociation {
    $key='HKEY_CURRENT_USER\Software\'
    $choice='Microsoft\Windows\Shell\Associations\UrlAssociations\codex\UserChoice'
    [ordered]@{
        Command=[Microsoft.Win32.Registry]::GetValue($key+'Classes\codex\shell\open\command','',$null)
        Default=[Microsoft.Win32.Registry]::GetValue($key+$choice,'ProgId',$null)
    } | ConvertTo-Json -Compress
}

function Confirm-GuestStore {
    if((Get-GuestStoreIdentity) -cne [IO.File]::ReadAllText('C:\PmGuest\store-id.txt') -or
       (Get-GuestAssociation) -cne [IO.File]::ReadAllText('C:\PmGuest\association.txt')){
        throw 'The guest Store registration or protocol choice changed.'
    }
    if(Get-Process -Name ChatGPT,Codex -ErrorAction SilentlyContinue){throw 'Unexpected ChatGPT process in the guest.'}
}
