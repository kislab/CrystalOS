# Runs as SYSTEM during specialize, before the admin profile's first logon.
$ErrorActionPreference='Stop'
$base=Split-Path $PSScriptRoot
New-Item -ItemType Directory -Path "$base\Logs","$base\State" -Force | Out-Null
Start-Transcript -Path "$base\Logs\VLC-Standardprogramme.log" -Append
try {
    $skipFile="$base\State\Skip.txt" # programs switched off in the setup
    if((Test-Path -LiteralPath $skipFile) -and @(Get-Content -LiteralPath $skipFile -Encoding UTF8) -contains 'VLC'){
        Set-Content "$base\State\VLCDefaultsPrepared.txt" 'VLC was switched off in the setup; the video programs of Windows stay.'
    }else{
    $installer=Join-Path $base 'Apps\vlc-3.0.23-win64.exe'
    [object[]]$hashes=Get-Content "$base\Installer-Hashes.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $expected=@($hashes | Where-Object File -eq 'vlc-3.0.23-win64.exe')
    if($expected.Count -ne 1 -or (Get-FileHash -LiteralPath $installer).Hash -ne $expected[0].Hash){throw 'VLC installer hash mismatch'}
    if(!(Test-Path -LiteralPath "$env:ProgramFiles\VideoLAN\VLC\vlc.exe")){
        $process=Start-Process -FilePath $installer -ArgumentList '/S' -PassThru
        [void]$process.Handle # keeps ExitCode readable in Windows PowerShell 5.1
        if(!$process.WaitForExit(600000)){throw 'VLC installer timed out'}
        if($process.ExitCode -notin 0,3010){throw "VLC installation failed: $($process.ExitCode)"}
    }
    if(!(Test-Path -LiteralPath "$env:ProgramFiles\VideoLAN\VLC\vlc.exe")){throw 'VLC executable not found'}
    $baseline=Join-Path $base 'State\Original-DefaultAssociations.xml'
    & dism.exe /Online ("/Export-DefaultAppAssociations:$baseline") ("/LogPath:$base\Logs\DISM-Associations.log")
    if($LASTEXITCODE -ne 0 -or !(Test-Path $baseline)) {
        $inbox=Join-Path $env:WINDIR 'System32\OEMDefaultAssociations.xml'
        if(!(Test-Path -LiteralPath $inbox)){throw 'Cannot obtain baseline default associations'}
        Copy-Item -LiteralPath $inbox -Destination $baseline -Force
    }
    [xml]$associations=Get-Content -LiteralPath $baseline -Raw
    if(!$associations.DefaultAssociations){throw 'Invalid baseline associations XML'}
    $extensions=@('.mp4','.mkv','.avi','.mov','.wmv','.webm','.m4v','.mpg','.mpeg','.ts','.m2ts','.flv','.ogv','.3gp')
    foreach($extension in $extensions) {
        $progId='VLC'+$extension
        if(!(Test-Path -LiteralPath ('Registry::HKEY_LOCAL_MACHINE\SOFTWARE\Classes\'+$progId))){throw "VLC ProgID is not registered: $progId"}
        foreach($existing in @($associations.DefaultAssociations.Association | Where-Object Identifier -eq $extension)) {
            [void]$associations.DefaultAssociations.RemoveChild($existing)
        }
        $node=$associations.CreateElement('Association')
        $node.SetAttribute('Identifier',$extension)
        $node.SetAttribute('ProgId',$progId)
        $node.SetAttribute('ApplicationName','VLC media player')
        [void]$associations.DefaultAssociations.AppendChild($node)
    }
    $output=Join-Path $base 'VLC-DefaultAssociations.xml'
    $associations.Save($output)
    & dism.exe /Online ("/Import-DefaultAppAssociations:$output") ("/LogPath:$base\Logs\DISM-Associations.log")
    if($LASTEXITCODE -ne 0){throw "Default associations import failed: $LASTEXITCODE"}
    Set-Content "$base\State\VLCDefaultsPrepared.txt" 'VLC installed and video defaults imported before first user logon.'
    }
} catch {
    $_ | Out-String | Set-Content "$base\Logs\VLC-Standardprogramme-Fehler.txt"
    Write-Warning $_.Exception.Message
} finally { Stop-Transcript }
# --- DarkCrystal Customizations: OEM, Telemetrie & Debloat ---
try {
    Write-Output "Configuring OEM Information..."
    $oemKey = 'Registry::HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\OEMInformation'
    if (!(Test-Path $oemKey)) { New-Item -Path $oemKey -Force | Out-Null }
    Set-ItemProperty -Path $oemKey -Name 'Manufacturer' -Value 'Crystal OS 11' -Force
    Set-ItemProperty -Path $oemKey -Name 'SupportPhone' -Value 'Kevin' -Force
    Set-ItemProperty -Path $oemKey -Name 'Model' -Value 'Crystal OS 11 Edition' -Force

    Write-Output "Disabling Telemetry and Web Search..."
    $dataCollection = 'Registry::HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\DataCollection'
    if (!(Test-Path $dataCollection)) { New-Item -Path $dataCollection -Force | Out-Null }
    Set-ItemProperty -Path $dataCollection -Name 'AllowTelemetry' -Value 0 -Type DWord -Force

    $searchKey = 'Registry::HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\Windows Search'
    if (!(Test-Path $searchKey)) { New-Item -Path $searchKey -Force | Out-Null }
    Set-ItemProperty -Path $searchKey -Name 'DisableWebSearch' -Value 1 -Type DWord -Force
    Set-ItemProperty -Path $searchKey -Name 'ConnectedSearchUseWeb' -Value 0 -Type DWord -Force
    Set-ItemProperty -Path $searchKey -Name 'AllowCortana' -Value 0 -Type DWord -Force

    Write-Output "Removing Bloatware..."
    & "$PSScriptRoot\Remove-Bloat.ps1"
    Set-Content "$base\State\TweaksApplied.txt" 'OEM information, telemetry, search and app removal applied.'
} catch {
    $_ | Out-String | Set-Content "$base\Logs\DarkCrystal-Tweaks-Fehler.txt"
    Write-Warning "Failed to apply DarkCrystal tweaks: $($_.Exception.Message)"
}

# Sign-in, restart and update screens of Windows: black and gold from the first start.
try{& "$PSScriptRoot\Set-SystemLook.ps1"}
catch{$_ | Out-String | Set-Content "$base\Logs\Anmeldebildschirm-Fehler.txt";Write-Warning $_.Exception.Message}

# Folder icons, diagnostic data and Edge start page for the whole PC.
try{& "$PSScriptRoot\Set-Extras.ps1" -Machine}
catch{$_ | Out-String | Set-Content "$base\Logs\Zusatz-Fehler.txt";Write-Warning $_.Exception.Message}

# Taskbar of new accounts: Windows would also pin the new Outlook, which was removed above, and leave an empty icon.
try{
    $layout="$env:ProgramData\CrystalOS\Taskleiste.xml"
    New-Item -ItemType Directory -Path (Split-Path $layout) -Force | Out-Null
    $xml='<?xml version="1.0" encoding="utf-8"?>
<LayoutModificationTemplate xmlns="http://schemas.microsoft.com/Start/2014/LayoutModification" xmlns:defaultlayout="http://schemas.microsoft.com/Start/2014/FullDefaultLayout" xmlns:start="http://schemas.microsoft.com/Start/2014/StartLayout" xmlns:taskbar="http://schemas.microsoft.com/Start/2014/TaskbarLayout" Version="1">
  <CustomTaskbarLayoutCollection PinListPlacement="Replace">
    <defaultlayout:TaskbarLayout>
      <taskbar:TaskbarPinList>
        <taskbar:DesktopApp DesktopApplicationID="Microsoft.Windows.Explorer"/>
        <taskbar:DesktopApp DesktopApplicationID="MSEdge"/>
        <taskbar:UWA AppUserModelID="Microsoft.WindowsStore_8wekyb3d8bbwe!App"/>
      </taskbar:TaskbarPinList>
    </defaultlayout:TaskbarLayout>
  </CustomTaskbarLayoutCollection>
</LayoutModificationTemplate>'
    [void][xml]$xml
    [IO.File]::WriteAllText($layout,$xml,(New-Object Text.UTF8Encoding $false))
    New-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer' -Name LayoutXMLPath -Value $layout -PropertyType String -Force | Out-Null
    # Windows loads its own list from the cloud and prefers it, with a placeholder for Outlook that installs it on a click.
    $cloud='HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent'
    if(!(Test-Path $cloud)){New-Item -Path $cloud -Force | Out-Null}
    New-ItemProperty -Path $cloud -Name DisableCloudOptimizedContent -Value 1 -PropertyType DWord -Force | Out-Null
    $shell="$env:SystemDrive\Users\Default\AppData\Local\Microsoft\Windows\Shell"
    New-Item -ItemType Directory -Path $shell -Force | Out-Null
    Copy-Item -LiteralPath $layout -Destination "$shell\LayoutModification.xml" -Force
}catch{$_ | Out-String | Set-Content "$base\Logs\Taskleiste-Fehler.txt";Write-Warning $_.Exception.Message}
# Hide the manufacturer logo and the loading circle while Windows starts. The setup already did this before the first restart;
# this repeats it in case that failed. Status texts stay visible.
$bootResult=& bcdedit.exe /set '{globalsettings}' custom:16000067 true | Out-String
$bootResult+=& bcdedit.exe /set '{globalsettings}' custom:16000069 true | Out-String
# Windows 11 25H2 Home ignores both; this one works.
$bootResult+=& bcdedit.exe /set '{bootloadersettings}' quietboot on | Out-String
$bootResult+=& bcdedit.exe /set '{current}' quietboot on | Out-String
if($LASTEXITCODE -eq 0){Set-Content "$base\State\BootLogoHidden.txt" $bootResult}
else{Set-Content "$base\Logs\Startlogo-Fehler.txt" $bootResult}

# A customization error must not make Windows Setup unusable; the first-logon
# installer reports the missing success marker and retains all installers.
exit 0

