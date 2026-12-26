# Keeps "now" inside the active hours of Windows Update, so Windows never restarts on its own while the PC is running.
# Updates are still loaded and installed; they finish when the user restarts or shuts down.
# Started by the task "CrystalOS-Aktive-Stunden", which Set-Lean.ps1 creates and removes.
param([string]$MachineRoot='HKLM:',[int]$Hour=(Get-Date).Hour)
$ErrorActionPreference='Stop'
$key="$MachineRoot\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings"
if(!(Test-Path -LiteralPath $key)){New-Item -Path $key -Force | Out-Null}
$start=($Hour+23)%24;$end=($start+18)%24 # 18 hours are the longest time Windows accepts
foreach($pair in @('ActiveHoursStart',$start),@('ActiveHoursEnd',$end),@('SmartActiveHoursState',0)){New-ItemProperty -LiteralPath $key -Name $pair[0] -Value $pair[1] -PropertyType DWord -Force | Out-Null}
