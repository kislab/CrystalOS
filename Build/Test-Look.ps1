# Writes the look to a throwaway key and reads it back; the desktop of this PC is not changed.
$ErrorActionPreference='Stop'
$name='CrystalOS-Test-'+[guid]::NewGuid().ToString('N');$root="HKCU:\Software\$name"
try{
    & "$PSScriptRoot\Set-Look.ps1" -Root $root -ColoursOnly
    if((Get-ItemProperty "$root\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize").SystemUsesLightTheme -ne 0 -or (Test-Path "$root\Software\CrystalOS") -or (Test-Path "$root\Software\StartIsBack")){throw 'Colours only: wrong scope'}
    & "$PSScriptRoot\Set-Look.ps1" -Root $root -SkipLockScreen | Out-Null
    $accent=Get-ItemProperty "$root\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"
    if($accent.AccentPalette.Count -ne 32 -or ('{0:X8}' -f $accent.AccentColorMenu) -ne 'FF589AC9' -or ('{0:X8}' -f $accent.StartColorMenu) -ne 'FF407CA6'){throw 'Accent colour is wrong'}
    if(('{0:X8}' -f (Get-ItemProperty "$root\Software\Microsoft\Windows\DWM").ColorizationColor) -ne 'C4C99A58'){throw 'Window colour is wrong'}
    $menu=(Get-Item "$root\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32")
    if($menu.GetValueNames() -notcontains '' -or $menu.GetValue('') -ne ''){throw 'Classic context menu needs an existing empty default value'}
    if((Get-ItemProperty "$root\Software\StartIsBack").TaskbarAlpha -ne 0x59){throw 'Taskbar setting missing'}
    if((Get-ItemProperty "$root\Software\StartIsBack").FrameStyle -ne 0){throw 'Explorer window setting missing'}
    # Changes made by the user survive a second run.
    Set-ItemProperty "$root\Software\StartIsBack" TaskbarAlpha 200
    & "$PSScriptRoot\Set-Look.ps1" -Root $root -SkipLockScreen | Out-Null
    if((Get-ItemProperty "$root\Software\StartIsBack").TaskbarAlpha -ne 200){throw 'A second run overwrote a user setting'}
}finally{if(Test-Path $root){Remove-Item $root -Recurse -Force}}
'PASS: gold accent, classic context menu, StartAllBack colours, and user changes survive.'
