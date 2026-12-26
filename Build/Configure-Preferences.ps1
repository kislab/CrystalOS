param([switch]$UserOnly)
$ErrorActionPreference='Stop'
$base=Split-Path $PSScriptRoot
$explorer='HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
if(!(Test-Path $explorer)){New-Item -Path $explorer -Force | Out-Null}
New-ItemProperty -Path $explorer -Name HideFileExt -Value 0 -PropertyType DWord -Force | Out-Null
New-ItemProperty -Path $explorer -Name TaskbarAl -Value 0 -PropertyType DWord -Force | Out-Null
$startAllBack='HKCU:\Software\StartIsBack'
if(!(Test-Path $startAllBack)){New-Item -Path $startAllBack -Force | Out-Null}
New-ItemProperty -Path $startAllBack -Name TaskbarCenterIcons -Value 0 -PropertyType DWord -Force | Out-Null
$search='HKCU:\Software\Microsoft\Windows\CurrentVersion\Search'
if(!(Test-Path $search)){New-Item -Path $search -Force | Out-Null}
New-ItemProperty -Path $search -Name SearchboxTaskbarMode -Value 1 -PropertyType DWord -Force | Out-Null
New-ItemProperty -Path $search -Name SearchboxTaskbarModeCache -Value 1 -PropertyType DWord -Force | Out-Null
$personalize='HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
if(!(Test-Path $personalize)){New-Item -Path $personalize -Force | Out-Null}
New-ItemProperty -Path $personalize -Name AppsUseLightTheme -Value 0 -PropertyType DWord -Force | Out-Null
New-ItemProperty -Path $personalize -Name SystemUsesLightTheme -Value 0 -PropertyType DWord -Force | Out-Null
# Required by the translucent File Explorer.
New-ItemProperty -Path $personalize -Name EnableTransparency -Value 1 -PropertyType DWord -Force | Out-Null
# New users get the background at their first logon; admin already has it from Install-All.
if($UserOnly){& "$PSScriptRoot\Set-Wallpaper.ps1"}
& "$PSScriptRoot\Remove-Bloat.ps1" -UserOnly
$languages=New-WinUserLanguageList -Language 'de-DE'
$languages[0].InputMethodTips.Clear()
$languages[0].InputMethodTips.Add('0407:00000407')
Set-WinUserLanguageList -LanguageList $languages -Force
Set-WinDefaultInputMethodOverride -InputTip '0407:00000407'
Set-WinUILanguageOverride -Language 'de-DE'
Set-Culture -CultureInfo 'de-DE'
# New-WinUserLanguageList replaces, rather than appends to, the user's layouts.
# The Setup answer file already selects German for the system and welcome screen.
if(!$UserOnly) {
    foreach($setting in @('standby-timeout-ac','hibernate-timeout-ac')) {
        & powercfg.exe /change $setting 0
        if($LASTEXITCODE -ne 0){throw "Power setting failed: $setting"}
    }
    # The screen saver starts after ten minutes, so the display must stay on longer than that.
    & powercfg.exe /change monitor-timeout-ac 30
    if($LASTEXITCODE -ne 0){Write-Warning 'Bildschirm-Abschaltung nicht geändert.'}
    $active='HKLM:\SOFTWARE\Microsoft\Active Setup\Installed Components\{A17FB742-87BB-461D-A708-E7AE8875411A}'
    if(!(Test-Path $active)){New-Item -Path $active -Force | Out-Null}
    Set-Item -Path $active -Value 'Dateiendungen und deutsche Tastatur'
    New-ItemProperty -Path $active -Name Version -Value '1,0,0,0' -PropertyType String -Force | Out-Null
    New-ItemProperty -Path $active -Name StubPath -Value ('powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -UserOnly') -PropertyType String -Force | Out-Null
    # This account is done already. Without this mark Explorer runs the script again at its next start and waits for it.
    $mine='HKCU:\Software\Microsoft\Active Setup\Installed Components\{A17FB742-87BB-461D-A708-E7AE8875411A}'
    if(!(Test-Path $mine)){New-Item -Path $mine -Force | Out-Null}
    New-ItemProperty -LiteralPath $mine -Name Version -Value '1,0,0,0' -PropertyType String -Force | Out-Null
    Set-Content "$base\State\PreferencesApplied.txt" 'Dark mode; taskbar left; search icon; extensions visible; de-DE keyboard only; automatic sleep/hibernate disabled on AC.'
}
& "$PSScriptRoot\Set-Extras.ps1"
# Resource savings; every item can be switched in the window "Crystal OS" later. A problem here is no reason to stop.
$lean=Start-Process -FilePath "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -WindowStyle Hidden -PassThru -Wait -ArgumentList ('-NoProfile -ExecutionPolicy Bypass -File "'+$PSScriptRoot+'\Set-Lean.ps1" -Default -Part '+$(if($UserOnly){'User'}else{'Both'}))
if($lean.ExitCode -ne 0){Write-Warning "Ressourcen-Einstellungen: $($lean.ExitCode)"}
# Last, so that a problem with the lock screen cannot block the settings above.
& "$PSScriptRoot\Set-Look.ps1"
Write-Output 'Dunkles Design; Taskleiste links; Suchsymbol; Dateiendungen sichtbar; nur deutsche Tastatur. Energieeinstellungen angewendet.'
