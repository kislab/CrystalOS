# Additional CrystalOS settings, applied once per user: later changes by the user stay.
#   Explorer shows extensions and hidden files, clipboard history, end task in the taskbar, automatic clean-up,
#   quiet autostart, start button, terminal colours, own window "Crystal OS" with start sound and glowing background.
# -Machine sets the part for the whole PC: folder icons, diagnostic data, Edge start page.
param([string]$Root='HKCU:',[string]$MachineRoot='HKLM:',[switch]$Machine,[string]$LocalData=$env:LOCALAPPDATA,[switch]$SettingsOnly)
$ErrorActionPreference='Stop'
$base=Split-Path $PSScriptRoot
$extras=Join-Path $base 'Extras'
function Set-Value([string]$Key,[string]$Name,$Value,[string]$Type='DWord'){
    if(!(Test-Path -LiteralPath $Key)){New-Item -Path $Key -Force | Out-Null}
    New-ItemProperty -LiteralPath $Key -Name $Name -Value $Value -PropertyType $Type -Force | Out-Null
}
if($Machine){
    # Golden folders: closed and open. Windows uses its own icons again when these two values are removed.
    $icons="$MachineRoot\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Shell Icons"
    foreach($index in '3','4'){Set-Value $icons $index "$extras\Ordner.ico,0" 'String'}
    # Drives, "Dieser PC" and the known folders; the part of each user follows at sign-in.
    if($MachineRoot -eq 'HKLM:' -and (Test-Path "$base\CrystalPanel.exe")){$set=Start-Process "$base\CrystalPanel.exe" -ArgumentList '--icons on' -PassThru -Wait;if($set.ExitCode -ne 0){Write-Warning "Symbole nicht eingerichtet: $($set.ExitCode)"}}
    # AllowTelemetry is already set in Configure-Defaults.ps1; the Home edition always sends the required minimum.
    Set-Value "$MachineRoot\SOFTWARE\Policies\Microsoft\Windows\DataCollection" 'DoNotShowFeedbackNotifications' 1
    Set-Value "$MachineRoot\SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo" 'DisabledByGroupPolicy' 1
    # Edge: empty new tab without news, sponsored links and picture.
    $edge="$MachineRoot\SOFTWARE\Policies\Microsoft\Edge"
    foreach($name in 'NewTabPageContentEnabled','NewTabPageQuickLinksEnabled','NewTabPageAppLauncherEnabled','NewTabPageHideDefaultTopSites'){Set-Value $edge $name ([int]($name -like '*Hide*'))}
    Set-Value $edge 'NewTabPageAllowedBackgroundTypes' 3
    # Location on: automatic time zone for the clock, list of wireless networks.
    Set-Value "$MachineRoot\SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location" 'Value' 'Allow' 'String'
    Set-Value "$MachineRoot\SYSTEM\CurrentControlSet\Services\tzautoupdate" 'Start' 3
    Write-Output 'Ordnersymbole, Diagnosedaten und Edge-Startseite gesetzt.'
    return
}
$own="$Root\Software\CrystalOS"
if((Get-ItemProperty -Path $own -ErrorAction SilentlyContinue).Extras -eq 1){Write-Output 'Zusatzeinstellungen wurden bereits gesetzt.';return}
$cv="$Root\Software\Microsoft\Windows\CurrentVersion"
Set-Value "$cv\Explorer\Advanced" 'HideFileExt' 0
Set-Value "$cv\Explorer\Advanced" 'Hidden' 1          # hidden files, but not the protected system files
Set-Value "$cv\Explorer\Advanced\TaskbarDeveloperSettings" 'TaskbarEndTask' 1
Set-Value "$Root\Software\Microsoft\Clipboard" 'EnableClipboardHistory' 1
Set-Value "$cv\AdvertisingInfo" 'Enabled' 0
foreach($end in '','\NonPackaged'){Set-Value "$cv\CapabilityAccessManager\ConsentStore\location$end" 'Value' 'Allow' 'String'}
Set-Value "$cv\Privacy" 'TailoredExperiencesWithDiagnosticDataEnabled' 0
Set-Value "$Root\Software\Microsoft\Siuf\Rules" 'NumberOfSIUFInPeriod' 0
# Storage Sense once a week: temporary files, recycle bin after 30 days, never the Downloads folder.
$sense="$cv\StorageSense\Parameters\StoragePolicy"
foreach($pair in @('01',1),@('04',1),@('2048',7),@('08',1),@('256',30),@('32',0),@('512',0)){Set-Value $sense $pair[0] $pair[1]}
# Same switch as in the Task Manager: the programs stay installed and can be switched on again there.
$quiet='Steam|Discord|EpicGamesLauncher|EADM|EA ?Desktop|EALauncher|Ubisoft|Uplay|Battle\.net|Free Download Manager|FDM|StreamFab'
$admin=([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
foreach($hive in $Root,$MachineRoot){
    if($hive -eq 'HKLM:' -and !$admin){continue} # further accounts set only their own part
    foreach($part in @('Run','Run'),@('Run32','Run')){
        $run=if($part[0] -eq 'Run32'){"$hive\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"}else{"$hive\Software\Microsoft\Windows\CurrentVersion\Run"}
        if($hive -eq $Root -and $part[0] -eq 'Run32' -or !(Test-Path -LiteralPath $run)){continue}
        $key=Get-Item -LiteralPath $run
        foreach($name in $key.GetValueNames()){
            if("$name $($key.GetValue($name))" -match $quiet){Set-Value "$hive\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\$($part[0])" $name ([byte[]](3,0,0,0,0,0,0,0,0,0,0,0)) 'Binary'}
        }
    }
}
# Golden ring as start button of StartAllBack.
Set-Value "$Root\Software\StartIsBack" 'OrbBitmap' "$extras\Startknopf.png" 'String'
# Colours for the terminal: an extension file, so the own settings of the user are never touched.
$fragment=Join-Path $LocalData 'Microsoft\Windows Terminal\Fragments\CrystalOS'
New-Item -ItemType Directory -Path $fragment -Force | Out-Null
$scheme=[ordered]@{name='CrystalOS';background='#0C0C0E';foreground='#EFEAE2';cursorColor='#FFE3B8';selectionBackground='#7F5D2C'
    black='#16161A';red='#E5705C';green='#A9B97A';yellow='#E3B97C';blue='#8CA6C4';purple='#B99AC2';cyan='#8FBDB5';white='#CFC9C0'
    brightBlack='#5E5A55';brightRed='#FF8A73';brightGreen='#C5D691';brightYellow='#FFE3B8';brightBlue='#A9C3E0';brightPurple='#D5B6DE';brightCyan='#ABDAD1';brightWhite='#FFFDF8'}
$profiles=foreach($id in '{61c54bbd-c2c6-5271-96e7-009a87ff44bf}','{0caa0dad-35be-5f56-a8ff-afceeeaa6101}'){[ordered]@{updates=$id;colorScheme='CrystalOS';opacity=88;useAcrylic=$true;cursorShape='bar'}} # PowerShell, Eingabeaufforderung
[IO.File]::WriteAllText("$fragment\CrystalOS.json",([ordered]@{profiles=@($profiles);schemes=@($scheme)} | ConvertTo-Json -Depth 5),(New-Object Text.UTF8Encoding $false))
$panel=Join-Path $base 'CrystalPanel.exe'
Set-Value $own 'Sound' 1
Set-Value $own 'Animated' 1
foreach($name in 'VolumeRing','Widget','Music','Drives','Search','ShotNames','Clip','Mixer','DiskWatch','CamSign','NetWatch','UsbSign'){Set-Value $own $name 1}
# Screen saver with the ring after ten minutes; Windows does not ask for a password afterwards.
$saver=Join-Path $base 'CrystalOS.scr'
if($SettingsOnly -or (Test-Path -LiteralPath $saver)){
    foreach($pair in @('SCRNSAVE.EXE',$saver),@('ScreenSaveActive','1'),@('ScreenSaveTimeOut','600'),@('ScreenSaverIsSecure','0')){Set-Value "$Root\Control Panel\Desktop" $pair[0] $pair[1] 'String'}
}
Set-Value "$cv\Run" 'CrystalOS' ('"'+$panel+'" --background') 'String'
if(!$SettingsOnly){
    if(!(Test-Path -LiteralPath $panel)){throw "Crystal-OS-Fenster fehlt: $panel"}
    # Own folder for screenshots, also in the navigation of the Explorer. A folder chosen by the user before stays.
    $move=Start-Process -FilePath $panel -ArgumentList '--screenshots' -PassThru -Wait
    $shots=(Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders' -ErrorAction SilentlyContinue).'{B7BEDE81-DF94-4682-A7D8-57A52620B86F}'
    if($move.ExitCode -ne 0){Write-Warning "Ordner für Screenshots nicht eingerichtet: $($move.ExitCode)"}
    elseif($shots){try{(New-Object -ComObject Shell.Application).Namespace([Environment]::ExpandEnvironmentVariables($shots)).Self.InvokeVerb('pintohome')}catch{Write-Warning 'Ordner für Screenshots nicht im Schnellzugriff.'}}
    $sounds=Start-Process -FilePath $panel -ArgumentList '--sounds' -PassThru -Wait
    if($sounds.ExitCode -ne 0){Write-Warning "Systemklänge nicht eingerichtet: $($sounds.ExitCode)"}
    $shell=New-Object -ComObject WScript.Shell
    foreach($folder in [Environment]::GetFolderPath('Desktop'),[Environment]::GetFolderPath('Programs')){
        $link=$shell.CreateShortcut((Join-Path $folder 'Crystal OS.lnk'));$link.TargetPath=$panel;$link.WorkingDirectory=$base;$link.Description='Farben, Mauszeiger und Hintergrund';$link.Save()
    }
    # Explorer, "Senden an": opens the window for secure deletion, which asks before it does anything.
    $link=$shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('SendTo')) 'Sicher löschen (Crystal OS).lnk'));$link.TargetPath=$panel;$link.Arguments='--shred';$link.WorkingDirectory=$base;$link.Save()
}
Set-Value $own 'Extras' 1
Write-Output 'Explorer, Zwischenablage, Taskleiste, Aufräumen, Autostart, Startknopf, Terminal und Crystal-OS-Fenster eingerichtet.'
