# Safe regression tests; Windows settings, installers and registry are never invoked.
$ErrorActionPreference='Stop'
$suite=Join-Path $PSScriptRoot ('InstallerTests\'+[guid]::NewGuid().ToString('N'))
$payload=Join-Path $PSScriptRoot 'Media\sources\$OEM$\$1\CustomSetup'
[object[]]$schemes=Get-Content "$payload\Schemes.json" -Raw -Encoding UTF8 | ConvertFrom-Json
if($schemes.Count -ne 72){throw 'Cursor JSON was not expanded correctly'}
$dark=@($schemes | Where-Object Name -eq DarkCrystal)
if($dark.Count -ne 1 -or $dark[0].Files.Count -ne 17){throw 'DarkCrystal selection failed'}
foreach($file in $dark[0].Files){if(!(Test-Path -LiteralPath (Join-Path "$payload\Cursors" $file))){throw "Missing cursor $file"}}
[object[]]$apps=Get-Content "$PSScriptRoot\Apps.json" -Raw | ConvertFrom-Json
if($apps.Count -ne 11){throw 'Application JSON was not expanded correctly'}
$base=Join-Path $suite 'Step\CustomSetup'
New-Item -ItemType Directory -Path "$base\State","$base\Logs" -Force | Out-Null
. "$PSScriptRoot\Installer-Common.ps1"
$failed=Invoke-SetupStep 'Test failure' {throw 'simulated optional failure'}
if($failed){throw 'Failure was swallowed'}
$ok=Invoke-SetupStep 'Next step' {'ignored output'}
if($ok -ne $true){throw 'Next step was blocked'}
$status=Get-Content "$base\State\Progress.json" -Raw -Encoding UTF8 | ConvertFrom-Json
if($status.Title -ne 'Next step'){throw 'Status was not updated'}

# Programs that run at the same time stand directly below each other; settings keep their places.
$SetupApps=@('Farben:Installed:Setting','D:Running:App','G:Running:App','V:Installed:App','F:Running:App','S:Waiting:App','Ende:Waiting:Setting' | ForEach-Object {$x=$_ -split ':';[pscustomobject]@{Name=$x[0];State=$x[1];Kind=$x[2]}})
Sort-SetupApps;if(($SetupApps.Name -join ',') -ne 'Farben,V,D,G,F,S,Ende'){throw "Wrong live order: $($SetupApps.Name -join ',')"}
$SetupApps[3].State='Installed';Sort-SetupApps;if(($SetupApps.Name -join ',') -ne 'Farben,V,G,D,F,S,Ende'){throw "Finished program is not above the running ones: $($SetupApps.Name -join ',')"}
$SetupApps=@()

# A log file that is open in an editor must not stop the setup.
$held=[IO.File]::Open("$base\Logs\Ablauf.log",'Open','Read','None')
try{Write-SetupStatus 'Held log' 'still running'}finally{$held.Dispose()}
if((Get-Content "$base\State\Progress.json" -Raw -Encoding UTF8 | ConvertFrom-Json).Title -ne 'Held log'){throw 'An open log file stopped the setup'}

# Exercise the real worker's control flow with system commands replaced by local mocks.
foreach($scenario in @('Success','CursorFailure','Interrupted','AfterReboot','LegacyMarker','Install','Skip','SkipRunning','Parallel','DamagedMarker','DamagedNow','ErrorClosed','ErrorOpen')){
    $fixture=Join-Path $suite "$scenario\CustomSetup"
    New-Item -ItemType Directory -Path "$fixture\Scripts","$fixture\State","$fixture\Logs" -Force | Out-Null
    # One scenario runs without the graphical view to cover the console fallback.
    if($scenario -ne 'CursorFailure'){Set-Content "$fixture\DarkCrystalWelcome.exe" 'launcher fixture'}
    Copy-Item "$PSScriptRoot\Installer-Common.ps1" "$fixture\Scripts"
    @([pscustomobject]@{Name='FakeApp';File='fake.exe';Detect='^FakeApp$';Online=$false;Arguments='/S';ErrorLog="$fixture\Logs\maker-*.log";ErrorText='STATE_ERROR'},[pscustomobject]@{Name='Zweites';File='zwei.exe';Detect='^Zweites$';Online=$false;Arguments='/S';Order=1;Msi=$true},[pscustomobject]@{Name='Drittes';File='drei.exe';Detect='^Drittes$';Online=$false;Arguments='/S';Order=2;Msi=$true} | Select-Object -First $(if($scenario -eq 'Parallel'){3}else{1})) | ConvertTo-Json | Set-Content "$fixture\Apps.json"
    '[]' | Set-Content "$fixture\Installer-Hashes.json"
    if($scenario -like 'Error*'){Set-Content "$fixture\Logs\Err.txt" $scenario}
    if($scenario -in 'Install','Skip','SkipRunning','Parallel','ErrorClosed','ErrorOpen'){
        # The program has no list of processes to close, like most entries of Apps.json.
        New-Item -ItemType Directory -Path "$fixture\Apps" -Force | Out-Null
        Set-Content "$fixture\Apps\fake.exe" 'installer fixture'
        Set-Content "$fixture\Apps\zwei.exe" 'second';Set-Content "$fixture\Apps\drei.exe" 'third'
        ConvertTo-Json @('fake.exe','zwei.exe','drei.exe' | ForEach-Object {@{File=$_;Hash=(Get-FileHash "$fixture\Apps\$_").Hash}}) | Set-Content "$fixture\Installer-Hashes.json"
    }
    if($scenario -eq 'Skip'){Set-Content "$fixture\State\Skip.txt" 'FakeApp','Farben' -Encoding UTF8}
    if($scenario -eq 'SkipRunning'){Set-Content "$fixture\Logs\Hang.txt" 'yes'}
    "Set-Content `"`$base\Logs\Look.txt`" (`$args -join ' ')" | Set-Content "$fixture\Scripts\Set-Look.ps1"
    if($scenario -in 'Interrupted','AfterReboot','LegacyMarker'){
        $stamp=([datetime]'2026-09-24T08:00:00Z').ToUniversalTime().Ticks.ToString()
        if($scenario -eq 'AfterReboot'){$stamp='old-boot'}
        if($scenario -eq 'LegacyMarker'){$stamp=$null}
        @{BootStamp=$stamp;Name='Fake installer'} | ConvertTo-Json | Set-Content "$fixture\State\ActiveInstaller.json"
    }
    if($scenario -like 'Damaged*'){
        # Zeros as after a power failure, once from an earlier start and once from the current one.
        [IO.File]::WriteAllBytes("$fixture\State\ActiveInstaller.json",(New-Object byte[] 140))
        if($scenario -eq 'DamagedMarker'){(Get-Item "$fixture\State\ActiveInstaller.json").LastWriteTimeUtc=[datetime]'2026-09-23T08:00:00Z'}
    }
    'already prepared' | Set-Content "$fixture\State\VLCDefaultsPrepared.txt"
    'already applied' | Set-Content "$fixture\State\TweaksApplied.txt"
    "'preferences mocked'" | Set-Content "$fixture\Scripts\Configure-Preferences.ps1"
    "'$(if($scenario -eq 'AfterReboot'){'Set'}else{'Blank'})'" | Set-Content "$fixture\Scripts\Get-PasswordState.ps1"
    "Add-Content `"`$base\Logs\Browser.txt`" (`"X`$args`")" | Set-Content "$fixture\Scripts\Block-Browser.ps1"
    "'mods mocked'" | Set-Content "$fixture\Scripts\Install-WindhawkMods.ps1"
    "Set-Content `"`$base\Logs\Wallpaper.txt`" 'yes'" | Set-Content "$fixture\Scripts\Set-Wallpaper.ps1"
    if($scenario -eq 'CursorFailure'){"throw 'simulated cursor failure'" | Set-Content "$fixture\Scripts\Install-Cursors.ps1"}else{"'cursors mocked'" | Set-Content "$fixture\Scripts\Install-Cursors.ps1"}
    "Set-Content `"`$base\Logs\CleanupCalled.txt`" 'yes'" | Set-Content "$fixture\Scripts\Cleanup-Installers.ps1"
    $source=Get-Content "$PSScriptRoot\Install-All.ps1" -Raw
    # Explicitly bypass only the privilege check in the isolated test copy.
    $source=$source.Replace('if(!$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator))','if($false)')
    $source=$source.Replace("Copy-Item `"`$base\Logs\Ergebnis.csv`" (Join-Path ([Environment]::GetFolderPath('Desktop')) 'Programminstallation-Ergebnis.csv') -Force -ErrorAction SilentlyContinue",'# desktop copy disabled in test')
    $mock=@'
function Get-CimInstance { [pscustomobject]@{LastBootUpTime=([datetime]'2026-09-24T08:00:00Z')} }
function icacls.exe { $global:LASTEXITCODE=0 }
function New-ScheduledTaskAction { param($Execute,$Argument,$WorkingDirectory) Set-Content "$base\Logs\TaskAction.txt" $Execute; [pscustomobject]@{} }
function New-ScheduledTaskTrigger { [pscustomobject]@{} }
function New-ScheduledTaskPrincipal { [pscustomobject]@{} }
function New-ScheduledTaskSettingsSet { [pscustomobject]@{} }
function Register-ScheduledTask { }
function Unregister-ScheduledTask { Set-Content "$base\Logs\TaskRemoved.txt" 'yes' }
function Get-LocalUser { [pscustomobject]@{Name='Jemand';SID=[Security.Principal.SecurityIdentifier]'S-1-5-21-1-2-3-1001'}; [pscustomobject]@{Name='Max Muster';SID=[Security.Principal.WindowsIdentity]::GetCurrent().User} }
function Set-LocalUser { }
function New-ItemProperty { param($Path,$Name,$Value,$PropertyType,[switch]$Force) if($Name -eq 'DefaultUserName'){Set-Content "$base\Logs\LogonName.txt" $Value};if($Name -in 'AutoAdminLogon','DefaultPassword'){Add-Content "$base\Logs\Logon.txt" "$Name=$Value"} }
function Remove-ItemProperty { param($Path,$Name) if($Name -eq 'DefaultPassword'){Add-Content "$base\Logs\Logon.txt" 'removed'} }
function Get-ItemProperty { if(!(Test-Path "$base\Apps\fake.exe")){return [pscustomobject]@{DisplayName='FakeApp'}};if(Test-Path "$base\Logs\Hang.txt"){return};$s=@(Get-Content "$base\Logs\Started.txt" -ErrorAction SilentlyContinue);if(@($s -eq 'fake.exe').Count -gt [int](Test-Path "$base\Logs\Err.txt")){[pscustomobject]@{DisplayName='FakeApp'}};if($s -contains 'zwei.exe'){[pscustomobject]@{DisplayName='Zweites'}};if(@($s -eq 'drei.exe').Count -gt 1){[pscustomobject]@{DisplayName='Drittes'}} }
function Start-Process { param($FilePath,$ArgumentList,[switch]$PassThru) $n=Split-Path $FilePath -Leaf; Add-Content "$base\Logs\Started.txt" $n; $p=[pscustomobject]@{HasExited=!(Test-Path "$base\Logs\Hang.txt");ExitCode=$(if($n -eq 'drei.exe' -and @(@(Get-Content "$base\Logs\Started.txt") -eq $n).Count -eq 1){1618}else{0});Id=0;Handle=0}; if(Test-Path "$base\Logs\Err.txt"){$k=@(@(Get-Content "$base\Logs\Started.txt") -eq $n).Count;Set-Content "$base\Logs\maker-$k.log" $(if($k -eq 1){'x STATE_ERROR'}else{'fine'});$p.HasExited=$k -gt 1 -or (Get-Content "$base\Logs\Err.txt") -eq 'ErrorClosed'}elseif(!$p.HasExited){Set-Content "$base\State\Skip.txt" 'FakeApp' -Encoding UTF8}; $p | Add-Member ScriptMethod Dispose {}; $p | Add-Member ScriptMethod WaitForExit {$true}; $p }
function taskkill.exe { Set-Content "$base\Logs\Killed.txt" "$args" }
function Start-Sleep { }
function Restart-Computer { Set-Content "$base\Logs\RestartCalled.txt" 'yes' }
'@
    ($mock+"`r`n"+$source) | Set-Content "$fixture\Scripts\Install-All.ps1" -Encoding UTF8
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$fixture\Scripts\Install-All.ps1"
    $code=$LASTEXITCODE
    $result=Get-Content "$fixture\State\Progress.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $taskTarget=Split-Path (Get-Content "$fixture\Logs\TaskAction.txt") -Leaf
    if($taskTarget -ne $(if($scenario -eq 'CursorFailure'){'powershell.exe'}else{'DarkCrystalWelcome.exe'})){throw "Retry task starts the wrong program: $taskTarget"}
    # The graphical view reads one entry per program from the same status file.
    [object[]]$entries=@($result.Apps)
    if($scenario -in 'Interrupted','LegacyMarker','DamagedNow'){if($entries.Count){throw 'Program list must stay empty before the programs start'}}
    else{
        if($scenario -eq 'Parallel'){if(@($entries | Where-Object State -ne 'Installed').Count -or $entries.Count -ne 6 -or $entries[0].Name -ne 'Farben' -or $entries[5].Name -ne 'Taskleiste und Explorer'){throw "Parallel run is wrong: $($entries | ConvertTo-Json -Compress)"}}
        elseif(($entries.Name -join ',') -ne 'Farben,Mauszeiger,FakeApp,Taskleiste und Explorer'){throw "Wrong order: $($entries.Name -join ',')"}
        if($scenario -ne 'Parallel' -and ($entries.State -join ',') -ne $(if($scenario -eq 'CursorFailure'){'Installed,Failed,Installed,Installed'}elseif($scenario -like 'Skip*'){'Installed,Installed,Skipped,Installed'}else{'Installed,Installed,Installed,Installed'})){throw "Wrong states: $($entries | ConvertTo-Json -Compress)"}
        if($result.Completed -ne $entries.Count -or $result.Total -ne $entries.Count -or (Get-Content "$fixture\Logs\Look.txt") -ne '-ColoursOnly'){throw 'Progress or colour step is wrong'}
    }
    if(@(Get-Content "$fixture\Logs\Browser.txt")[-1] -ne 'X-Allow'){throw 'Edge must be released after every run'}
    if($scenario -eq 'Skip' -and (Test-Path "$fixture\Logs\Started.txt")){throw 'A skipped program was started'}
    if($scenario -eq 'SkipRunning' -and (Get-Content "$fixture\Logs\Killed.txt") -ne '/PID 0 /T /F'){throw 'The running installer was not ended'}
    if($scenario -like 'Error*' -and (@(Get-Content "$fixture\Logs\Started.txt").Count -ne 2 -or (Import-Csv "$fixture\Logs\Ergebnis.csv").Status -ne 'Installed' -or (Test-Path "$fixture\Logs\Killed.txt") -ne ($scenario -eq 'ErrorOpen'))){throw 'An installer that stops with an error in its own log must be started a second time'}
    if($scenario -eq 'Install' -and (Import-Csv "$fixture\Logs\Ergebnis.csv").Status -ne 'Installed'){throw 'A program without CloseProcesses must count as installed'}
    if(($scenario -in 'Success','AfterReboot','CursorFailure') -and !(Test-Path "$fixture\Logs\Wallpaper.txt")){throw 'Wallpaper step did not run'}
    if(($scenario -in 'Success','AfterReboot','CursorFailure') -and (Get-Content "$fixture\Logs\LogonName.txt") -ne 'Max Muster'){throw 'Automatic logon does not use the chosen account name'}
    if($scenario -in 'Success','AfterReboot'){
        $logon=(Get-Content "$fixture\Logs\Logon.txt") -join ','
        if($logon -ne $(if($scenario -eq 'AfterReboot'){'removed,AutoAdminLogon=0'}else{'AutoAdminLogon=1,DefaultPassword='})){throw "Wrong sign-in settings: $logon"}
    }
    if($scenario -eq 'Parallel' -and ((@(Get-Content "$fixture\Logs\Started.txt") | Sort-Object) -join ',') -ne 'drei.exe,drei.exe,fake.exe,zwei.exe'){throw 'Every program must start once, and a blocked Windows Installer package a second time'}
    if($scenario -eq 'Parallel' -and ((Test-Path "$fixture\State\ActiveInstaller.json") -or @(Import-Csv "$fixture\Logs\Ergebnis.csv" | Where-Object Status -eq 'Installed').Count -ne 3)){throw 'The parallel run must confirm all programs and leave no marker'}
    if($scenario -in 'Success','AfterReboot','Install','Skip','SkipRunning','Parallel','DamagedMarker','ErrorClosed','ErrorOpen'){
        if($code -ne 0 -or $result.Phase -ne 'Complete' -or !(Test-Path "$fixture\Logs\CleanupCalled.txt") -or !(Test-Path "$fixture\Logs\TaskRemoved.txt") -or !(Test-Path "$fixture\Logs\RestartCalled.txt")){throw "Success workflow failed: $($result | ConvertTo-Json -Compress)"}
    }elseif($scenario -in 'Interrupted','LegacyMarker','DamagedNow'){
        if($code -ne 1 -or $result.Phase -ne 'Error' -or (Test-Path "$fixture\Logs\Ergebnis.csv")){throw 'Interrupted run must not start another installer'}
        $active=Get-Content "$fixture\State\ActiveInstaller.json" -Raw | ConvertFrom-Json
        if(!$active.BootStamp){throw 'Legacy marker needs a reboot stamp'}
    }else{
        if($code -ne 2 -or $result.Phase -ne 'Attention' -or (Test-Path "$fixture\Logs\CleanupCalled.txt") -or (Test-Path "$fixture\Logs\TaskRemoved.txt")){throw 'Cursor failure must retain installers and retry task'}
        $appResult=Import-Csv "$fixture\Logs\Ergebnis.csv"
        if($appResult.Name -ne 'FakeApp' -or $appResult.Status -ne 'AlreadyInstalled'){throw 'Optional cursor failure blocked apps'}
    }
}
$global:LASTEXITCODE=0
'PASS: PowerShell 5.1 JSON arrays, 72 schemes, 17 DarkCrystal roles, 11 apps, status updates, failure isolation, completion, retry and cleanup gating.'


