$ErrorActionPreference='Stop'
$base=Split-Path $PSScriptRoot
New-Item -ItemType Directory -Path "$base\Logs","$base\State" -Force | Out-Null

# CrystalOS ring instead of the plain Windows texts. Pure decoration: a problem here must never stop the setup.
try{
    $stage="$base\CrystalStage.exe"
    # Usually CrystalBegin.exe has already started it.
    if(!(Get-Process CrystalBegin -ErrorAction SilentlyContinue)){Start-Process -FilePath $stage -ArgumentList '--show setup'}
    # Accounts of this PC may read the program folder, but only administrators may change it (it runs as SYSTEM).
    & icacls.exe $base /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-32-545:(OI)(CI)RX' /Q | Out-Null
    if($LASTEXITCODE -ne 0){throw 'Program folder could not be protected.'}
    Set-Content "$base\State\FirstStart.txt" 'Ring until the first logon'
    if(!(Get-Service CrystalStage -ErrorAction SilentlyContinue)){
        New-Service -Name CrystalStage -BinaryPathName ('"'+$stage+'" --service') -DisplayName 'CrystalOS Anzeige' -Description 'Zeigt den CrystalOS-Ring beim Neustart und bei Updates.' -StartupType Automatic | Out-Null
        # Early group: the ring should be there before the welcome page of Windows.
        & sc.exe config CrystalStage group= ProfSvc_Group | Out-Null
    }
    # Windows tells its services in this order that it shuts down, and installs updates in between. Being first keeps the ring on the screen all that time.
    $control='HKLM:\SYSTEM\CurrentControlSet\Control'
    $order=@((Get-ItemProperty $control).PreshutdownOrder | Where-Object {$_ -and $_ -ne 'CrystalStage'})
    Set-ItemProperty -Path $control -Name PreshutdownOrder -Value ([string[]](@('CrystalStage')+$order)) -Type MultiString
}catch{$_ | Out-String | Set-Content "$base\Logs\Anzeige-Fehler.txt"}

# Keep UAC enabled for Windows/app compatibility, but select the control-panel
# level "Never notify" before the first interactive logon.
$uac='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System'
# New-Item -Force would erase all existing values of the key, so create it only when missing.
if(!(Test-Path $uac)){New-Item -Path $uac -Force | Out-Null}
New-ItemProperty -Path $uac -Name EnableLUA -Value 1 -PropertyType DWord -Force | Out-Null
New-ItemProperty -Path $uac -Name ConsentPromptBehaviorAdmin -Value 0 -PropertyType DWord -Force | Out-Null
New-ItemProperty -Path $uac -Name PromptOnSecureDesktop -Value 0 -PropertyType DWord -Force | Out-Null

# Account, locale and privacy choices are already supplied by Autounattend.xml.
# These values prevent OOBE from reopening network/account/update pages.
$oobe='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\OOBE'
if(!(Test-Path $oobe)){New-Item -Path $oobe -Force | Out-Null}
foreach($name in 'BypassNRO','SkipMachineOOBE','SkipUserOOBE'){
    New-ItemProperty -Path $oobe -Name $name -Value 1 -PropertyType DWord -Force | Out-Null
}
$oobePolicy='HKLM:\SOFTWARE\Policies\Microsoft\Windows\OOBE'
if(!(Test-Path $oobePolicy)){New-Item -Path $oobePolicy -Force | Out-Null}
New-ItemProperty -Path $oobePolicy -Name DisablePrivacyExperience -Value 1 -PropertyType DWord -Force | Out-Null

# Skip the long Windows greeting at the first logon; the full-screen CrystalOS view follows right after it.
foreach($key in $uac,'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'){
    New-ItemProperty -Path $key -Name EnableFirstLogonAnimation -Value 0 -PropertyType DWord -Force | Out-Null
}

Set-Content "$base\State\SystemPrepared.txt" 'UAC: never notify; OOBE account, network, privacy and update pages suppressed.'
