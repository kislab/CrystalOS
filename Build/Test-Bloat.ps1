# Runs Remove-Bloat.ps1 with mocks only: no app is removed and no system setting is changed.
$ErrorActionPreference='Stop'
$source=Get-Content -LiteralPath "$PSScriptRoot\Remove-Bloat.ps1" -Raw -Encoding UTF8
# User settings: write them to a throwaway key and read them back.
$scratch='Software\CrystalOS-Test-'+[guid]::NewGuid().ToString('N')
try{
    & "$PSScriptRoot\Remove-Bloat.ps1" -UserOnly -UserRoot "HKCU\$scratch"
    $ads=Get-ItemProperty "HKCU:\$scratch\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager"
    if($ads.SilentInstalledAppsEnabled -ne 0 -or $ads.'SubscribedContent-338393Enabled' -ne 0){throw 'Advertising setting missing'}
    if((Get-ItemProperty "HKCU:\$scratch\Software\Policies\Microsoft\Windows\Explorer").DisableSearchBoxSuggestions -ne 1){throw 'Search suggestions stay on'}
}finally{Remove-Item "HKCU:\$scratch" -Recurse -Force -ErrorAction SilentlyContinue}
# System part: every changing command is replaced; reg.exe calls are only recorded.
$apps=@('Clipchamp.Clipchamp','Microsoft.BingNews','Microsoft.GamingApp','MSTeams','Microsoft.WindowsStore','Microsoft.WindowsCalculator','Microsoft.Windows.Photos',
    'Microsoft.WindowsNotepad','Microsoft.GetHelp','Microsoft.XboxIdentityProvider','Microsoft.HEVCVideoExtension','Microsoft.DesktopAppInstaller','Microsoft.ZuneMusic','Microsoft.SecHealthUI')
$global:bloatRemoved=@();$global:bloatReg=@();$global:bloatFail=$false
function Get-AppxProvisionedPackage {param([switch]$Online) $apps | ForEach-Object {[pscustomobject]@{DisplayName=$_;PackageName="$_-prov"}}}
function Remove-AppxProvisionedPackage {param([switch]$Online,$PackageName) if($global:bloatFail){throw 'simulated'};$global:bloatRemoved+=$PackageName}
function Get-AppxPackage {param([switch]$AllUsers) $apps | ForEach-Object {[pscustomobject]@{Name=$_;PackageFullName="$_-inst"}}}
function Remove-AppxPackage {param($Package,[switch]$AllUsers) $global:bloatRemoved+=$Package}
function Invoke-FakeReg {$global:bloatReg+=($args -join ' ');$global:LASTEXITCODE=0}
function Test-Path {param($LiteralPath) $false}
$mocked=$source.Replace('& "$env:WINDIR\System32\reg.exe"','Invoke-FakeReg')
if($mocked -match 'reg\.exe'){throw 'A real reg.exe call is left'}
& ([scriptblock]::Create($mocked)) | Out-Null
$expected='Clipchamp.Clipchamp','Microsoft.BingNews','Microsoft.GamingApp','MSTeams' | ForEach-Object {"$_-prov";"$_-inst"}
if(Compare-Object $expected $global:bloatRemoved){throw "Wrong apps removed: $($global:bloatRemoved -join ', ')"}
if(!($global:bloatReg -match '^load HKU\\CrystalDefault') -or !($global:bloatReg -match '^unload HKU\\CrystalDefault') -or !($global:bloatReg -match '^add HKU\\CrystalDefault.*SilentInstalledAppsEnabled')){throw 'Template for new users was not prepared'}
$global:bloatFail=$true;$thrown=$false
try{& ([scriptblock]::Create($mocked)) | Out-Null}catch{$thrown=$true}
if(!$thrown){throw 'A failed removal was not reported'}
'PASS: only promotional apps are removed, needed apps stay, user and template settings are written, failures are reported.'
