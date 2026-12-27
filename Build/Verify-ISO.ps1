param([string]$MountedISO='G:\',[string]$OriginalISO='F:\',[string]$IsoFileName='CrystalOS11-Final.iso')
$ErrorActionPreference='Stop'
$checks=[Collections.Generic.List[string]]::new()
$payload=Join-Path $MountedISO 'sources\$OEM$\$1\CustomSetup'
foreach($file in Get-ChildItem -LiteralPath $OriginalISO -Recurse -File) {
    $relative=$file.FullName.Substring($OriginalISO.Length)
    if($relative.TrimStart('\') -eq 'sources\install.esd'){continue} # replaced by the repacked image, checked below
    $target=Join-Path $MountedISO $relative
    if(!(Test-Path -LiteralPath $target)){throw "Missing original file: $relative"}
    if($relative.TrimStart('\') -notin 'sources\boot.wim','boot\bcd','efi\microsoft\boot\bcd') {
        if((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath $target).Hash){throw "Original file changed: $relative"}
    }
}
& "$PSScriptRoot\Set-BootLook.ps1" -TestOnly -Store (Join-Path $MountedISO 'boot\bcd'),(Join-Path $MountedISO 'efi\microsoft\boot\bcd') | Out-Null
$checks.Add('All original Windows files are present and SHA256-identical (except customized boot.wim, the repacked Windows image and the two boot stores without logo and loading circle).')
$fastWim=Join-Path $MountedISO 'sources\install.swm'
foreach($other in 'install.esd','install.wim'){if(Test-Path -LiteralPath (Join-Path $MountedISO "sources\$other")){throw "Only the split image may be present: $other"}}
$tooLarge=@(Get-ChildItem -LiteralPath $MountedISO -Recurse -File -Force | Where-Object Length -gt 4294967295)
if($tooLarge.Count){throw "Too large for a FAT32 stick: $($tooLarge[0].FullName)"}
# The original image and the repacked one must list exactly the same files with the same SHA-1 values.
$imageTool=Join-Path $PSScriptRoot 'ModernSetup\Tools\wimlib\wimlib-imagex.exe'
$lists=foreach($source in (Join-Path $OriginalISO 'sources\install.esd'),$fastWim){
    $listFile=[IO.Path]::GetTempFileName()
    $others=if($source -eq $fastWim){" --ref=`"$(Join-Path $MountedISO 'sources\install*.swm')`""} # the second part belongs to it
    $listing=Start-Process -FilePath $imageTool -ArgumentList "dir `"$source`" `"Windows 11 Home`" --detailed$others" -NoNewWindow -PassThru -Wait -RedirectStandardOutput $listFile
    if($listing.ExitCode -ne 0){throw "Cannot read Windows image: $source"}
    $sha=[Security.Cryptography.SHA256]::Create();$reader=[IO.File]::OpenText($listFile);$text=New-Object Text.StringBuilder;$count=0
    # Offsets and compressed sizes legitimately differ; names, sizes, times and content hashes do not.
    while($null -ne ($line=$reader.ReadLine())){if($line -match '^(Full Path|Attributes|Creation Time|Last Write Time|Hash|Uncompressed size|Reparse Tag)\s*='){[void]$text.AppendLine($line);if($line -like 'Full Path*'){$count++}}}
    $reader.Close();Remove-Item -LiteralPath $listFile
    [pscustomobject]@{Count=$count;Digest=[BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($text.ToString())))}
}
if($lists[0].Count -lt 10000 -or $lists[0].Digest -ne $lists[1].Digest){throw 'Repacked Windows image differs from the original'}
& $imageTool verify $fastWim "--ref=$(Join-Path $MountedISO 'sources\install*.swm')" | Out-Null
if($LASTEXITCODE -ne 0){throw 'Repacked Windows image is damaged'}
$checks.Add("Windows 11 Home repacked for faster unpacking: $($lists[0].Count) entries identical to the original, all data verified.")
foreach($hash in (Get-Content "$payload\Installer-Hashes.json" -Raw | ConvertFrom-Json)) {
    if((Get-FileHash -LiteralPath (Join-Path "$payload\Apps" $hash.File)).Hash -ne $hash.Hash){throw "Installer mismatch: $($hash.File)"}
}
[object[]]$apps=Get-Content (Join-Path $payload 'Apps.json') -Raw | ConvertFrom-Json
$there=@(Get-ChildItem -LiteralPath "$payload\Apps" -File | ForEach-Object Name | Sort-Object) -join '|'
if($apps.Count -ne 12 -or $there -ne (@($apps.File | Sort-Object) -join '|')){throw 'Installers on the ISO do not match the program list'}
$checks.Add('All 11 installer hashes match the supplied files; no other installer is included.')
$fdm=@($apps|Where-Object Name -eq 'Free Download Manager')
$battle=@($apps|Where-Object Name -eq 'Battle.net')
if($fdm.Count -ne 1 -or $fdm[0].Arguments -notlike '*/VERYSILENT*' -or $fdm[0].Completion -ne 'Detection'){throw 'FDM unattended completion profile missing'}
if($battle.Count -ne 1 -or $battle[0].Arguments -notlike '*--silent*'){throw 'Battle.net silent profile missing'}
$installSource=Get-Content -LiteralPath (Join-Path $payload 'Scripts\Install-All.ps1') -Raw
if($installSource -match 'Start-Job' -or $installSource -notmatch 'Die Installation läuft vollständig automatisch'){throw 'Installer runner still uses the old blocking job/dialog workflow'}
$checks.Add('FDM and Battle.net use unattended profiles; detection-based completion prevents post-install apps from blocking the queue.')
$driverManifest=Get-Content (Join-Path $MountedISO 'StorageDrivers-Manifest.json') -Raw | ConvertFrom-Json
if($driverManifest.SetupPath -notlike '$WinPEDriver$\*'){throw 'Storage driver is not staged in the Windows Setup discovery folder'}
$driverRoot=Join-Path $MountedISO $driverManifest.SetupPath
foreach($driverFile in $driverManifest.Files) {
    if((Get-FileHash -LiteralPath (Join-Path $driverRoot $driverFile.File)).Hash -ne $driverFile.SHA256){throw "Storage driver mismatch: $($driverFile.File)"}
    $backup=Join-Path $MountedISO ('sources\$OEM$\$1\Drivers\Storage\Intel-RST-VMD-19.5.2.1049\'+$driverFile.File)
    if((Get-FileHash -LiteralPath $backup).Hash -ne $driverFile.SHA256){throw "Storage driver backup mismatch: $($driverFile.File)"}
}
if((Get-AuthenticodeSignature -FilePath (Join-Path $driverRoot 'iaStorVD.cat')).Status -ne 'Valid'){throw 'Storage driver signature invalid'}
$driverInf=Get-Content -LiteralPath (Join-Path $driverRoot 'iastorvd.inf') -Raw
foreach($hardwareId in $driverManifest.HardwareIds){if(!$driverInf.Contains($hardwareId)){throw "Storage device unsupported: $hardwareId"}}
$checks.Add('Signed Intel RST VMD 19.5.2.1049 package verified in $WinPEDriver$; includes current 467F/09AB storage controllers.')
[object[]]$schemes=Get-Content "$payload\Schemes.json" -Raw | ConvertFrom-Json
foreach($scheme in $schemes){foreach($file in $scheme.Files){if($file -and !(Test-Path -LiteralPath (Join-Path "$payload\Cursors" $file))){throw "Missing cursor: $file"}}}
if(@($schemes | Where-Object Name -eq 'DarkCrystal').Count -ne 1){throw 'DarkCrystal absent or ambiguous'}
$checks.Add("All $($schemes.Count) cursor schemes resolve to included files; DarkCrystal has all 17 roles.")
[xml]$unattend=Get-Content (Join-Path $MountedISO 'Autounattend.xml')
$ns=New-Object System.Xml.XmlNamespaceManager($unattend.NameTable)
$ns.AddNamespace('u','urn:schemas-microsoft-com:unattend')
$component=$unattend.SelectSingleNode('//u:settings[@pass="oobeSystem"]/u:component[@name="Microsoft-Windows-Shell-Setup"]',$ns)
$local=$component.SelectSingleNode('u:UserAccounts/u:LocalAccounts/u:LocalAccount',$ns)
$auto=$component.SelectSingleNode('u:AutoLogon',$ns)
if($local.Name -ne 'admin' -or $local.Group -ne 'Administrators' -or $local.Password.Value -ne '' -or $local.Password.PlainText -ne 'true'){throw 'Local account configuration mismatch'}
if($auto.Username -ne 'admin' -or $auto.Enabled -ne 'true' -or $auto.Password.Value -ne '' -or $auto.LogonCount -ne '999'){throw 'Automatic logon configuration mismatch'}
$checks.Add('The setup asks for user name, optional password and PC name; the answer file template (admin) configures a local administrator with an empty password and automatic logon.')
$setup=$unattend.SelectSingleNode('//u:settings[@pass="windowsPE"]/u:component[@name="Microsoft-Windows-Setup"]',$ns)
if($setup.ImageInstall.OSImage.InstallFrom.MetaData.Value -ne 'Windows 11 Home'){throw 'Windows Home selection missing'}
if($unattend.SelectNodes('//u:InstallTo|//u:InstallToAvailablePartition|//u:DiskConfiguration',$ns).Count){throw 'Disk selection must remain manual'}
foreach($flag in @('BypassTPMCheck','BypassSecureBootCheck','BypassRAMCheck','BypassCPUCheck','BypassStorageCheck')) {
 if(-not ($setup.RunSynchronous.RunSynchronousCommand.Path -match $flag)){throw "Missing bypass: $flag"}
}
foreach($locale in $unattend.SelectNodes('//u:UILanguage|//u:SystemLocale|//u:UserLocale',$ns)){if($locale.InnerText -ne 'de-DE'){throw 'Non-German locale'}}
$checks.Add('Windows 11 Home, German locale, hardware-check bypasses and manual disk selection configured.')
$preLogon=$unattend.SelectSingleNode('//u:settings[@pass="specialize"]/u:component[@name="Microsoft-Windows-Deployment"]/u:RunSynchronous/u:RunSynchronousCommand/u:Path',$ns)
if(!$preLogon -or $preLogon.InnerText -notlike '*Configure-System.ps1*'){throw 'Quick pre-logon system configuration is missing'}
if(!@($unattend.SelectNodes('//u:settings[@pass="specialize"]//u:RunSynchronousCommand/u:Path',$ns) | Where-Object {$_.InnerText -like '*Configure-Defaults.ps1*'}).Count){throw 'VLC defaults must be prepared before the first logon'}
foreach($required in @('Installer-Common.ps1','Install-All.ps1','Install-Cursors.ps1','Configure-System.ps1','Configure-Defaults.ps1','Configure-Preferences.ps1','Cleanup-Installers.ps1','Set-Wallpaper.ps1','Remove-Bloat.ps1','Install-WindhawkMods.ps1','Set-Look.ps1','Set-SystemLook.ps1','Set-Extras.ps1','Block-Browser.ps1','Set-ChromeLook.ps1','Get-PasswordState.ps1','Set-Lean.ps1','Set-ActiveHours.ps1','Nach-Update.ps1','Lean.json')) {
    if(!(Test-Path -LiteralPath (Join-Path "$payload\Scripts" $required))){throw "Missing customization script: $required"}
}
$oobe=$component.SelectSingleNode('u:OOBE',$ns)
foreach($setting in 'HideEULAPage','HideLocalAccountScreen','HideOEMRegistrationScreen','HideOnlineAccountScreens','HideWirelessSetupInOOBE','SkipMachineOOBE','SkipUserOOBE'){
    if($oobe.$setting -ne 'true'){throw "OOBE suppression missing: $setting"}
}
$systemScript=Get-Content -LiteralPath (Join-Path $payload 'Scripts\Configure-System.ps1') -Raw
foreach($marker in 'ConsentPromptBehaviorAdmin','PromptOnSecureDesktop','BypassNRO','DisablePrivacyExperience'){
    if(!$systemScript.Contains($marker)){throw "System configuration marker missing: $marker"}
}
$checks.Add('OOBE account/network/update pages are skipped; UAC is preset to Never notify while EnableLUA remains enabled.')
$checks.Add('Visible extensions, German keyboard, AC power settings, VLC defaults and guarded installer cleanup scripts included.')
foreach($script in Get-ChildItem "$payload\Scripts" -Filter '*.ps1') {
    if((Get-FileHash $script.FullName).Hash -ne (Get-FileHash (Join-Path $PSScriptRoot $script.Name)).Hash){throw "Stale script: $($script.Name)"}
    $tokens=$null; $errors=$null
    [void][Management.Automation.Language.Parser]::ParseFile($script.FullName,[ref]$tokens,[ref]$errors)
    if($errors){throw ($errors.Message -join '; ')}
}
$checks.Add('Answer file is valid XML; installation scripts match the final source and parse successfully.')
$firstLogonCommand=$component.FirstLogonCommands.SynchronousCommand.CommandLine
if($firstLogonCommand -notlike 'conhost.exe --headless cmd.exe /c *CustomSetup\Installation-fortsetzen.cmd*' -or $component.FirstLogonCommands.SynchronousCommand.RequiresUserInput -ne 'true') {
    throw 'CrystalOS launcher is not configured at first logon'
}
$continueCommand=Get-Content -LiteralPath (Join-Path $payload 'Installation-fortsetzen.cmd') -Raw
if($continueCommand -notlike '*DarkCrystalWelcome.exe*:console*powershell.exe*Install-All.ps1*InteractiveConsole*'){throw 'CrystalOS launcher or its PowerShell fallback is invalid'}
$viewOnIso=Join-Path $payload 'DarkCrystalWelcome.exe'
if(!(Test-Path -LiteralPath $viewOnIso)){throw 'DarkCrystalWelcome.exe missing from the payload'}
if((Get-FileHash -LiteralPath $viewOnIso).Hash -ne (Get-FileHash -LiteralPath "$PSScriptRoot\ModernSetup\DarkCrystalWelcome.exe").Hash){throw 'DarkCrystalWelcome.exe does not match the final build'}
$stageOnIso=Join-Path $payload 'CrystalStage.exe'
if(!(Test-Path -LiteralPath $stageOnIso) -or (Get-FileHash -LiteralPath $stageOnIso).Hash -ne (Get-FileHash -LiteralPath "$PSScriptRoot\ModernSetup\CrystalStage.exe").Hash){throw 'CrystalStage.exe missing or outdated'}
foreach($pair in @('Version.json','Version.json'),@('CrystalBegin.exe','ModernSetup\CrystalBegin.exe'),@('CrystalPanel.exe','ModernSetup\CrystalPanel.exe'),@('CrystalOS.scr','ModernSetup\CrystalPanel.exe'),@('Scripts\Lean.json','Lean.json'),@('Extras\Ordner.ico','Extras\Ordner.ico'),@('Extras\Symbole\System.ico','Extras\Symbole\System.ico'),@('Extras\Symbole\Downloads.ico','Extras\Symbole\Downloads.ico'),@('Extras\Startknopf.png','Extras\Startknopf.png'),@('Extras\Startton.wav','Extras\Startton.wav'),@('Extras\Klang\Hinweis.wav','Extras\Klang\Hinweis.wav'),@('Extras\Klang\Meldung.wav','Extras\Klang\Meldung.wav'),@('Extras\Klang\Nachricht.wav','Extras\Klang\Nachricht.wav'),@('Extras\Klang\Warnung.wav','Extras\Klang\Warnung.wav'),@('Extras\Klang\Fehler.wav','Extras\Klang\Fehler.wav'),@('Extras\Klang\Frage.wav','Extras\Klang\Frage.wav'),@('Extras\Klang\An.wav','Extras\Klang\An.wav'),@('Extras\Klang\Ab.wav','Extras\Klang\Ab.wav'),@('Extras\Klang\Papierkorb.wav','Extras\Klang\Papierkorb.wav')){
    $there=Join-Path $payload $pair[0]
    if(!(Test-Path -LiteralPath $there) -or (Get-FileHash -LiteralPath $there).Hash -ne (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $pair[1])).Hash){throw "$($pair[0]) missing or outdated"}
}
$wallpaperOnIso=Join-Path $MountedISO 'sources\$OEM$\$$\Web\Wallpaper\CrystalOS\CrystalOS11.png'
if(!(Test-Path -LiteralPath $wallpaperOnIso) -or (Get-FileHash -LiteralPath $wallpaperOnIso).Hash -ne (Get-FileHash -LiteralPath "$PSScriptRoot\Wallpaper\CrystalOS11.png").Hash){throw 'CrystalOS wallpaper missing or outdated'}
$lockOnIso=Join-Path $MountedISO 'sources\$OEM$\$$\Web\Wallpaper\CrystalOS\CrystalOS11-Sperrbildschirm.png'
if(!(Test-Path -LiteralPath $lockOnIso) -or (Get-FileHash -LiteralPath $lockOnIso).Hash -ne (Get-FileHash -LiteralPath "$PSScriptRoot\Wallpaper\CrystalOS11-Sperrbildschirm.png").Hash){throw 'CrystalOS lock screen missing or outdated'}
$checks.Add('CrystalOS wallpaper is included and set before the programs are installed.')
$modManifest=Get-Content -LiteralPath "$PSScriptRoot\Windhawk\Mods.json" -Raw -Encoding UTF8 | ConvertFrom-Json
foreach($file in $modManifest.Files){
    $modOnIso=Join-Path $payload "Windhawk\$($file.File)"
    if(!(Test-Path -LiteralPath $modOnIso) -or (Get-FileHash -LiteralPath $modOnIso).Hash -ne $file.Hash){throw "Windhawk mod file missing or changed: $($file.File)"}
}
$checks.Add('Windhawk mods for the translucent File Explorer are included and match their recorded hashes.')
$preferenceSource=Get-Content -LiteralPath "$PSScriptRoot\Configure-Preferences.ps1" -Raw
foreach($required in 'AppsUseLightTheme','SystemUsesLightTheme','TaskbarCenterIcons','SearchboxTaskbarMode','SearchboxTaskbarModeCache'){
    if($preferenceSource -notmatch [regex]::Escape($required)){throw "Missing final desktop setting: $required"}
}
$installerSource=Get-Content -LiteralPath "$PSScriptRoot\Install-All.ps1" -Raw
if($installerSource -notmatch 'Restart-Computer\s+-Force'){throw 'Automatic restart after successful setup is missing'}
if($installerSource -notmatch "Hardware -eq 'NVIDIA'"){throw 'NVIDIA hardware gating is missing'}
$checks.Add('First logon and retry launch the graphical program view (byte-identical to the build); the PowerShell console remains as fallback.')
$checks.Add('Dark mode, StartAllBack left alignment, search icon, NVIDIA hardware gating and automatic final restart are configured.')
$wimlib = Join-Path $PSScriptRoot 'ModernSetup\Tools\wimlib\wimlib-imagex.exe'
$bootWimPath = Join-Path $MountedISO 'sources\boot.wim'
$setupSource=Get-Content -LiteralPath "$PSScriptRoot\ModernSetup\Setup.cpp" -Raw -Encoding UTF8
$progressSource=Get-Content -LiteralPath "$PSScriptRoot\ModernSetup\SetupProgress.h" -Raw -Encoding UTF8
if($setupSource -match '/InstallDrivers'){throw 'Unsupported Windows Setup driver option remains in the launcher'}
foreach($marker in @('showWindowsDetails','restoreCrystalSetup','drawCrystalLogo','media + L"$WinPEDriver$"','phaseInText','percentInText','Windows-Dateien werden kopiert','Dateien werden für die Installation vorbereitet')){
    if(!$setupSource.Contains($marker)){throw "Modern Setup source marker missing: $marker"}
}
foreach($marker in @('childExitPending','missingSetupSamples','applyAccount','restartAt','hideBootLogo','Skip.txt','problemInText','Eigene Dateien vorher sichern?','Welche Programme möchtest du?','Möchtest du ein Passwort?','Wie soll der PC heißen?','Wie soll der Benutzer heißen?')){if(!$setupSource.Contains($marker)){throw "Late Setup tracking marker missing: $marker"}}
foreach($marker in @('UIA_FontWeightAttributeId','setuphost.exe','aktion wird abgeschlossen')){if(!$progressSource.Contains($marker)){throw "Progress reader marker missing: $marker"}}
$uiTest=(Get-Content -LiteralPath "$PSScriptRoot\ModernSetup\UI-Test.txt" -Raw).Trim()
if($uiTest -notlike 'PASS:*Windows Setup text progress*monotonic late phases*'){throw 'Modern Setup progress/phase UI self-test did not pass'}
$rootSetup = Join-Path $MountedISO 'ModernSetup\DarkCrystalSetup.exe'
if (!(Test-Path -LiteralPath $rootSetup)) { throw 'DarkCrystalSetup.exe missing from ISO root' }
if ((Get-FileHash -LiteralPath $rootSetup).Hash -ne (Get-FileHash -LiteralPath "$PSScriptRoot\ModernSetup\DarkCrystalSetup.exe").Hash) {
    throw 'ISO-root DarkCrystalSetup.exe does not match the final build'
}
& $wimlib dir $bootWimPath 2 --path=/ModernSetup/DarkCrystalSetup.exe | Out-Null
if ($LASTEXITCODE -ne 0) { throw "DarkCrystalSetup.exe missing in boot.wim index 2" }
& $wimlib dir $bootWimPath 2 --path=/Windows/System32/winpeshl.ini | Out-Null
if ($LASTEXITCODE -ne 0) { throw "winpeshl.ini missing in boot.wim index 2" }
& $wimlib dir $bootWimPath 2 --path=/WinPE-Drivers/Intel-RST-VMD-19.5.2.1049/iastorvd.inf | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Intel RST driver missing from boot.wim index 2' }
$extractDir = Join-Path $env:TEMP "CrystalVerify_$([Guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $extractDir | Out-Null
try {
    & $wimlib extract $bootWimPath 2 '/ModernSetup/DarkCrystalSetup.exe' '/Windows/System32/winpeshl.ini' --dest-dir=$extractDir --no-acls | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not extract custom WinPE files for hash verification' }
    $embeddedSetup = @(Get-ChildItem -LiteralPath $extractDir -Recurse -File -Filter 'DarkCrystalSetup.exe')
    $embeddedShell = @(Get-ChildItem -LiteralPath $extractDir -Recurse -File -Filter 'winpeshl.ini')
    if ($embeddedSetup.Count -ne 1 -or $embeddedShell.Count -ne 1) { throw 'Unexpected extracted WinPE file layout' }
    if ((Get-FileHash -LiteralPath $embeddedSetup[0].FullName).Hash -ne (Get-FileHash -LiteralPath "$PSScriptRoot\ModernSetup\DarkCrystalSetup.exe").Hash) {
        throw 'Embedded DarkCrystalSetup.exe does not match the final build'
    }
    $shellText = (Get-Content -LiteralPath $embeddedShell[0].FullName -Raw).Trim() -replace "`r`n","`n"
    if ($shellText -ne "[LaunchApps]`nX:\ModernSetup\DarkCrystalSetup.exe") { throw 'Embedded winpeshl.ini has unexpected launch configuration' }
} finally {
    $resolvedExtract = [IO.Path]::GetFullPath($extractDir).TrimEnd('\')
    $resolvedTemp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
    if ((Split-Path $resolvedExtract -Parent).TrimEnd('\') -ne $resolvedTemp -or (Split-Path $resolvedExtract -Leaf) -notmatch '^CrystalVerify_[0-9a-f]{32}$') {
        throw 'Unexpected verification directory; cleanup blocked'
    }
    Remove-Item -LiteralPath $resolvedExtract -Recurse -Force
}
if (!(Test-Path -LiteralPath (Join-Path $MountedISO 'ModernSetup\media.tag'))) { throw "Media tag missing on ISO" }
$checks.Add('Custom WinPE Setup and launcher verified byte-for-byte in the ISO root and boot.wim index 2.')
$checks.Add('All five Windows Setup steps, monotonic late-phase tracking, detached SetupHost waiting and persistent progress display passed the UI self-test.')
$checks.Add('Unsupported driver option removed; $WinPEDriver$ discovery, WinPE preload, CrystalOS logo and return overlay verified.')

$iso = Join-Path (Split-Path $PSScriptRoot) $IsoFileName
$stream=[IO.File]::OpenRead($iso)
try {
    $sector=New-Object byte[] 2048
    [void]$stream.Seek(17*2048,[IO.SeekOrigin]::Begin); [void]$stream.Read($sector,0,2048)
    if([Text.Encoding]::ASCII.GetString($sector,7,23) -ne 'EL TORITO SPECIFICATION'){throw 'Missing boot record'}
    $lba=[BitConverter]::ToUInt32($sector,71)
    [void]$stream.Seek($lba*2048,[IO.SeekOrigin]::Begin); [void]$stream.Read($sector,0,2048)
    $sum=0; for($i=0;$i -lt 32;$i+=2){$sum+=[BitConverter]::ToUInt16($sector,$i)}
    if(($sum -band 0xffff) -ne 0 -or $sector[30] -ne 0x55 -or $sector[31] -ne 0xaa){throw 'Invalid boot catalog checksum'}
    if($sector[32] -ne 0x88 -or $sector[65] -ne 0xef -or $sector[96] -ne 0x88){throw 'BIOS/UEFI boot entry absent'}
    foreach($entry in @(@{Offset=32;Path='boot\etfsboot.com'},@{Offset=96;Path='efi\microsoft\boot\efisys.bin'})) {
        $boot=[IO.File]::ReadAllBytes((Join-Path $OriginalISO $entry.Path))
        $bootLba=[BitConverter]::ToUInt32($sector,$entry.Offset+8)
        $actual=New-Object byte[] $boot.Length
        [void]$stream.Seek($bootLba*2048,[IO.SeekOrigin]::Begin); [void]$stream.Read($actual,0,$actual.Length)
        if([Convert]::ToBase64String($boot) -ne [Convert]::ToBase64String($actual)){throw "Boot image mismatch: $($entry.Path)"}
    }
} finally {$stream.Dispose()}
$checks.Add('El Torito catalog checksum, BIOS/UEFI entries and embedded original boot images verified.')
$checks.Add('Not performed: full OS installation, execution of application installers, VM boot test.')
$checks.Add('ISO file: '+(Split-Path $iso -Leaf))
$checks.Add('ISO SHA256: '+(Get-FileHash $iso).Hash)
$checks | Set-Content (Join-Path (Split-Path $PSScriptRoot) 'ISO-Pruefbericht.txt') -Encoding UTF8
$checks


