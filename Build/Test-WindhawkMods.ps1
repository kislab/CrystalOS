# Installs the mods into a throwaway folder and registry key; the real Windhawk is never touched.
$ErrorActionPreference='Stop'
$id='CrystalOS-Test-'+[guid]::NewGuid().ToString('N')
$data=Join-Path $env:TEMP $id;$registry="HKCU:\Software\$id"
$run={& "$PSScriptRoot\Install-WindhawkMods.ps1" -Source "$PSScriptRoot\Windhawk" -DataRoot $data -RegistryRoot $registry}
try{
    $refused=$false;try{& $run | Out-Null}catch{$refused=$true}
    if(!$refused -or (Test-Path $data)){throw 'Ran without Windhawk'}
    New-Item $registry -Force | Out-Null
    & $run | Out-Null
    $translucent=Get-ItemProperty "$registry\Engine\Mods\translucent-windows"
    if($translucent.IncludeExcludeCustomOnly -ne 1 -or $translucent.IncludeCustom -ne 'explorer.exe' -or $translucent.Disabled -ne 1){throw 'Translucent Windows is not limited to Explorer'}
    foreach($mod in 'local@crystal-os-explorer','translucent-windows','windows-11-file-explorer-styler','windows-11-notification-center-styler'){
        $library=(Get-ItemProperty "$registry\Engine\Mods\$mod").LibraryFileName
        if($library -notmatch "^$mod`_[\d.]+_\d{6}\.dll$" -or !(Test-Path "$data\Engine\Mods\64\$library") -or !(Test-Path "$data\ModsSource\$mod.wh.cpp")){throw "$mod incomplete"}
    }
    $own=Get-ItemProperty "$registry\Engine\Mods\local@crystal-os-explorer"
    if($own.Disabled -ne 0 -or $own.Include -ne 'explorer.exe' -or (Get-ItemProperty "$registry\Engine\Mods\local@crystal-os-explorer\Settings").darkness -ne 72){throw 'Own mod is not active'}
    if((Get-ItemProperty "$registry\Engine\Mods\windows-11-file-explorer-styler").Disabled -ne 1){throw 'The other Explorer mod is active'}
    if((Get-ItemProperty "$registry\Engine\Mods\translucent-windows\Settings").'BackgroundEffects.type' -ne 'acrylicblur'){throw 'Blur setting missing'}
    if((Get-ItemProperty "$registry\Engine\Mods\windows-11-file-explorer-styler\Settings").theme -ne 'Translucent Explorer11'){throw 'Theme setting missing'}
    # A second run keeps changes made by the user.
    Set-ItemProperty "$registry\Engine\Mods\local@crystal-os-explorer" Disabled 1
    & $run | Out-Null
    if((Get-ItemProperty "$registry\Engine\Mods\local@crystal-os-explorer").Disabled -ne 1 -or @(Get-ChildItem "$data\Engine\Mods\64\*.dll").Count -ne 4){throw 'A second run changed existing mods'}
    # An older own mod is renewed and stays switched off; nothing else is touched, and nothing removed comes back.
    $ownKey="$registry\Engine\Mods\local@crystal-os-explorer"
    Set-ItemProperty $ownKey Version '1.0.0';Set-ItemProperty "$ownKey\Settings" darkness 50;$before=(Get-ItemProperty $ownKey).LibraryFileName
    Remove-Item "$registry\Engine\Mods\translucent-windows" -Recurse
    & "$PSScriptRoot\Install-WindhawkMods.ps1" -Source "$PSScriptRoot\Windhawk" -DataRoot $data -RegistryRoot $registry -UpdateOwn | Out-Null
    $after=Get-ItemProperty $ownKey
    if($after.LibraryFileName -eq $before -or !(Test-Path "$data\Engine\Mods\64\$($after.LibraryFileName)") -or $after.Version -eq '1.0.0' -or $after.Disabled -ne 1 -or (Get-ItemProperty "$ownKey\Settings").darkness -ne 50 -or (Test-Path "$registry\Engine\Mods\translucent-windows")){throw 'Renewing the own mod failed'}
}finally{
    if(Test-Path $registry){Remove-Item $registry -Recurse -Force}
    if(Test-Path $data){Remove-Item -LiteralPath $data -Recurse -Force}
}
'PASS: Windhawk check, file hashes, Explorer-only rule, settings, and no overwriting of existing mods.'
