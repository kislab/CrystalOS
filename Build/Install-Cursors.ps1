param([switch]$RegisterOnly)
$ErrorActionPreference = 'Stop'
$base = Split-Path $PSScriptRoot
[object[]]$schemes=Get-Content -LiteralPath "$base\Schemes.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$target = Join-Path $env:WINDIR 'Cursors\CustomCollection'
if (!$RegisterOnly) {
    New-Item -ItemType Directory -Path $target -Force | Out-Null
    # Moving within one drive takes a moment, copying 240 MB half a minute. A repeated run finds the folder empty.
    foreach($item in @(Get-ChildItem -LiteralPath "$base\Cursors" -Force -ErrorAction SilentlyContinue)){
        if(Test-Path -LiteralPath (Join-Path $target $item.Name)){Copy-Item -LiteralPath $item.FullName -Destination $target -Recurse -Force}
        else{Move-Item -LiteralPath $item.FullName -Destination $target}
    }
}
$key = 'HKCU:\Control Panel\Cursors\Schemes'
if(!(Test-Path $key)){New-Item -Path $key -Force | Out-Null}
foreach ($scheme in $schemes) {
    $paths = @($scheme.Files | ForEach-Object {if($_){Join-Path $target $_}else{''}})
    foreach ($path in $paths) {if($path -and !(Test-Path -LiteralPath $path)){throw "Cursor file missing: $path"}}
    New-ItemProperty -LiteralPath $key -Name $scheme.Name -Value ($paths -join ',') -PropertyType String -Force | Out-Null
}
# The pack chosen on the page of the setup; DarkCrystal if there was no choice.
$wanted='DarkCrystal'
$choice="$base\State\Cursor.txt"
if(Test-Path -LiteralPath $choice){$text="$(Get-Content -LiteralPath $choice -Raw -Encoding UTF8)".Trim();if($schemes.Name -contains $text){$wanted=$text}}
$selected = $schemes | Where-Object Name -eq $wanted | Select-Object -First 1
if(!$selected){$selected=$schemes | Select-Object -First 1} # the public package has fewer packs
if(!$selected){throw 'No cursor scheme found'}
$roles = @('Arrow','Help','AppStarting','Wait','Crosshair','IBeam','NWPen','No','SizeNS','SizeWE','SizeNWSE','SizeNESW','SizeAll','UpArrow','Hand','Pin','Person')
$cursorKey = 'HKCU:\Control Panel\Cursors'
for($i=0;$i -lt $roles.Count;$i++) {
    New-ItemProperty -LiteralPath $cursorKey -Name $roles[$i] -Value $(if($selected.Files[$i]){Join-Path $target $selected.Files[$i]}else{''}) -PropertyType ExpandString -Force | Out-Null
}
Set-Item -LiteralPath $cursorKey -Value $selected.Name
New-ItemProperty -LiteralPath $cursorKey -Name 'Scheme Source' -Value 1 -PropertyType DWord -Force | Out-Null
Add-Type 'using System.Runtime.InteropServices; public static class CursorRefresh { [DllImport("user32.dll",SetLastError=true)] public static extern bool SystemParametersInfo(uint a,uint b,System.IntPtr c,uint d); }'
# Right after the first logon Windows may refuse this for a few seconds. The scheme is already stored,
# so the pointers appear at the next logon at the latest: no reason to report a failure.
$refreshed=$false
for($try=0;$try -lt 10 -and !$refreshed;$try++){
    $refreshed=[CursorRefresh]::SystemParametersInfo(0x57,0,[IntPtr]::Zero,$(if($RegisterOnly -or $try%2){0}else{3}))
    if(!$refreshed){Start-Sleep -Milliseconds 500}
}
if(!$refreshed){Write-Warning 'Mauszeiger werden erst bei der nächsten Anmeldung sichtbar.'}
if(!$RegisterOnly) {
    $active = 'HKLM:\SOFTWARE\Microsoft\Active Setup\Installed Components\{EB61D0DD-C807-40A8-A6C7-06A43C813016}'
    if(!(Test-Path $active)){New-Item -Path $active -Force | Out-Null}
    Set-Item -LiteralPath $active -Value 'Custom cursor collection'
    New-ItemProperty -LiteralPath $active -Name Version -Value '1,0,0,0' -PropertyType String -Force | Out-Null
    New-ItemProperty -LiteralPath $active -Name StubPath -Value ('powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "'+$PSCommandPath+'" -RegisterOnly') -PropertyType String -Force | Out-Null
    # This account is done already. Without this mark Explorer runs the script again at its next start and waits for it.
    $mine='HKCU:\Software\Microsoft\Active Setup\Installed Components\{EB61D0DD-C807-40A8-A6C7-06A43C813016}'
    if(!(Test-Path $mine)){New-Item -Path $mine -Force | Out-Null}
    New-ItemProperty -LiteralPath $mine -Name Version -Value '1,0,0,0' -PropertyType String -Force | Out-Null
}
Write-Output "$($schemes.Count) cursor schemes registered; $($selected.Name) selected."

