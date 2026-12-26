# Some installers open a web page when they are done. While the programs are installed, Windows starts
# systray.exe instead of Edge, which ends at once. Install-All.ps1 always takes this back at its end.
# The Edge component that other programs use for their windows (WebView2) is not affected.
param([switch]$Allow,[string]$Root='HKLM:')
$ErrorActionPreference='Stop'
$key="$Root\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\msedge.exe"
$own="$env:WINDIR\System32\systray.exe"
$current=(Get-ItemProperty -LiteralPath $key -ErrorAction SilentlyContinue).Debugger
if($Allow){if($current -eq $own){Remove-ItemProperty -LiteralPath $key -Name Debugger}}
elseif(!$current){
    if(!(Test-Path -LiteralPath $key)){New-Item -Path $key -Force | Out-Null}
    New-ItemProperty -LiteralPath $key -Name Debugger -Value $own -PropertyType String -Force | Out-Null
}
