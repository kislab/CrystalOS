# Adds the own mod "Crystal OS Explorer" and three mods of the Windhawk catalog. Same files and values that Windhawk 1.7.3
# writes when a mod is installed in its window, so the mods can be changed or removed there.
param(
    [string]$Source=(Join-Path (Split-Path $PSScriptRoot) 'Windhawk'),
    [string]$DataRoot="$env:ProgramData\Windhawk",
    [string]$RegistryRoot='HKLM:\SOFTWARE\Windhawk'
)
$ErrorActionPreference='Stop'
if(!(Test-Path -LiteralPath $RegistryRoot)){throw 'Windhawk ist nicht installiert.'}
$manifest=Get-Content -LiteralPath "$Source\Mods.json" -Raw -Encoding UTF8 | ConvertFrom-Json
foreach($file in $manifest.Files){
    if((Get-FileHash -LiteralPath "$Source\$($file.File)").Hash -ne $file.Hash){throw "Prüfsumme stimmt nicht: $($file.File)"}
}
$modDirectory="$DataRoot\Engine\Mods\64"
New-Item -ItemType Directory -Path $modDirectory,"$DataRoot\ModsSource" -Force | Out-Null
# Runtime libraries of the mods; keep a copy that Windhawk already placed there.
foreach($name in 'libc++.whl','libunwind.whl'){
    if(!(Test-Path -LiteralPath "$modDirectory\$name")){Copy-Item -LiteralPath "$Source\$name" -Destination "$modDirectory\$name"}
}
function Set-Value([string]$Key,[string]$Name,$Value){
    $type=if($Value -is [string]){'String'}else{'DWord'}
    New-ItemProperty -LiteralPath $Key -Name $Name -Value $Value -PropertyType $type -Force | Out-Null
}
foreach($mod in $manifest.Mods){
    $key="$RegistryRoot\Engine\Mods\$($mod.Id)"
    # A mod that is already there may have been adjusted by the user.
    if((Test-Path -LiteralPath $key) -and (Get-ItemProperty -LiteralPath $key).LibraryFileName){Write-Output "$($mod.Id) ist schon vorhanden.";continue}
    $library="$($mod.Id)_$($mod.Version)_$(Get-Random -Minimum 100000 -Maximum 999999).dll"
    Copy-Item -LiteralPath "$Source\$($mod.Id).dll" -Destination "$modDirectory\$library"
    Copy-Item -LiteralPath "$Source\$($mod.Id).wh.cpp" -Destination "$DataRoot\ModsSource\$($mod.Id).wh.cpp" -Force
    New-Item -Path "$key\Settings" -Force | Out-Null
    foreach($setting in $mod.Settings.PSObject.Properties){Set-Value "$key\Settings" $setting.Name $setting.Value}
    Set-Value $key 'Include' $mod.Include
    Set-Value $key 'Exclude' ''
    if($mod.OnlyExplorer){
        Set-Value $key 'IncludeCustom' 'explorer.exe'
        Set-Value $key 'ExcludeCustom' ''
        Set-Value $key 'IncludeExcludeCustomOnly' 1
    }
    Set-Value $key 'Architecture' $mod.Architecture
    Set-Value $key 'Version' $mod.Version
    Set-Value $key 'Disabled' ([int][bool]$mod.Disabled)
    Set-Value $key 'SettingsChangeTime' ([int][DateTimeOffset]::UtcNow.ToUnixTimeSeconds())
    # Last, because this value makes the mod active.
    Set-Value $key 'LibraryFileName' $library
    Write-Output "$($mod.Id) $($mod.Version) eingerichtet."
}
