param([string]$BaseDirectory=(Split-Path $PSScriptRoot))
$ErrorActionPreference='Stop'
$base=[IO.Path]::GetFullPath($BaseDirectory).TrimEnd('\')
if((Split-Path $base -Leaf) -ne 'CustomSetup'){throw 'Unexpected cleanup root'}
# Reject junctions/symlinks in every ancestor, including the cleanup root.
$ancestor=Get-Item -LiteralPath $base -Force
while($ancestor) {
    if($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse point in cleanup path'}
    $ancestor=$ancestor.Parent
}
[object[]]$apps=Get-Content -LiteralPath "$base\Apps.json" -Raw | ConvertFrom-Json
$results=@(Import-Csv -LiteralPath "$base\Logs\Ergebnis.csv")
if(!$apps.Count -or $results.Count -ne $apps.Count){throw 'Incomplete installation results: cleanup blocked'}
foreach($app in $apps) {
    $result=@($results | Where-Object Name -eq $app.Name)
    # Skipped are only hardware-gated apps (NVIDIA App without an NVIDIA GPU) and programs the user skipped.
    $skipped=$result.Count -eq 1 -and $result[0].Status -like 'Skipped:*' -and ($app.Hardware -or $result[0].Status -eq 'Skipped: Auf Wunsch übersprungen')
    if($result.Count -ne 1 -or (!$skipped -and $result[0].Status -notin 'Installed','AlreadyInstalled')){throw "Installation not confirmed: $($app.Name)"}
}
foreach($marker in @('PreferencesApplied.txt','VLCDefaultsPrepared.txt')) {
    if(!(Test-Path -LiteralPath "$base\State\$marker" -PathType Leaf)){throw "Customization incomplete: $marker"}
}
$appRoot=Join-Path $base 'Apps'
if(!(Test-Path -LiteralPath $appRoot -PathType Container)){throw 'Installer folder missing'}
if((Get-Item -LiteralPath $appRoot -Force).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Installer folder is a reparse point'}
[object[]]$hashes=Get-Content -LiteralPath "$base\Installer-Hashes.json" -Raw | ConvertFrom-Json
$targets=[Collections.Generic.List[string]]::new()
# Preflight every target before deleting any file. Only exact, manifest-listed
# installer files are removed; no recursive deletion or broad wildcard is used.
foreach($app in $apps) {
    if(!$app.File -or [IO.Path]::GetFileName($app.File) -ne $app.File -or $app.File.Contains(':')){throw 'Invalid installer filename'}
    $target=[IO.Path]::GetFullPath((Join-Path $appRoot $app.File))
    if(![string]::Equals([IO.Path]::GetDirectoryName($target),$appRoot,[StringComparison]::OrdinalIgnoreCase)){throw 'Cleanup target outside installer folder'}
    if(!(Test-Path -LiteralPath $target)){continue}
    $item=Get-Item -LiteralPath $target -Force
    if($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Invalid installer cleanup target'}
    $hash=@($hashes | Where-Object File -eq $app.File)
    if($hash.Count -ne 1 -or (Get-FileHash -LiteralPath $target).Hash -ne $hash[0].Hash){throw "Installer changed; retain file: $($app.File)"}
    $targets.Add($target)
}
foreach($target in $targets) {
    Remove-Item -LiteralPath $target -Force
    Add-Content -LiteralPath "$base\Logs\Bereinigung.log" -Value ((Get-Date -Format o)+' Removed '+$target)
}
Set-Content -LiteralPath "$base\State\InstallersCleaned.txt" -Value ('Removed '+$targets.Count+' verified installer files; logs and scripts retained.')
Write-Output "$($targets.Count) Installationsdateien entfernt; Protokolle bleiben erhalten."

