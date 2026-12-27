$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$media = Join-Path $PSScriptRoot 'Media'
$payload = Join-Path $media 'sources\$OEM$\$1\CustomSetup'
New-Item -ItemType Directory -Force -Path "$payload\Apps","$payload\Cursors","$payload\Scripts" | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot\ModernSetup\DarkCrystalWelcome.exe","$PSScriptRoot\ModernSetup\CrystalStage.exe","$PSScriptRoot\ModernSetup\CrystalBegin.exe","$PSScriptRoot\ModernSetup\CrystalPanel.exe" -Destination $payload -Force
Copy-Item -LiteralPath "$PSScriptRoot\ModernSetup\CrystalPanel.exe" -Destination "$payload\CrystalOS.scr" -Force # the same program as screen saver
$programRoot = Join-Path $root 'Programms'
$cursorSource = Join-Path $root 'Mauszeiger'
if (!(Test-Path -LiteralPath $programRoot -PathType Container)) { throw "Program source folder missing: $programRoot" }
if (!(Test-Path -LiteralPath $cursorSource -PathType Container)) { throw "Cursor source folder missing: $cursorSource" }
# Only the programs of the list go into the ISO; other files in the folder stay where they are.
[object[]]$listed = (Get-Content -LiteralPath "$PSScriptRoot\Apps.json" -Raw -Encoding UTF8 | ConvertFrom-Json) | ForEach-Object {$_.File}
[object[]]$appSources = @(
    Get-ChildItem -LiteralPath $root -File | Where-Object Extension -in '.exe','.msi'
    Get-ChildItem -LiteralPath $programRoot -File | Where-Object Extension -in '.exe','.msi'
) | Where-Object Name -in $listed
if (!$appSources.Count) { throw 'No application installers found.' }
$duplicateApps = @($appSources | Group-Object Name | Where-Object Count -gt 1)
if ($duplicateApps.Count) { throw "Duplicate installer names: $($duplicateApps.Name -join ', ')" }
$missing = @($listed | Where-Object {$_ -notin $appSources.Name})
if ($missing.Count) { throw "Installers missing: $($missing -join ', ')" }
$appSources | Copy-Item -Destination "$payload\Apps" -Force
# Copies of programs that are no longer in the list.
Get-ChildItem "$payload\Apps" -File | Where-Object Name -notin $listed | ForEach-Object {
    $own = @("$programRoot\$($_.Name)","$root\$($_.Name)") | Where-Object {Test-Path -LiteralPath $_} | Select-Object -First 1
    if (!$own -or (Get-FileHash -LiteralPath $own).Hash -ne (Get-FileHash -LiteralPath $_.FullName).Hash) { throw "Not in the list and without a matching original: $($_.Name)" }
    Remove-Item -LiteralPath $_.FullName -Force
}
Get-ChildItem -LiteralPath $cursorSource -Force | Copy-Item -Destination "$payload\Cursors" -Recurse -Force
Get-ChildItem "$payload\Cursors" -Recurse -Filter '*.rar' | ForEach-Object {
    $entries = & tar -tf $_.FullName
    if ($LASTEXITCODE -ne 0 -or ($entries | Where-Object { $_ -match '(^[/\\]|^[a-zA-Z]:|(^|[/\\])\.\.([/\\]|$))' })) { throw "Unsafe/unreadable archive: $_" }
    & tar -xf $_.FullName -C $_.DirectoryName
    if ($LASTEXITCODE -ne 0) { throw "Cannot extract $_" }
}
$cursorRoot = "$payload\Cursors"
$schemes = [Collections.Generic.List[object]]::new()
$issues = [Collections.Generic.List[string]]::new()
function Add-Scheme($name, $files, $origin) {
    if ($schemes.Name -contains $name) { $name += ' [' + $origin.Substring($cursorRoot.Length+1).Replace('\',' / ') + ']' }
    $schemes.Add([pscustomobject]@{Name=$name; Files=@($files); Source=$origin.Substring($cursorRoot.Length+1)})
}
foreach ($inf in Get-ChildItem $cursorRoot -Recurse -Filter '*.inf') {
    $lines = Get-Content -LiteralPath $inf.FullName
    $vars = @{}; $section = ''
    foreach ($line in $lines) {
        if ($line -match '^\s*\[([^]]+)\]') { $section = $Matches[1] }
        elseif ($section -like 'Strings*' -and $line -match '^\s*([^;=]+?)\s*=\s*"?([^";]*)') { $vars[$Matches[1].Trim()] = $Matches[2].Trim() }
    }
    foreach ($line in $lines) {
        if ($line -notmatch '^\s*HK(?:CU|LM)\s*,\s*"Control Panel\\Cursors\\Schemes"\s*,\s*"([^"]+)"\s*,[^,]*,\s*"([^"]+)"') { continue }
        $name = $Matches[1]; $value = $Matches[2]
        foreach ($pass in 1..4) {
            $name = [regex]::Replace($name,'%([^%]+)%',{param($m) if($vars.ContainsKey($m.Groups[1].Value)){$vars[$m.Groups[1].Value]}else{$m.Value}})
            $value = [regex]::Replace($value,'%([^%]+)%',{param($m) if($vars.ContainsKey($m.Groups[1].Value)){$vars[$m.Groups[1].Value]}else{$m.Value}})
        }
        if($name.Contains([char]0xfffd)){$name=$inf.Directory.Name + ' - ' + $inf.BaseName}
        if($inf.Directory.Name -eq 'sailor'){$value=$value.Replace('%work%',$vars['working']).Replace('%cross%',$vars['precision'])}
        $files = foreach ($item in $value.Split(',')) {
            $leaf = ($item.Trim() -split '\\')[-1]
            if($inf.Directory.Name -eq 'lava' -and $leaf -in '%person%','%pin%'){''; continue}
            if (!$leaf) { ''; continue }
            $candidate = Join-Path $inf.DirectoryName $leaf
            if (!(Test-Path -LiteralPath $candidate)) {
                $found = @(Get-ChildItem -LiteralPath $inf.DirectoryName -Recurse -File | Where-Object Name -eq $leaf)
                if($found.Count -eq 1){$candidate=$found[0].FullName}else{$issues.Add("Missing/ambiguous: $($inf.FullName) => $leaf"); ''; continue}
            }
            $candidate.Substring($cursorRoot.Length+1)
        }
        Add-Scheme $name $files $inf.FullName
    }
}
$roles = @('Arrow','Help','AppStarting','Wait','Crosshair','IBeam','NWPen','No','SizeNS','SizeWE','SizeNWSE','SizeNESW','SizeAll','UpArrow','Hand','Pin','Person')
foreach ($crs in Get-ChildItem $cursorRoot -Recurse -Filter '*.crs') {
    $mapping = @{}; $section = ''
    foreach ($line in Get-Content -LiteralPath $crs.FullName) {
        if ($line -match '^\[([^]]+)\]') {$section=$Matches[1]}
        elseif ($line -match '^Path=(.+)$') {
            $path = Join-Path $crs.DirectoryName ($Matches[1] -replace '/','\')
            if(!(Test-Path -LiteralPath $path)){throw "Missing CRS cursor: $path"}
            $mapping[$section] = $path.Substring($cursorRoot.Length+1)
        }
    }
    Add-Scheme $crs.BaseName @($roles | ForEach-Object { if($mapping.ContainsKey($_)){$mapping[$_]}else{''} }) $crs.FullName
}
$manual = @{
    DarkCrystal = @('pointer.cur','help.cur','work.ani','busy.ani','cross.cur','text.cur','handwriting.cur','unavailiable.ani','vert.cur','horz.cur','dgn1.cur','dgn2.cur','move.cur','alternate.cur','link.cur','pin.cur','person.cur')
    DarkElegant = @('Arrow.cur','Help.cur','AppStarting.ani','Wait.ani','Cross.cur','IBeam.cur','Handwriting.cur','NO.cur','SizeNS.cur','SizeWE.cur','SizeNWSE.cur','SizeNESW.cur','SizeAll.cur','UpArrow.cur','Hand.cur','','')
}
foreach ($name in $manual.Keys) {
    $files = @($manual[$name] | ForEach-Object {if($_){"$name\$_"}else{''}})
    foreach ($file in $files) {if($file -and !(Test-Path -LiteralPath (Join-Path $cursorRoot $file))){throw "Missing $file"}}
    Add-Scheme $name $files (Join-Path $cursorRoot $name)
}
if ($issues.Count) { $issues | Set-Content "$PSScriptRoot\Cursor-Issues.txt"; throw "$($issues.Count) unresolved cursor references" }
$schemes | ConvertTo-Json -Depth 5 | Set-Content "$payload\Schemes.json" -Encoding UTF8
Copy-Item "$PSScriptRoot\Installer-Common.ps1","$PSScriptRoot\Install-All.ps1","$PSScriptRoot\Install-Cursors.ps1","$PSScriptRoot\Configure-System.ps1","$PSScriptRoot\Configure-Defaults.ps1","$PSScriptRoot\Configure-Preferences.ps1","$PSScriptRoot\Cleanup-Installers.ps1","$PSScriptRoot\Set-Wallpaper.ps1","$PSScriptRoot\Remove-Bloat.ps1","$PSScriptRoot\Install-WindhawkMods.ps1","$PSScriptRoot\Set-Look.ps1","$PSScriptRoot\Set-SystemLook.ps1","$PSScriptRoot\Set-Extras.ps1","$PSScriptRoot\Block-Browser.ps1","$PSScriptRoot\Get-PasswordState.ps1","$PSScriptRoot\Set-Lean.ps1","$PSScriptRoot\Set-ActiveHours.ps1","$PSScriptRoot\Lean.json","$PSScriptRoot\Nach-Update.ps1","$PSScriptRoot\Set-ChromeLook.ps1" "$payload\Scripts" -Force
Copy-Item "$PSScriptRoot\Version.json" $payload -Force # version and address for the updates, written by Build-Release.ps1 -Prepare
New-Item -ItemType Directory -Force -Path "$payload\Windhawk","$payload\Extras" | Out-Null
Copy-Item "$PSScriptRoot\Extras\Ordner.ico","$PSScriptRoot\Extras\Startknopf.png","$PSScriptRoot\Extras\Startton.wav","$PSScriptRoot\Extras\CrystalOS-Chrome.crx" "$payload\Extras" -Force
New-Item -ItemType Directory -Force -Path "$payload\Extras\Klang","$payload\Extras\Symbole" | Out-Null
Copy-Item "$PSScriptRoot\Extras\Symbole\*.ico" "$payload\Extras\Symbole" -Force
Copy-Item "$PSScriptRoot\Extras\Klang\*.wav" "$payload\Extras\Klang" -Force
Copy-Item "$PSScriptRoot\Windhawk\*" "$payload\Windhawk" -Force
$wallpaper = Join-Path $media 'sources\$OEM$\$$\Web\Wallpaper\CrystalOS'
New-Item -ItemType Directory -Force -Path $wallpaper | Out-Null
Copy-Item "$PSScriptRoot\Wallpaper\CrystalOS11.png","$PSScriptRoot\Wallpaper\CrystalOS11-Sperrbildschirm.png" $wallpaper -Force
Copy-Item "$PSScriptRoot\Apps.json" $payload -Force
Copy-Item "$PSScriptRoot\Autounattend.xml" $media -Force
@'
@echo off
rem Graphical view first; the PowerShell window only appears if the view is missing or cannot start.
if not exist "%~dp0DarkCrystalWelcome.exe" goto console
start "" "%~dp0DarkCrystalWelcome.exe" && exit /b 0
:console
start "Crystal OS 11 - Programme und Mauszeiger" powershell.exe -NoLogo -NoExit -NoProfile -ExecutionPolicy Bypass -File "%~dp0Scripts\Install-All.ps1" -InteractiveConsole
'@ | Set-Content "$payload\Installation-fortsetzen.cmd" -Encoding ASCII
Get-ChildItem "$payload\Apps" -File | Get-FileHash -Algorithm SHA256 | Select-Object @{n='File';e={Split-Path $_.Path -Leaf}},Hash | ConvertTo-Json | Set-Content "$payload\Installer-Hashes.json"
Write-Output "Prepared $($schemes.Count) cursor schemes and $((Get-ChildItem "$payload\Apps" -File).Count) installers."

