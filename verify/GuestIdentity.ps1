$ErrorActionPreference='Stop'
if($env:USERNAME -ine 'WDAGUtilityAccount' -or
   ![Security.Principal.WindowsIdentity]::GetCurrent().Name.EndsWith('\WDAGUtilityAccount',[StringComparison]::OrdinalIgnoreCase) -or
   [Environment]::GetFolderPath('LocalApplicationData') -ine 'C:\Users\WDAGUtilityAccount\AppData\Local' -or
   $PSScriptRoot -ine 'C:\PmInput' -or !(Test-Path -LiteralPath C:\PmReports) -or
   !(Test-Path -LiteralPath C:\PmGuest\guest.ok) -or !(Test-Path -LiteralPath C:\PmGuest\GuestWizard.exe)){exit 32}

$token=Get-Content -LiteralPath 'C:\PmInput\run-id.txt' -Raw
if($token.Trim() -cnotmatch '^[a-f0-9]{32}$'){exit 33}
[IO.File]::WriteAllText('C:\PmReports\run-confirmation.txt',$token.Trim())
exit 0
