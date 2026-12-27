# Runs once after an update from the window "Crystal OS", with administrator rights. Everything here may run again at any time.
$base=Split-Path $PSScriptRoot
# The own welcome page was removed on 2026-12-26.
if(Get-Service CrystalBegin -ErrorAction SilentlyContinue){& sc.exe delete CrystalBegin | Out-Null}
# The ring stays on the screen while Windows installs updates: its service is told first about the shutdown.
$control='HKLM:\SYSTEM\CurrentControlSet\Control'
$order=@((Get-ItemProperty $control).PreshutdownOrder | Where-Object {$_ -and $_ -ne 'CrystalStage'})
Set-ItemProperty -Path $control -Name PreshutdownOrder -Value ([string[]](@('CrystalStage')+$order)) -Type MultiString
# A newer version of the own Explorer look, and the window of Windows 11 that it belongs to. A choice made in StartAllBack stays.
if((Test-Path 'HKLM:\SOFTWARE\Windhawk') -and (Test-Path "$base\Windhawk\Mods.json")){try{& "$PSScriptRoot\Install-WindhawkMods.ps1" -UpdateOwn | Out-Null}catch{}}
foreach($user in Get-ChildItem Registry::HKEY_USERS -ErrorAction SilentlyContinue | Where-Object {$_.PSChildName -match '^S-1-5-21-[\d-]+$'}){
    $key="Registry::HKEY_USERS\$($user.PSChildName)\Software\StartIsBack"
    if((Test-Path $key) -and $null -eq (Get-ItemProperty $key).FrameStyle){New-ItemProperty -Path $key -Name FrameStyle -Value 0 -PropertyType DWord -Force | Out-Null}
}
# Icons for drives and folders arrive once; after that the switch in the window "Crystal OS" decides.
if((Test-Path "$base\Extras\Symbole\PC.ico") -and (Get-ItemProperty 'HKLM:\SOFTWARE\CrystalOS' -ErrorAction SilentlyContinue).Symbols -ne 1){Start-Process "$base\CrystalPanel.exe" -ArgumentList '--icons on' -Wait}
# The design for Google Chrome. Chrome asks before it uses it.
if(Test-Path "$PSScriptRoot\Set-ChromeLook.ps1"){try{& "$PSScriptRoot\Set-ChromeLook.ps1"}catch{}}
# The screen saver is the same program under another name.
if(Test-Path "$base\CrystalPanel.exe"){try{if(Test-Path "$base\CrystalOS.scr"){(Get-Item "$base\CrystalOS.scr").IsReadOnly=$false};Copy-Item "$base\CrystalPanel.exe" "$base\CrystalOS.scr" -Force -ErrorAction Stop}catch{}}
exit 0
