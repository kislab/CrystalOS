# Runs as SYSTEM before the first logon: the screens Windows draws itself (lock, sign-in, restart, updates)
# use the picture of the lock screen and the accent colour of the system profile.
$ErrorActionPreference='Stop'
$reg="$env:WINDIR\System32\reg.exe"
& "$PSScriptRoot\Set-Look.ps1" -Root 'Registry::HKEY_USERS\.DEFAULT' -ColoursOnly
# Template for new accounts, so the desktop is dark from the first second.
& $reg load 'HKU\CrystalLook' (Join-Path $env:SystemDrive 'Users\Default\NTUSER.DAT') | Out-Null
if($LASTEXITCODE -ne 0){throw 'Vorlage für neue Benutzer konnte nicht geladen werden.'}
try{
    & "$PSScriptRoot\Set-Look.ps1" -Root 'Registry::HKEY_USERS\CrystalLook' -ColoursOnly
    # Keeps Windows from opening the start menu by itself at the first logon.
    & $reg add 'HKU\CrystalLook\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced' /v StartShownOnUpgrade /t REG_DWORD /d 1 /f | Out-Null
}
finally{
    for($i=0;$i -lt 10;$i++){
        [GC]::Collect();[GC]::WaitForPendingFinalizers()
        & $reg unload 'HKU\CrystalLook' | Out-Null
        if($LASTEXITCODE -eq 0){break}
        Start-Sleep -Milliseconds 500
    }
}
# Defaults for accounts without own values.
foreach($name in 'AppsUseLightTheme','SystemUsesLightTheme'){& $reg add 'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize' /v $name /t REG_DWORD /d 0 /f | Out-Null}
# Windows shows this file until a user has chosen a lock screen. The original stays next to it.
$source=Join-Path $env:WINDIR 'Web\Wallpaper\CrystalOS\CrystalOS11-Sperrbildschirm.png'
$target=Join-Path $env:WINDIR 'Web\Screen\img100.jpg'
$backup=Join-Path $env:WINDIR 'Web\Screen\img100.original.jpg'
if(!(Test-Path -LiteralPath $backup)){
    & "$env:WINDIR\System32\takeown.exe" /F $target /A | Out-Null
    & "$env:WINDIR\System32\icacls.exe" $target /grant '*S-1-5-18:F' '*S-1-5-32-544:F' /Q | Out-Null
    & "$env:WINDIR\System32\takeown.exe" /F (Split-Path $target) /A | Out-Null
    & "$env:WINDIR\System32\icacls.exe" (Split-Path $target) /grant '*S-1-5-18:(OI)(CI)F' /Q | Out-Null
    Copy-Item -LiteralPath $target -Destination $backup
}
Add-Type -AssemblyName System.Drawing
$picture=[Drawing.Image]::FromFile($source)
try{
    $codec=[Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
    $quality=New-Object Drawing.Imaging.EncoderParameters 1
    $quality.Param[0]=New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality),([long]96)
    $picture.Save($target,$codec,$quality)
}finally{$picture.Dispose()}
# Default account picture in the same look, until the user chooses an own one. The originals stay next to it.
$tiles=Join-Path $env:ProgramData 'Microsoft\User Account Pictures'
if((Test-Path -LiteralPath $tiles) -and !(Test-Path -LiteralPath "$tiles\Original")){
    New-Item -ItemType Directory -Path "$tiles\Original" | Out-Null
    foreach($file in Get-ChildItem -LiteralPath $tiles -File | Where-Object Name -match '^(user|guest)(-\d+)?\.(png|bmp)$'){
        Copy-Item -LiteralPath $file.FullName -Destination "$tiles\Original"
        $size=if($file.BaseName -match '-(\d+)$'){[int]$Matches[1]}else{448}
        $tile=New-Object Drawing.Bitmap $size,$size,([Drawing.Imaging.PixelFormat]::Format24bppRgb)
        $g=[Drawing.Graphics]::FromImage($tile);$g.SmoothingMode='AntiAlias';$g.Clear([Drawing.Color]::FromArgb(18,18,21));$g.ScaleTransform($size/100,$size/100)
        $gold=New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255,227,184));$pen=New-Object Drawing.Pen ([Drawing.Color]::FromArgb(214,186,146)),2.4
        $g.FillEllipse($gold,37,24,26,26);$g.FillPie($gold,25,56,50,44,180,180);$g.DrawEllipse($pen,2,2,96,96)
        $g.Dispose();$tile.Save($file.FullName,$(if($file.Extension -eq '.bmp'){[Drawing.Imaging.ImageFormat]::Bmp}else{[Drawing.Imaging.ImageFormat]::Png}));$tile.Dispose()
    }
}
# Quiet lock screen: no weather, stock or news cards, and a clear picture behind the sign-in.
# The CrystalOS lock screen (CrystalStage.exe) takes the place of the picture page of Windows. The sign-in itself stays Windows.
& $reg add 'HKLM\SOFTWARE\Policies\Microsoft\Windows\Personalization' /v NoLockScreen /t REG_DWORD /d 1 /f | Out-Null
& $reg add 'HKLM\SOFTWARE\Policies\Microsoft\Dsh' /v DisableWidgetsOnLockScreen /t REG_DWORD /d 1 /f | Out-Null
& $reg add 'HKLM\SOFTWARE\Policies\Microsoft\Windows\System' /v DisableAcrylicBackgroundOnLogon /t REG_DWORD /d 1 /f | Out-Null
Set-Content (Join-Path (Split-Path $PSScriptRoot) 'State\SystemLook.txt') 'Lock screen picture, dark design and gold accent set for the system and for new accounts.'
Write-Output 'Anmelde-, Neustart- und Update-Anzeige von Windows: Bild und Farben gesetzt.'
