$ErrorActionPreference='Stop'
$folder=Join-Path $PSScriptRoot ('ProcessTests\'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder -Force | Out-Null
@'
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
class Probe {
    static void Main(string[] args) {
        string dir=AppDomain.CurrentDomain.BaseDirectory;
        if(args.Length>0 && args[0]=="--child") { Thread.Sleep(4500); File.WriteAllText(Path.Combine(dir,"child-finished.txt"),"yes");return; }
        File.WriteAllText(Path.Combine(dir,"registration-visible.txt"),"yes");
        Process.Start(new ProcessStartInfo(Path.Combine(dir,"Probe.exe"),"--child") {UseShellExecute=false,CreateNoWindow=true});
    }
}
'@ | Set-Content "$folder\Probe.cs" -Encoding UTF8
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe ("/out:$folder\Probe.exe") "$folder\Probe.cs"
if($LASTEXITCODE){throw 'Probe build failed'}
# Run the real installer loop of Install-All.ps1. The bootstrapper exits at once; its
# child "registers" the app 4.5 seconds later. The runner must wait for that.
$base=$folder;New-Item -ItemType Directory -Path "$folder\Apps","$folder\Logs","$folder\State" -Force | Out-Null
Move-Item "$folder\Probe.exe" "$folder\Apps\Probe.exe"
$source=(Get-Content "$PSScriptRoot\Install-All.ps1" -Raw -Encoding UTF8).Replace("`r`n","`n")
$from=$source.IndexOf('# Several installers run side by side')
$to=$source.IndexOf('if($halt){Write-Active')
if($from -lt 0 -or $to -le $from){throw 'Installer loop not found in Install-All.ps1'}
function Test-App($Pattern) { Test-Path -LiteralPath "$folder\Apps\child-finished.txt" }
function Get-AppNames { if(Test-App){'Probe'} }
function Write-SetupStatus { }
function Test-Skip { $false }
$ordered=@([pscustomobject]@{Name='Probe';Detect='Probe';File='Probe.exe';Arguments='--parent';Completion=$null;CloseProcesses=$null})
$hashes=@([pscustomobject]@{File='Probe.exe';Hash=(Get-FileHash "$folder\Apps\Probe.exe").Hash;Signer=$null})
$rows=@{Probe=[pscustomobject]@{Name='Probe';State='Waiting'}};$results=[Collections.Generic.List[object]]::new()
$first=2;$total=4;$bootStamp='test';$activePath="$folder\State\ActiveInstaller.json"
$watch=[Diagnostics.Stopwatch]::StartNew()
. ([scriptblock]::Create($source.Substring($from,$to-$from)))
if($halt -or $results.Count -ne 1 -or $results[0].Status -ne 'Installed' -or $results[0].ExitCode -ne 0){throw "Wrong result: $halt $($results | Out-String)"}
if(!(Test-App) -or $watch.ElapsedMilliseconds -lt 4000){throw 'Runner returned before the child registered the app'}
if(Test-Path $activePath){throw 'The marker of a running installer was left behind'}
'PASS: the installer loop outlasts a short-lived bootstrapper until its child registers the app; no real installer executed.'
