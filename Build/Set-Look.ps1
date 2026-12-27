# CrystalOS look for the current user: gold accent, classic context menu, black translucent
# StartAllBack taskbar and start menu, lock screen. Applied once, later changes by the user stay.
# -ColoursOnly is for the sign-in screen and the template of new accounts: colours and dark design, no marker.
param([string]$Root='HKCU:',[switch]$SkipLockScreen,[switch]$ColoursOnly)
$ErrorActionPreference='Stop'
$own="$Root\Software\CrystalOS"
if(!$ColoursOnly -and (Get-ItemProperty -Path $own -ErrorAction SilentlyContinue).Look -eq 1){Write-Output 'Aussehen wurde bereits gesetzt.';return}
function Set-Value([string]$Key,[string]$Name,$Value,[string]$Type='DWord'){
    if(!(Test-Path -LiteralPath $Key)){New-Item -Path $Key -Force | Out-Null}
    # Colours are given as hexadecimal text, because they use all 32 bits and PowerShell integers are signed.
    if($Type -eq 'DWord' -and $Value -is [string]){$Value=[Convert]::ToInt32($Value,16)}
    New-ItemProperty -LiteralPath $Key -Name $Name -Value $Value -PropertyType $Type -Force | Out-Null
}
# Gold of the ring: three lighter shades, the accent itself, three darker shades, Windows' fixed last entry.
[byte[]]$palette=foreach($colour in 'FFE3B8','F2CB93','E3B97C','C99A58','A67C40','7F5D2C','553D1B'){
    [Convert]::ToByte($colour.Substring(0,2),16);[Convert]::ToByte($colour.Substring(2,2),16);[Convert]::ToByte($colour.Substring(4,2),16);0xFF
}
$palette+=[byte[]](0x88,0x17,0x98,0x00)
$accent="$Root\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"
Set-Value $accent 'AccentPalette' $palette 'Binary'
Set-Value $accent 'AccentColorMenu' 'FF589AC9' # gold as ABGR
Set-Value $accent 'StartColorMenu' 'FF407CA6'
$dwm="$Root\Software\Microsoft\Windows\DWM"
Set-Value $dwm 'AccentColor' 'FF589AC9'
Set-Value $dwm 'ColorizationColor' 'C4C99A58' # gold as ARGB
Set-Value $dwm 'ColorizationAfterglow' 'C4C99A58'
Set-Value $dwm 'ColorPrevalence' 0
Set-Value "$Root\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize" 'ColorPrevalence' 0
Set-Value "$Root\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize" 'EnableTransparency' 1
if($ColoursOnly){
    foreach($name in 'AppsUseLightTheme','SystemUsesLightTheme'){Set-Value "$Root\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize" $name 0}
    return
}
# Otherwise Windows derives a new accent colour from the wallpaper.
Set-Value "$Root\Control Panel\Desktop" 'AutoColorization' 0
# An empty handler makes Explorer fall back to the complete classic context menu.
$menu="$Root\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32"
New-Item -Path $menu -Force | Out-Null
Set-Item -LiteralPath $menu -Value ''
# StartAllBack replaces taskbar and start menu, so its own settings are used instead of further mods.
$startAllBack="$Root\Software\StartIsBack"
Set-Value $startAllBack 'TaskbarTranslucentEffect' 1
# Keep the window of Windows 11 with its tabs. StartAllBack would put the old ribbon there, which the own Explorer look does not fit.
Set-Value $startAllBack 'FrameStyle' 0
foreach($part in @('Taskbar',0x59),@('StartMenu',0xB3)){
    Set-Value $startAllBack ($part[0]+'Color') 0x0E0C0C
    Set-Value $startAllBack ($part[0]+'Alpha') $part[1]
    Set-Value $startAllBack ($part[0]+'Blur') 3
}
if(!$SkipLockScreen){
    # Without this, Windows Spotlight replaces the picture again.
    Set-Value "$Root\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager" 'RotatingLockScreenEnabled' 0
    $image=Join-Path $env:WINDIR 'Web\Wallpaper\CrystalOS\CrystalOS11-Sperrbildschirm.png'
    if(!(Test-Path -LiteralPath $image)){throw "Bild für den Sperrbildschirm fehlt: $image"}
    # Right after the programs Windows can be busy for a while. The picture is only a reserve behind the own sign-in screen,
    # so it gets three patient tries and never holds up the setup.
    $problem='';$done=$false
    for($try=1;$try -le 3 -and !$done;$try++){
        try{
            Add-Type -AssemblyName System.Runtime.WindowsRuntime
            $null=[Windows.System.UserProfile.LockScreen,Windows.System.UserProfile,ContentType=WindowsRuntime]
            $null=[Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime]
            $methods=[System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {$_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1}
            $operation=$methods | Where-Object {$_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1'} | Select-Object -First 1
            $action=$methods | Where-Object {$_.GetParameters()[0].ParameterType.Name -eq 'IAsyncAction'} | Select-Object -First 1
            $task=$operation.MakeGenericMethod([Windows.Storage.StorageFile]).Invoke($null,@([Windows.Storage.StorageFile]::GetFileFromPathAsync($image)))
            if(!$task.Wait(30000)){throw 'Bild für den Sperrbildschirm konnte nicht geöffnet werden.'}
            $set=$action.Invoke($null,@([Windows.System.UserProfile.LockScreen]::SetImageFileAsync($task.Result)))
            if(!$set.Wait(45000)){throw 'Sperrbildschirm antwortet nicht.'}
            $done=$true
        }catch{$problem=$_.Exception.Message;Start-Sleep -Seconds 2}
    }
    if(!$done){Write-Warning "Bild für den Sperrbildschirm nicht gesetzt: $problem"}
}
Set-Value $own 'Look' 1
Write-Output 'Gold als Akzentfarbe, klassisches Kontextmenü, Taskleiste, Startmenü und Sperrbildschirm gesetzt.'
