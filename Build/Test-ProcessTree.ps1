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
# Run the real wait section of Install-All.ps1. The bootstrapper exits at once; its
# child "registers" the app 4.5 seconds later. The runner must wait for that.
$source=(Get-Content "$PSScriptRoot\Install-All.ps1" -Raw -Encoding UTF8).Replace("`r`n","`n")
$from=$source.IndexOf('# Start and wait')
$to=$source.IndexOf('# Some silent installers start')
if($from -lt 0 -or $to -le $from){throw 'Wait section not found in Install-All.ps1'}
function Test-App($Pattern) { Test-Path -LiteralPath "$folder\child-finished.txt" }
function Write-SetupStatus { }
function Test-Skip { $false }
$app=[pscustomobject]@{Name='Probe';Detect='Probe';Completion=$null;CloseProcesses=$null}
$apps=@($app);$process=$null;$results=@();$exe="$folder\Probe.exe";$arguments='--parent';$code=$null
$watch=[Diagnostics.Stopwatch]::StartNew()
. ([scriptblock]::Create($source.Substring($from,$to-$from)))
if($code -ne 0){throw "Exit code of the bootstrapper was lost: '$code'"}
if(!(Test-Path "$folder\child-finished.txt") -or $watch.ElapsedMilliseconds -lt 4500){throw 'Runner returned before the child registered the app'}
'PASS: the installer loop outlasts a short-lived bootstrapper until its child registers the app; no real installer executed.'