# Works on a throwaway key; this PC is not changed.
$ErrorActionPreference='Stop'
$root='HKCU:\Software\CrystalOS-Test-'+[guid]::NewGuid().ToString('N')
$key="$root\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\msedge.exe"
try{
    & "$PSScriptRoot\Block-Browser.ps1" -Allow -Root $root
    & "$PSScriptRoot\Block-Browser.ps1" -Root $root;& "$PSScriptRoot\Block-Browser.ps1" -Root $root
    $own=(Get-ItemProperty -LiteralPath $key).Debugger
    if(!(Test-Path -LiteralPath $own)){throw 'Replacement program missing'}
    & "$PSScriptRoot\Block-Browser.ps1" -Allow -Root $root
    if((Get-ItemProperty -LiteralPath $key).Debugger){throw 'Edge stayed blocked'}
    New-ItemProperty -LiteralPath $key -Name Debugger -Value 'other.exe' | Out-Null
    & "$PSScriptRoot\Block-Browser.ps1" -Root $root;& "$PSScriptRoot\Block-Browser.ps1" -Allow -Root $root
    if((Get-ItemProperty -LiteralPath $key).Debugger -ne 'other.exe'){throw 'A foreign entry was changed'}
}finally{if(Test-Path $root){Remove-Item $root -Recurse -Force}}
'PASS: Edge is held back only during the installation, released afterwards, foreign entries survive.'
