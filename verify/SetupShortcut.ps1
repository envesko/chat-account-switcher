# Exercise the exact native shortcut writer in an isolated folder, with no Desktop or Start menu targets.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$test=Join-Path $root ('artifacts\setup-shell-'+[Guid]::NewGuid().ToString('N').Substring(0,10))
New-Item -Path $test -ItemType Directory | Out-Null
$setup=[Reflection.Assembly]::LoadFile((Join-Path $root 'setup-bin\ProfileSetup.exe'))
$writer=$setup.GetType('Integration').GetMethod('NativeLink',[Reflection.BindingFlags]'NonPublic,Static')
$program=[IO.Path]::Combine($test,'ProfileManager.exe')
$other=[IO.Path]::Combine($test,'Other.exe')
$staged=[IO.Path]::Combine($test,'sample.lnk')
$installed=[IO.Path]::Combine($test,'Chat Account Switcher.lnk')
$id='ChatGPT Profiles / manager-start'
if(!$writer.Invoke($null,@($staged,$program,$program,$id,$true))){throw 'Shortcut creation failed.'}
# The program need not exist until commit. Copy the exact bytes as the installer does.
[IO.File]::WriteAllBytes($installed,[IO.File]::ReadAllBytes($staged))
if(!$writer.Invoke($null,@($installed,$program,$program,$id,$false))){throw 'Created shortcut did not match the expected identity.'}
if($writer.Invoke($null,@($installed,$other,$program,$id,$false))){throw 'Accepted a different target.'}
if($writer.Invoke($null,@($installed,$program,$program,'Other app',$false))){throw 'Accepted a different description.'}
$shell=New-Object -ComObject WScript.Shell
$link=$shell.CreateShortcut($installed)
try{
    $link.IconLocation=$program+',1'
    $link.Save()
    if($writer.Invoke($null,@($installed,$program,$program,$id,$false))){throw 'An edited icon index was eligible for removal.'}
    $link.IconLocation=$other+',0'
    $link.Save()
}finally{
    [void][Runtime.InteropServices.Marshal]::ReleaseComObject($link)
    [void][Runtime.InteropServices.Marshal]::ReleaseComObject($shell)
}
if($writer.Invoke($null,@($installed,$program,$program,$id,$false))){throw 'An edited shortcut icon was eligible for removal.'}
if(!$writer.Invoke($null,@($installed,$program,$null,$id,$false))){throw 'Repair rejected a shortcut with an edited icon.'}
'Native Windows shortcut created and verified under artifacts. No shortcut opened.'

# Exercise the native unlisting rule with a synthetic built-in folder. No
# shortcuts are enabled, so Sync does not resolve any Windows shell locations.
$flags=[Reflection.BindingFlags]'Instance,NonPublic,Public'
$profile=[Activator]::CreateInstance($setup.GetType('Profile'),$true)
$profile.Id='Personal'
$profile.Name='Personal'
if($profile.Startup -or $profile.Desktop -or $profile.StartMenu){throw 'Only a profile with no shell targets may be used.'}
$rootPath=[IO.Path]::GetFullPath($test)
$integration=$setup.GetType('Integration')
$native=$integration.GetConstructor($flags,$null,[type[]]@([string],[bool]),$null).Invoke(@([string]$rootPath,$false))
$sync=$integration.GetMethod('Sync',$flags)
$demo=[IO.Path]::Combine($rootPath,'Codex Desktop')
$backup=[IO.Path]::Combine($rootPath,'ChatGPT Launchers','Migration backup')
foreach($dir in 'Home','DesktopData'){[void][IO.Directory]::CreateDirectory([IO.Path]::Combine($demo,$dir))}
[void][IO.Directory]::CreateDirectory($backup)
[IO.File]::WriteAllText([IO.Path]::Combine($demo,'profile.id'),$profile.Marker)
[IO.File]::WriteAllText([IO.Path]::Combine($backup,'ChatDual.exe.original'),'original sample')
$icon=[IO.Path]::Combine($demo,'Profile.ico')
$app=[IO.Path]::Combine($demo,'ChatDual.exe')
$record=[IO.Path]::Combine($demo,'profile.integration')
[IO.File]::WriteAllText($icon,'sample icon')
[IO.File]::WriteAllText($app,'sample launcher')
[IO.File]::WriteAllLines($record,[string[]]@('Personal',(Get-FileHash -LiteralPath $icon).Hash,(Get-FileHash -LiteralPath $app).Hash))
$sync.Invoke($native,@($null,$profile))
foreach($file in $icon,$app,$record){if(![IO.File]::Exists($file)){throw 'Missing launcher files for an unlisted migrated profile.'}}
'Native unlisting preserved both original shortcut targets and the launcher record under artifacts.'
