# Offers the black and gold design to Google Chrome. It only holds colours, no program. Chrome asks once whether it may be used,
# and remembers a "no". The entry may be there before Chrome is; other browsers do not read it.
param([string]$Root='HKLM:\SOFTWARE\WOW6432Node\Google\Chrome\Extensions',[string]$File=(Join-Path (Split-Path $PSScriptRoot) 'Extras\CrystalOS-Chrome.crx'))
$ErrorActionPreference='Stop'
if(!(Test-Path -LiteralPath $File)){throw 'Das Chrome-Design fehlt.'}
$key="$Root\kmoabhkanffdjfjgngfphlclnikobgkk" # belongs to the key the design was signed with
if(!(Test-Path -LiteralPath $key)){New-Item -Path $key -Force | Out-Null}
New-ItemProperty -LiteralPath $key -Name path -Value $File -PropertyType String -Force | Out-Null
New-ItemProperty -LiteralPath $key -Name version -Value '1.0' -PropertyType String -Force | Out-Null