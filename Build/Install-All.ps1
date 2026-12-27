$ErrorActionPreference='Stop'
$base=Split-Path $PSScriptRoot
$mutex=$null; $locked=$false; $transcript=$false; $exitCode=1; $restartRequired=$false
$InteractiveConsole=$args -contains '-InteractiveConsole'
if($InteractiveConsole){
    $Host.UI.RawUI.WindowTitle='Crystal OS 11 - Programme und Mauszeiger'
    Clear-Host
    Write-Host 'CRYSTAL OS 11' -ForegroundColor Cyan
    Write-Host 'Installiere Programme und Mauszeiger' -ForegroundColor White
    Write-Host 'Bitte dieses Fenster nicht schließen.' -ForegroundColor Yellow
    Write-Host 'Der Vorgang kann je nach Internetverbindung einige Zeit dauern.' -ForegroundColor DarkGray
}
try {
    New-Item -ItemType Directory -Path "$base\Logs","$base\State" -Force | Out-Null
    . "$PSScriptRoot\Installer-Common.ps1"
    $mutex=[Threading.Mutex]::new($false,'Global\CustomISOInstallation')
    try {$locked=$mutex.WaitOne(0)} catch [Threading.AbandonedMutexException] {$locked=$true}
    if(!$locked){exit 20}
    Start-Transcript -Path "$base\Logs\Install-$(Get-Date -Format 'yyyyMMdd-HHmmss').log" | Out-Null
    $transcript=$true
    Write-SetupStatus 'Einrichtung startet' 'Berechtigungen und Installationsdateien werden geprüft.'
    $identity=[Security.Principal.WindowsIdentity]::GetCurrent()
    $principal=[Security.Principal.WindowsPrincipal]::new($identity)
    if(!$principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){throw 'Administratorrechte fehlen. Installation-fortsetzen.cmd starten.'}
    Remove-Item -LiteralPath "$base\State\FirstStart.txt" -Force -ErrorAction SilentlyContinue
    & icacls.exe $base /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-32-545:(OI)(CI)RX' /Q | Out-Null
    if($LASTEXITCODE -ne 0){throw 'Installationsordner konnte nicht geschützt werden.'}
    $consoleScript=Join-Path $PSScriptRoot 'Install-All.ps1'
    if(!(Test-Path -LiteralPath $consoleScript)){throw 'CrystalOS-Installationsskript fehlt.'}
    $powerShellExe=Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $taskArguments='-NoLogo -NoProfile -ExecutionPolicy Bypass -File "'+$consoleScript+'" -InteractiveConsole'
    # The graphical view continues after a restart; the console is only the fallback.
    $view=Join-Path $base 'DarkCrystalWelcome.exe'
    $taskAction=@{Execute=$powerShellExe;Argument=$taskArguments;WorkingDirectory=$base}
    if(Test-Path -LiteralPath $view){$taskAction=@{Execute=$view;WorkingDirectory=$base}}
    $action=New-ScheduledTaskAction @taskAction
    $trigger=New-ScheduledTaskTrigger -AtLogOn -User $identity.Name
    $taskPrincipal=New-ScheduledTaskPrincipal -UserId $identity.Name -LogonType Interactive -RunLevel Highest
    $settings=New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Hours 16) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    Register-ScheduledTask -TaskName 'CustomISO-ContinueInstallation' -Action $action -Trigger $trigger -Principal $taskPrincipal -Settings $settings -Force | Out-Null
    # Persist an in-flight marker BEFORE starting a process. A crashed/timed-out
    # runner may leave children alive: never rely on the parent's PID alone.
    $activePath=Join-Path $base 'State\ActiveInstaller.json'
    $bootTime=(Get-CimInstance Win32_OperatingSystem).LastBootUpTime.ToUniversalTime()
    $bootStamp=$bootTime.Ticks.ToString()
    if(Test-Path -LiteralPath $activePath){
        # A power failure can leave this file empty or full of zeros. Its date then tells whether it is from an earlier start.
        try{$active=Get-Content $activePath -Raw | ConvertFrom-Json}catch{$active=$null}
        if(!$active){
            $earlier=(Get-Item -LiteralPath $activePath).LastWriteTimeUtc -lt $bootTime
            $active=[pscustomobject]@{Name='unbekanntes Programm';BootStamp=$(if($earlier){'earlier'}else{$null})}
        }
        if(!$active.BootStamp){
            @{BootStamp=$bootStamp;Name=$active.Name} | ConvertTo-Json | Set-Content $activePath -Encoding UTF8
        }
        if(!$active.BootStamp -or $active.BootStamp -eq $bootStamp){
            throw ('Ein vorheriger Installationslauf wurde unterbrochen: '+$active.Name+'. Bitte Windows neu starten, bevor erneut installiert wird.')
        }
        Remove-Item -LiteralPath $activePath -Force
    }
    $customOK=Invoke-SetupStep 'Lokales Konto vorbereiten' {
        # The account name is chosen in the setup. Only the account that started the setup first may continue it.
        $account=@(Get-LocalUser | Where-Object {$_.SID.Value -eq $identity.User.Value})
        if($account.Count -ne 1){throw 'Bitte mit einem lokalen Benutzerkonto anmelden.'}
        $userName=$account[0].Name
        $ownerFile="$base\State\SetupUser.txt"
        if(Test-Path -LiteralPath $ownerFile){if((Get-Content -LiteralPath $ownerFile -Raw).Trim() -ne $identity.User.Value){throw 'Bitte mit dem Benutzer anmelden, der die Einrichtung begonnen hat.'}}
        else{Set-Content -LiteralPath $ownerFile $identity.User.Value}
        Set-LocalUser -SID $account[0].SID -PasswordNeverExpires $true
        $key='HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'
        # With a password, Windows asks for it from now on and no readable copy may stay in the registry.
        $blank=(& "$PSScriptRoot\Get-PasswordState.ps1" -Name $userName) -eq 'Blank'
        $pairs=@(@('DefaultUserName',$userName),@('DefaultDomainName',$env:COMPUTERNAME),@('AutoAdminLogon',$(if($blank){'1'}else{'0'})))
        if($blank){$pairs+=,@('DefaultPassword','')}else{Remove-ItemProperty -Path $key -Name DefaultPassword -ErrorAction SilentlyContinue}
        foreach($pair in $pairs) {
            New-ItemProperty -Path $key -Name $pair[0] -Value $pair[1] -PropertyType String -Force | Out-Null
        }
        Remove-ItemProperty -Path $key -Name AutoLogonCount -ErrorAction SilentlyContinue
    }
    [object[]]$apps=Get-Content "$base\Apps.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    [object[]]$hashes=Get-Content "$base\Installer-Hashes.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $results=[Collections.Generic.List[object]]::new()
    # The visible list: the look first, then the programs, then everything that needs StartAllBack and Windhawk.
    $first=2;$total=$apps.Count+$first+1
    $SetupApps=@('Farben','Mauszeiger' | ForEach-Object {[pscustomobject]@{Name=$_;State='Waiting';Kind='Setting'}})
    $ordered=@($apps | Sort-Object @{Expression={if($_.Order){[int]$_.Order}else{50}}},@{Expression={[array]::IndexOf($apps,$_)}})
    $rows=@{};foreach($app in $ordered){$rows[$app.Name]=[pscustomobject]@{Name=$app.Name;State='Waiting';Kind='App'};$SetupApps+=$rows[$app.Name]}
    $SetupApps+=[pscustomobject]@{Name='Taskleiste und Explorer';State='Waiting';Kind='Setting'}
    # A failure in one of these steps is reported at the end, but never blocks the programs.
    $SetupApps[0].State='Running'
    # The background sets itself, without a line of its own. A failure does not hold up the colours.
    $coloursOK=Invoke-SetupStep 'Farben werden eingestellt' { $problem=$null;try{& "$PSScriptRoot\Set-Wallpaper.ps1"}catch{$problem=$_};& "$PSScriptRoot\Set-Look.ps1" -ColoursOnly;if($problem){throw $problem} } 0 $total
    $SetupApps[0].State=if($coloursOK){'Installed'}else{'Failed'};$SetupApps[1].State='Running'
    $cursorOK=Invoke-SetupStep 'Mauszeiger werden eingestellt' { & "$PSScriptRoot\Install-Cursors.ps1"; Set-Content "$base\State\CursorsApplied.txt" 'yes' } 1 $total
    $SetupApps[1].State=if($cursorOK){'Installed'}else{'Failed'}
    if(!$coloursOK -or !$cursorOK){$customOK=$false}
    # Before Chrome is installed, so it finds the design at its first start.
    try{& "$PSScriptRoot\Set-ChromeLook.ps1"}catch{Write-Host "Chrome-Design: $($_.Exception.Message)"}
    try{& "$PSScriptRoot\Block-Browser.ps1"}catch{Write-Host "Edge bleibt offen: $($_.Exception.Message)"}
    # Several installers run side by side: as many as the processor carries, at most five, the slow ones first ("Order").
    # Windows Installer packages ("Msi") exclude each other, so only one of them runs at a time.
    $room=[Math]::Max(2,[Math]::Min(5,[Environment]::ProcessorCount));$clean=@{};$halt=$null;$told=Get-Date
    $waiting=[Collections.Generic.List[object]]::new();foreach($app in $ordered){$waiting.Add($app)}
    $jobs=[Collections.Generic.List[object]]::new();$tries=@{}
    function Write-Active([string]$Name){@{BootStamp=$bootStamp;Name=$Name;Started=(Get-Date).ToString('o')} | ConvertTo-Json | Set-Content $activePath -Encoding UTF8}
    function Close-Windows($App){
        # Some installers open their program when they are done. Only the listed names are closed.
        foreach($name in @($App.CloseProcesses | Where-Object {$_})){Get-Process -Name $name -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue}
    }
    function Complete-App($App,[string]$Status,$Code){
        $results.Add([pscustomobject]@{Name=$App.Name;Status=$Status;ExitCode=$Code})
        $results | Export-Csv "$base\Logs\Ergebnis.csv" -NoTypeInformation -Encoding UTF8
        $rows[$App.Name].State=if($Status -like 'NeedsAttention*'){'Failed'}elseif($Status -like 'Skipped*'){'Skipped'}else{'Installed'}
        Write-SetupStatus $App.Name $Status 'Running' ($first+$results.Count) $total
    }
    # Starts the installer and returns its job, or $null when there is nothing to do; the result is written then.
    function Start-App($App){
        try{
            if($App.Hardware -eq 'NVIDIA' -and -not @(Get-CimInstance Win32_VideoController -ErrorAction SilentlyContinue | Where-Object {$_.Name -match 'NVIDIA' -or $_.PNPDeviceID -match '^PCI\\VEN_10DE'}).Count){Complete-App $App 'Skipped: Keine NVIDIA-Grafikkarte erkannt' $null;return}
            if(Test-App $App.Detect){Complete-App $App 'AlreadyInstalled' $null;return}
            if(Test-Skip $App.Name){Complete-App $App 'Skipped: Auf Wunsch übersprungen' $null;return}
            $file=Join-Path "$base\Apps" $App.File
            $expected=@($hashes | Where-Object File -eq $App.File)
            if($expected.Count -ne 1 -or (Get-FileHash -LiteralPath $file).Hash -ne $expected[0].Hash){throw 'Installer-Prüfsumme stimmt nicht.'}
            # A stick made on a Mac could not check the signature of the maker, so it is checked here.
            if($expected[0].Signer){$sign=Get-AuthenticodeSignature -LiteralPath $file;if($sign.Status -ne 'Valid' -or $sign.SignerCertificate.Subject -notmatch ('(^|, )(O|CN)="?'+[regex]::Escape($expected[0].Signer)+'"?(, |$)')){throw 'Die Unterschrift des Herstellers stimmt nicht.'}}
            if($App.Online){
                $net=[Activator]::CreateInstance([type]::GetTypeFromCLSID([guid]'DCB00C01-570F-4A9B-8D69-199FDBA5723B'))
                try {if(!$net.IsConnectedToInternet){throw 'Internet fehlt. Beim nächsten Anmelden wird erneut versucht.'}} finally {[void][Runtime.InteropServices.Marshal]::ReleaseComObject($net)}
            }
            $exe=$file;$arguments=$App.Arguments
            if([IO.Path]::GetExtension($file) -eq '.msi'){$exe="$env:WINDIR\System32\msiexec.exe";$arguments='/i "'+$file+'" /qn /norestart /L*v "'+$base+'\Logs\MSI-'+($App.Name -replace '[^A-Za-z0-9]','-')+'.log"'}
            if(!$jobs.Count){Write-Active $App.Name}
            $rows[$App.Name].State='Running'
            Write-SetupStatus ($App.Name+' wird installiert') 'Die Installation läuft vollständig automatisch.' 'Running' ($first+$results.Count) $total
            $process=Start-Process -FilePath $exe -ArgumentList $arguments -PassThru
            [void]$process.Handle # keeps ExitCode readable
            return [pscustomobject]@{App=$App;Process=$process;Started=Get-Date;DetectedAt=$null;ExitedAt=$null;LookedAt=Get-Date;ErrorAt=$null}
        }catch{Complete-App $App ('NeedsAttention: '+$_.Exception.Message) $null}
    }
    # Some installers ignore "silent" when they fail and wait for a click on their error window.
    # Returns the title of such a window of the installer or one of its children. A missing file is reported by Windows
    # itself: that window belongs to csrss.exe and only its title names the program.
    function Get-ErrorWindow([int]$Root){
        try{
            if(!('CrystalWindows' -as [type])){Add-Type 'using System;using System.Text;using System.Collections.Generic;using System.Runtime.InteropServices;public static class CrystalWindows{delegate bool Each(IntPtr h,IntPtr l);[DllImport("user32.dll")]static extern bool EnumWindows(Each e,IntPtr l);[DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder s,int n);[DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);[DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);public static string[] Titles(int[] ids,string[] files){var found=new List<string>();EnumWindows((h,l)=>{uint p;GetWindowThreadProcessId(h,out p);if(IsWindowVisible(h)){var s=new StringBuilder(300);GetWindowText(h,s,300);string t=s.ToString();if(t.Length>0&&(Array.IndexOf(ids,(int)p)>=0||Array.Exists(files,f=>t.StartsWith(f+" - ",StringComparison.OrdinalIgnoreCase))))found.Add(t);}return true;},IntPtr.Zero);return found.ToArray();}}'}
            $all=@(Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId,Name);$ids=@($Root)
            for($i=0;$i -lt $ids.Count;$i++){$ids+=@($all | Where-Object {$_.ParentProcessId -eq $ids[$i] -and $ids -notcontains $_.ProcessId} | ForEach-Object {[int]$_.ProcessId})}
            $files=@($all | Where-Object {$ids -contains $_.ProcessId} | ForEach-Object {$_.Name})
            [CrystalWindows]::Titles([int[]]$ids,[string[]]$files) | Where-Object {$_ -match 'fehlgeschlagen|fehler\b|\bfailed\b|\berror\b'} | Select-Object -First 1
        }catch{}
    }
    # Battle.net only writes its error into its own log and then waits for ever ("ErrorLog" and "ErrorText" in Apps.json).
    function Test-ErrorLog($Job){
        if(!$Job.App.ErrorLog -or !$Job.App.ErrorText){return $false}
        try{
            $file=Get-ChildItem -Path $Job.App.ErrorLog -File -ErrorAction SilentlyContinue | Where-Object CreationTime -ge $Job.Started.AddSeconds(-5) | Sort-Object CreationTime | Select-Object -Last 1
            if(!$file){return $false}
            $stream=New-Object IO.FileStream $file.FullName,'Open','Read','ReadWrite, Delete'
            try{return (New-Object IO.StreamReader $stream).ReadToEnd().Contains($Job.App.ErrorText)}finally{$stream.Dispose()}
        }catch{return $false}
    }
    # One look at a running installer. Returns its result, 'Retry', or nothing while it still works.
    function Step-App($Job,[string[]]$Names){
        $app=$Job.App;$process=$Job.Process;$now=Get-Date
        $detected=@($Names | Where-Object {$_ -match $app.Detect}).Count -gt 0
        if($detected -and !$Job.DetectedAt){$Job.DetectedAt=$now}
        if(Test-Skip $app.Name){
            # Only the installer started here and its own children are ended.
            if(!$process.HasExited){& taskkill.exe /PID $process.Id /T /F | Out-Null;[void]$process.WaitForExit(15000)}
            return @{Status='Skipped: Auf Wunsch übersprungen'}
        }
        if(!$process.HasExited){
            # These stay open although everything is installed.
            if($app.Completion -eq 'Detection' -and $Job.DetectedAt -and ($now-$Job.DetectedAt).TotalSeconds -ge 10){
                Close-Windows $app
                if(($now-$Job.DetectedAt).TotalSeconds -lt 30){return}
                Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
                return @{Status='Installed';Code=0}
            }
            if(($now-$Job.LookedAt).TotalSeconds -ge 10){
                $Job.LookedAt=$now;$title=Get-ErrorWindow $process.Id;if(!$title -and !$detected -and (Test-ErrorLog $Job)){$title='Fehler im Protokoll des Herstellers'}
                if(!$title){$Job.ErrorAt=$null}elseif(!$Job.ErrorAt){$Job.ErrorAt=$now}
                else{
                    # Still there after ten seconds. Only the installer started here and its own children are ended.
                    & taskkill.exe /PID $process.Id /T /F | Out-Null;[void]$process.WaitForExit(15000)
                    if([int]$tries[$app.Name] -lt 2){$tries[$app.Name]=1+[int]$tries[$app.Name];return @{Status='Retry';Later=$true}}
                    return @{Status="NeedsAttention: Der Installer meldet: $title"}
                }
            }
            if(($now-$Job.Started).TotalSeconds -gt 2700){return @{Status='NeedsAttention: TIMEOUT: Die automatische Installation hat nach 45 Minuten keinen Abschluss gemeldet. Windows neu starten; danach wird genau hier fortgesetzt.';Halt=$true}}
            return
        }
        if(!$Job.ExitedAt){$Job.ExitedAt=$now}
        $code=$process.ExitCode
        # Another Windows Installer package was faster.
        if($code -eq 1618 -and [int]$tries[$app.Name] -lt 10){$tries[$app.Name]=1+[int]$tries[$app.Name];return @{Status='Retry'}}
        if($app.Completion -eq 'Detection' -and $detected){$code=0}
        if($code -notin 0,3010,1641){return @{Status="NeedsAttention: Installation nicht bestätigt (ExitCode=$code). Herstellerfenster und Logs prüfen.";Code=$code}}
        if($detected){Close-Windows $app;return @{Status='Installed';Code=$code}}
        # The error window was closed by hand.
        if([int]$tries[$app.Name] -lt 2 -and (Test-ErrorLog $Job)){$tries[$app.Name]=1+[int]$tries[$app.Name];return @{Status='Retry';Later=$true}}
        # Online bootstrappers may launch a child and exit. Allow detection to settle.
        if(($now-$Job.ExitedAt).TotalMinutes -ge 10){return @{Status="NeedsAttention: Installation nicht bestätigt (ExitCode=$code). Herstellerfenster und Logs prüfen.";Code=$code}}
    }
    function Test-MsiBusy{try{([Threading.Mutex]::OpenExisting('Global\_MSIExecute')).Dispose();return $true}catch [Threading.WaitHandleCannotBeOpenedException]{return $false}catch{return $true}}
    while($jobs.Count -or ($waiting.Count -and !$halt)){
        while(!$halt -and $jobs.Count -lt $room -and $waiting.Count){
            $msi=@($jobs | Where-Object {$_.App.Msi}).Count -gt 0 -or (@($waiting | Where-Object Msi).Count -and (Test-MsiBusy))
            $app=@($waiting | Where-Object {!$_.Msi -or !$msi} | Select-Object -First 1)
            if(!$app.Count){break}
            [void]$waiting.Remove($app[0]);$job=Start-App $app[0]
            if($job){$jobs.Add($job)}
        }
        $names=@(if($jobs.Count){Get-AppNames})
        foreach($job in @($jobs)){
            $step=Step-App $job $names
            if(!$step){continue}
            [void]$jobs.Remove($job);$job.Process.Dispose()
            # After an error the others go first: a slow PC is quieter then.
            if($step.Status -eq 'Retry'){$rows[$job.App.Name].State='Waiting';if($step.Later){$waiting.Add($job.App)}else{$waiting.Insert(0,$job.App)};continue}
            if($step.Halt){$halt=$step.Status -replace '^NeedsAttention: '}
            elseif($jobs.Count){Write-Active $jobs[0].App.Name}else{Remove-Item -LiteralPath $activePath -ErrorAction SilentlyContinue}
            Complete-App $job.App $step.Status $step.Code
            if($step.Status -eq 'Installed'){$clean[$job.App.Name]=$job.App}
        }
        # The own window of a program may open a while after its installer has ended.
        foreach($app in @($clean.Values)){Close-Windows $app}
        if($jobs.Count -and ((Get-Date)-$told).TotalSeconds -ge 30){
            $told=Get-Date
            Write-SetupStatus 'Programme werden installiert' ('Es laufen noch: '+(@($jobs | ForEach-Object {$_.App.Name}) -join ', ')) 'Running' ($first+$results.Count) $total
        }
        Start-Sleep -Seconds 1
    }
    if($halt){Write-Active 'Installation ohne Abschluss';throw $halt}
    $entry=$SetupApps[$total-1];$entry.State='Running'
    $prefOK=Invoke-SetupStep 'Taskleiste, Startmenü und Sprache' { & "$PSScriptRoot\Configure-Preferences.ps1" } ($total-1) $total
    # Without Windhawk there is nothing to configure; everything else in this step stays mandatory.
    $modsOK=if(@($results | Where-Object {$_.Name -eq 'Windhawk' -and $_.Status -like 'Skipped*'}).Count){$true}else{Invoke-SetupStep 'Durchsichtiger Explorer' { & "$PSScriptRoot\Install-WindhawkMods.ps1" } ($total-1) $total}
    if(!$prefOK -or !$modsOK){$customOK=$false}
    $entry.State=if($prefOK -and $modsOK){'Installed'}else{'Failed'}
    if(!(Test-Path "$base\State\VLCDefaultsPrepared.txt") -or !(Test-Path "$base\State\TweaksApplied.txt")){
        $defaultsOK=Invoke-SetupStep 'VLC-Standardprogramme reparieren' {
            $p=Start-Process powershell.exe -WindowStyle Hidden -PassThru -Wait -ArgumentList ('-NoProfile -ExecutionPolicy Bypass -File "'+$PSScriptRoot+'\Configure-Defaults.ps1"')
            if(!(Test-Path "$base\State\VLCDefaultsPrepared.txt")){throw 'VLC-Standardprogramme konnten nicht vorbereitet werden. Siehe VLC-Standardprogramme-Fehler.txt.'}
        } ($total-1) $total
        if(!$defaultsOK){$customOK=$false}
    }
    $failed=@($results | Where-Object Status -like 'NeedsAttention*')
    if(!$failed.Count -and $customOK){
        Write-SetupStatus 'Installationsdateien aufräumen' 'Programme bestätigt; Protokolle bleiben erhalten.' 'Running' ($total-1) $total
        & "$PSScriptRoot\Cleanup-Installers.ps1" -BaseDirectory $base
        Unregister-ScheduledTask -TaskName 'CustomISO-ContinueInstallation' -Confirm:$false
        Write-SetupStatus 'Dein Windows ist bereit' 'Alle Programme, DarkCrystal, das dunkle Design und die Taskleiste sind eingerichtet. Automatischer Neustart folgt.' 'Complete' $total $total
        $restartRequired=$true
        $exitCode=0
    }else{Write-SetupStatus 'Einrichtung braucht Aufmerksamkeit' ("$($failed.Count) Programme offen. Details im Protokoll; beim nächsten Anmelden wird erneut versucht.") 'Attention' $total $total;$exitCode=2}
    Copy-Item "$base\Logs\Ergebnis.csv" (Join-Path ([Environment]::GetFolderPath('Desktop')) 'Programminstallation-Ergebnis.csv') -Force -ErrorAction SilentlyContinue
} catch {
    $message=$_.Exception.Message
    try { $_ | Out-String | Add-Content "$base\Logs\Start-Fehler.log"; Write-SetupStatus 'Einrichtung angehalten' $message 'Error' } catch {}
} finally {
    if($locked){try{& "$PSScriptRoot\Block-Browser.ps1" -Allow}catch{Write-Host "Edge-Sperre nicht entfernt: $($_.Exception.Message)"}}
    if($transcript){Stop-Transcript | Out-Null}
    if($locked){$mutex.ReleaseMutex()};if($mutex){$mutex.Dispose()}
}
if($restartRequired){
    Write-Host "`n100 % - Fertig. Windows wird in 10 Sekunden automatisch neu gestartet." -ForegroundColor Green
    Start-Sleep -Seconds 10
    Restart-Computer -Force
}elseif($InteractiveConsole){
    Write-Host "`nDie Einrichtung wurde angehalten. Hinweise stehen oben und in C:\CustomSetup\Logs." -ForegroundColor Yellow
    [void](Read-Host 'Drücke die Eingabetaste, um dieses Fenster zu schließen')
}
exit $exitCode



