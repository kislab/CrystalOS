$ErrorActionPreference='Stop'
$suite=Join-Path $PSScriptRoot ('CleanupTests\'+[guid]::NewGuid().ToString('N'))
function New-Fixture([string]$name) {
    $base=Join-Path $suite "$name\CustomSetup"
    New-Item -ItemType Directory -Path "$base\Apps","$base\Logs","$base\State" -Force | Out-Null
    @(@{Name='One';File='one.exe'},@{Name='Two';File='two.msi'}) | ConvertTo-Json | Set-Content "$base\Apps.json"
    Set-Content "$base\Apps\one.exe" 'test installer one'
    Set-Content "$base\Apps\two.msi" 'test installer two'
    Set-Content "$base\Apps\user-file.txt" 'must remain'
    Set-Content "$base\Logs\retained.log" 'must remain'
    Set-Content "$base\State\PreferencesApplied.txt" 'ok'
    Set-Content "$base\State\VLCDefaultsPrepared.txt" 'ok'
    @([pscustomobject]@{Name='One';Status='Installed'},[pscustomobject]@{Name='Two';Status='AlreadyInstalled'}) | Export-Csv "$base\Logs\Ergebnis.csv" -NoTypeInformation
    @('one.exe','two.msi') | ForEach-Object {[pscustomobject]@{File=$_;Hash=(Get-FileHash "$base\Apps\$_").Hash}} | ConvertTo-Json | Set-Content "$base\Installer-Hashes.json"
    return $base
}
function Assert-Retained([string]$base) {
    foreach($file in @('one.exe','two.msi')){if(!(Test-Path "$base\Apps\$file")){throw "Unexpected deletion: $base $file"}}
}
function Assert-Blocked([string]$base) {
    $blocked=$false
    try {& "$PSScriptRoot\Cleanup-Installers.ps1" -BaseDirectory $base} catch {$blocked=$true}
    if(!$blocked){throw 'Expected cleanup to be blocked'}
    Assert-Retained $base
}
$base=New-Fixture 'success'
& "$PSScriptRoot\Cleanup-Installers.ps1" -BaseDirectory $base
if((Test-Path "$base\Apps\one.exe") -or (Test-Path "$base\Apps\two.msi")){throw 'Confirmed installers not removed'}
if(!(Test-Path "$base\Logs\retained.log") -or !(Test-Path "$base\Apps\user-file.txt")){throw 'Unrelated file was removed'}
& "$PSScriptRoot\Cleanup-Installers.ps1" -BaseDirectory $base
$base=New-Fixture 'failed'
@([pscustomobject]@{Name='One';Status='Installed'},[pscustomobject]@{Name='Two';Status='NeedsAttention'}) | Export-Csv "$base\Logs\Ergebnis.csv" -NoTypeInformation
Assert-Blocked $base
$base=New-Fixture 'missing-result'
@([pscustomobject]@{Name='One';Status='Installed'}) | Export-Csv "$base\Logs\Ergebnis.csv" -NoTypeInformation
Assert-Blocked $base
$base=New-Fixture 'changed-file'
Set-Content "$base\Apps\two.msi" 'changed after installation'
Assert-Blocked $base
$base=New-Fixture 'missing-preferences'
Remove-Item -LiteralPath "$base\State\VLCDefaultsPrepared.txt"
Assert-Blocked $base
$base=New-Fixture 'traversal'
@(@{Name='One';File='..\one.exe'},@{Name='Two';File='two.msi'}) | ConvertTo-Json | Set-Content "$base\Apps.json"
Assert-Blocked $base
foreach($hardware in 'NVIDIA',$null){
    $base=New-Fixture ('skipped-'+$(if($hardware){'hardware'}else{'plain'}))
    @(@{Name='One';File='one.exe'},@{Name='Two';File='two.msi';Hardware=$hardware}) | ConvertTo-Json | Set-Content "$base\Apps.json"
    @([pscustomobject]@{Name='One';Status='Installed'},[pscustomobject]@{Name='Two';Status='Skipped: Keine NVIDIA-Grafikkarte erkannt'}) | Export-Csv "$base\Logs\Ergebnis.csv" -NoTypeInformation
    if($hardware){
        & "$PSScriptRoot\Cleanup-Installers.ps1" -BaseDirectory $base
        if(Test-Path "$base\Apps\two.msi"){throw 'Hardware-skipped installer was not cleaned up'}
    }else{Assert-Blocked $base}
}
'PASS: cleanup only deletes verified installers after complete success; retries are safe; logs and unrelated files retained; failures, incomplete defaults, altered files and traversal blocked.'
