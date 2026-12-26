# Runs once after an update from the window "Crystal OS", with administrator rights. Everything here may run again at any time.
$base=Split-Path $PSScriptRoot
# The own welcome page was removed on 2026-12-26.
if(Get-Service CrystalBegin -ErrorAction SilentlyContinue){& sc.exe delete CrystalBegin | Out-Null}
# The screen saver is the same program under another name.
if(Test-Path "$base\CrystalPanel.exe"){try{if(Test-Path "$base\CrystalOS.scr"){(Get-Item "$base\CrystalOS.scr").IsReadOnly=$false};Copy-Item "$base\CrystalPanel.exe" "$base\CrystalOS.scr" -Force -ErrorAction Stop}catch{}}
exit 0
