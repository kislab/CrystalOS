# Execute the production VLC preparation block with local mocks only.
$ErrorActionPreference='Stop'
$base=Join-Path $PSScriptRoot ('DefaultsTests\'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path "$base\Apps","$base\State","$base\Logs" -Force | Out-Null
$file=Join-Path $base 'Apps\vlc-3.0.23-win64.exe'
$global:defaultsTestLaunched=$false
$global:defaultsTestImported=$false
Set-Content $file 'fake installer - never executed'
@(@{File='another.exe';Hash='not-vlc'},@{File='vlc-3.0.23-win64.exe';Hash=(Get-FileHash $file).Hash}) | ConvertTo-Json | Set-Content "$base\Installer-Hashes.json"
function Start-Process {
    param($FilePath,$ArgumentList,[switch]$PassThru)
    if($FilePath -ne $file -or $ArgumentList -ne '/S'){throw 'Unexpected launch request'}
    $global:defaultsTestLaunched=$true
    $p=[pscustomobject]@{ExitCode=0}
    $p | Add-Member ScriptMethod WaitForExit {param($timeout) return $true}
    return $p
}
function Test-Path {
    param([string]$LiteralPath,[string]$Path,[string]$PathType='Any')
    $target=if($LiteralPath){$LiteralPath}else{$Path}
    if($target -like 'Registry::*\VLC.*' -or $target -like '*\VideoLAN\VLC\vlc.exe'){return $true}
    return Microsoft.PowerShell.Management\Test-Path -LiteralPath $target -PathType $PathType
}
function dism.exe {
    foreach($arg in $args){
        if($arg -like '/Export-DefaultAppAssociations:*'){
            '<DefaultAssociations><Association Identifier=".jpg" ProgId="Photos" ApplicationName="Photos" /></DefaultAssociations>' | Set-Content $arg.Substring($arg.IndexOf(':')+1)
        }
        if($arg -like '/Import-DefaultAppAssociations:*'){$global:defaultsTestImported=$true}
    }
    $global:LASTEXITCODE=0
}
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile("$PSScriptRoot\Configure-Defaults.ps1",[ref]$tokens,[ref]$errors)
if($errors){throw 'Parse failure'}
$block=$ast.EndBlock.Statements | Where-Object {$_ -is [Management.Automation.Language.TryStatementAst]} | Select-Object -First 1
$body=$block.Body.Extent.Text
# The other blocks of this script change the PC and must never run here.
if($body -notmatch 'vlc-3\.0\.23' -or $body -match 'OEMInformation|Remove-Bloat|Set-SystemLook|Set-Extras|bcdedit'){throw 'Wrong block selected, nothing was executed'}
& ([scriptblock]::Create($body.Substring(1,$body.Length-2)))
if(!(Microsoft.PowerShell.Management\Test-Path -LiteralPath "$base\State\VLCDefaultsPrepared.txt")){throw 'VLC defaults flow did not complete'}
[xml]$xml=Get-Content "$base\VLC-DefaultAssociations.xml" -Raw
if(@($xml.DefaultAssociations.Association | Where-Object ProgId -like 'VLC.*').Count -ne 14){throw 'Video defaults missing'}
if($xml.DefaultAssociations.Association[0].ProgId -ne 'Photos'){throw 'Existing default was lost'}
# Switched off in the setup: no installer, no new defaults, but the marker that Install-All waits for.
Remove-Item -LiteralPath "$base\State\VLCDefaultsPrepared.txt";Set-Content "$base\State\Skip.txt" 'VLC','Steam' -Encoding UTF8
$global:defaultsTestLaunched=$false;$global:defaultsTestImported=$false
& ([scriptblock]::Create($body.Substring(1,$body.Length-2)))
if($global:defaultsTestLaunched -or $global:defaultsTestImported -or !(Microsoft.PowerShell.Management\Test-Path -LiteralPath "$base\State\VLCDefaultsPrepared.txt")){throw 'VLC was switched off but handled anyway'}
'PASS: production VLC hash selection, mocked launch, 14 video associations, preservation of other defaults and success marker under Windows PowerShell 5.1.'


