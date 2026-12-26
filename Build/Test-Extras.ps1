# Writes the additional settings to throwaway keys and a throwaway folder; this PC is not changed.
$ErrorActionPreference='Stop'
$name='CrystalOS-Test-'+[guid]::NewGuid().ToString('N');$root="HKCU:\Software\$name\User";$pc="HKCU:\Software\$name\PC";$local=Join-Path $env:TEMP $name
function Get-V($Key,$Name){(Get-ItemProperty -LiteralPath $Key).$Name}
try{
    foreach($pair in @("$root\Software\Microsoft\Windows\CurrentVersion\Run",'Steam'),@("$root\Software\Microsoft\Windows\CurrentVersion\Run",'SecurityTool'),@("$pc\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run",'EpicGamesLauncher')){
        if(!(Test-Path $pair[0])){New-Item $pair[0] -Force | Out-Null};New-ItemProperty $pair[0] $pair[1] -Value 'C:\x.exe' | Out-Null
    }
    & "$PSScriptRoot\Set-Extras.ps1" -Root $root -MachineRoot $pc -LocalData $local -SettingsOnly | Out-Null
    & "$PSScriptRoot\Set-Extras.ps1" -MachineRoot $pc -Machine | Out-Null
    $cv="$root\Software\Microsoft\Windows\CurrentVersion"
    if((Get-V "$cv\Explorer\Advanced" 'Hidden') -ne 1 -or (Get-V "$cv\Explorer\Advanced" 'HideFileExt') -ne 0){throw 'Explorer view'}
    if((Get-V "$cv\Explorer\Advanced\TaskbarDeveloperSettings" 'TaskbarEndTask') -ne 1 -or (Get-V "$root\Software\Microsoft\Clipboard" 'EnableClipboardHistory') -ne 1){throw 'Taskbar or clipboard'}
    if((Get-V "$cv\StorageSense\Parameters\StoragePolicy" '512') -ne 0){throw 'Downloads folder must stay untouched'}
    $user=Get-Item "$cv\Explorer\StartupApproved\Run"
    if($user.GetValue('Steam')[0] -ne 3 -or $user.GetValueNames() -contains 'SecurityTool'){throw 'Autostart: only the listed programs may be switched off'}
    if((Get-Item "$pc\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32").GetValue('EpicGamesLauncher')[0] -ne 3){throw 'Autostart 32 bit'}
    if((Get-V "$root\Control Panel\Desktop" 'SCRNSAVE.EXE') -notlike '*\CrystalOS.scr' -or (Get-V "$root\Software\CrystalOS" 'VolumeRing') -ne 1){throw 'Screen saver or background parts'}
    if((Get-V "$root\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location\NonPackaged" 'Value') -ne 'Allow'){throw 'Location'}
    $terminal=Get-Content "$local\Microsoft\Windows Terminal\Fragments\CrystalOS\CrystalOS.json" -Raw | ConvertFrom-Json
    if($terminal.profiles.Count -ne 2 -or $terminal.schemes[0].name -ne 'CrystalOS'){throw 'Terminal file'}
    if((Get-V "$pc\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Shell Icons" '3') -notlike '*Ordner.ico,0' -or (Get-V "$pc\SOFTWARE\Policies\Microsoft\Edge" 'NewTabPageContentEnabled') -ne 0){throw 'Machine part'}
    # Changes made by the user survive a second run.
    Set-ItemProperty "$cv\Explorer\Advanced" Hidden 2
    & "$PSScriptRoot\Set-Extras.ps1" -Root $root -MachineRoot $pc -LocalData $local -SettingsOnly | Out-Null
    if((Get-V "$cv\Explorer\Advanced" 'Hidden') -ne 2){throw 'A second run overwrote a user setting'}
}finally{if(Test-Path "HKCU:\Software\$name"){Remove-Item "HKCU:\Software\$name" -Recurse -Force};if(Test-Path $local){Remove-Item $local -Recurse -Force}}
'PASS: Explorer, clipboard, end task, clean-up, quiet autostart, terminal, folder icons, Edge, and user changes survive.'
