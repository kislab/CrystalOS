# Sets the CrystalOS background for the current user. Runs before the programs and for new users.
$ErrorActionPreference='Stop'
$base=Split-Path $PSScriptRoot
$image=Join-Path $env:WINDIR 'Web\Wallpaper\CrystalOS\CrystalOS11.png'
if(!(Test-Path -LiteralPath $image)){throw "Hintergrundbild fehlt: $image"}
# Set it only once: a background chosen later by the user must survive a repeated run.
$own='HKCU:\Software\CrystalOS'
if((Get-ItemProperty -Path $own -ErrorAction SilentlyContinue).Wallpaper -eq $image){Write-Output 'Hintergrund wurde bereits gesetzt.';return}
$desktop='HKCU:\Control Panel\Desktop'
New-ItemProperty -Path $desktop -Name WallpaperStyle -Value '10' -PropertyType String -Force | Out-Null
New-ItemProperty -Path $desktop -Name TileWallpaper -Value '0' -PropertyType String -Force | Out-Null
# Full quality: otherwise Windows compresses the image and the dark gradient shows rings.
New-ItemProperty -Path $desktop -Name JPEGImportQuality -Value 100 -PropertyType DWord -Force | Out-Null
Add-Type -Namespace CrystalOS -Name Desktop -MemberDefinition '[DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] public static extern bool SystemParametersInfo(uint action,uint value,string path,uint flags);'
if(![CrystalOS.Desktop]::SystemParametersInfo(20,0,$image,3)){throw "Hintergrund konnte nicht gesetzt werden (Fehler $([Runtime.InteropServices.Marshal]::GetLastWin32Error()))."}
if(!(Test-Path $own)){New-Item -Path $own -Force | Out-Null}
New-ItemProperty -Path $own -Name Wallpaper -Value $image -PropertyType String -Force | Out-Null
Write-Output 'CrystalOS-Hintergrund gesetzt.'
