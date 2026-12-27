# Packs the USB creator into one file that runs in PowerShell with: irm <address of install.ps1> | iex (not in one line from Windows + R: Defender blocks that)
param(
    [Parameter(Mandatory)][string]$Repository,   # owner/name on GitHub
    [string]$Out="$PSScriptRoot\install.ps1",    # install.sh for the Mac is written next to it
    [string]$Source,                             # only for tests: other address of the releases
    [string]$Self,                               # only for tests: other address of install.ps1
    [string]$SelfMac                             # only for tests: other address of install.sh
)
$ErrorActionPreference='Stop'
if($Repository -notmatch '^[A-Za-z0-9-]+/[A-Za-z0-9._-]+$'){throw 'Repository: owner/name'}
if(!$Source){$Source="https://github.com/$Repository/releases"}
if(!$Self){$Self="https://raw.githubusercontent.com/$Repository/main/install.ps1"}
if(!$SelfMac){$SelfMac=$Self -replace 'install\.ps1$','install.sh'}
foreach($u in $Source,$Self,$SelfMac){if($u -notmatch '^https?://[A-Za-z0-9._:/-]+$'){throw "Address: $u"}}
$using=@();$body=@()
foreach($f in "$PSScriptRoot\..\ModernSetup\Look.cs","$PSScriptRoot\CrystalUsb.cs"){
    foreach($line in [IO.File]::ReadAllLines((Resolve-Path $f).Path,[Text.Encoding]::UTF8)){if($line -match '^using [\w.]+;'){$using+=$line.Trim()}else{$body+=$line}}
}
$code=(($using | Sort-Object -Unique)+$body) -join "`n"
# Plain ASCII: the file survives every way of downloading it. C# reads \uXXXX in its strings.
$code=[regex]::Replace($code,'[^\x00-\x7F]',{param($m)'\u{0:X4}' -f [int]$m.Value[0]})
if($code -match "(?m)^'@"){throw 'Here-string would end early'}
$head=@'
# Crystal OS - USB creator. Start in PowerShell:  irm __SELF__ | iex
# Builds Crystal OS from the original Windows file of Microsoft, asks for a USB stick, erases it and makes it bootable.
$crystalUsb={
    param([string]$File)
    $ErrorActionPreference='Stop'
    # PowerShell also exists for the Mac. There the Mac version takes over.
    if($IsMacOS){& /bin/bash -c 'curl -fsSL __MAC__ | bash';return}
    if($IsLinux){Write-Host 'Dieser Installer laeuft auf Windows und auf dem Mac.';return}
    $me=[Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    # Only administrators may erase a stick. The window needs the PowerShell that comes with Windows.
    if(!$me.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) -or $PSVersionTable.PSVersion.Major -ne 5 -or [Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){
        $what=if($File){'-File "'+$File+'"'}else{'-Command "[Net.ServicePointManager]::SecurityProtocol=[Net.ServicePointManager]::SecurityProtocol -bor 3072; try{irm __SELF__ | iex}catch{Add-Type -AssemblyName System.Windows.Forms;[void][Windows.Forms.MessageBox]::Show(''Crystal OS konnte nicht geladen werden. Bitte die Internetverbindung pruefen und noch einmal starten. ''+$_.Exception.Message,''Crystal OS'')}"'}
        Write-Host 'Crystal OS wird gestartet. Bitte die Frage von Windows bestaetigen.' -ForegroundColor Yellow
        try{Start-Process "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -Verb RunAs -WindowStyle Hidden -ArgumentList ('-NoProfile -ExecutionPolicy Bypass -STA '+$what);Write-Host 'Das Fenster oeffnet sich in wenigen Sekunden.' -ForegroundColor Yellow}catch{Write-Host 'Ohne diese Erlaubnis kann kein USB-Stick erstellt werden.' -ForegroundColor Red}
        return
    }
    try{
        $code=@'
'@
$tail="`n'@`n"+@'
        if(!('DarkCrystal.UsbWindow' -as [type])){Add-Type -TypeDefinition $code -ReferencedAssemblies System,System.Core,System.Drawing,System.Windows.Forms,System.Management,System.Web.Extensions,System.IO.Compression,System.IO.Compression.FileSystem}
        [DarkCrystal.UsbWindow]::Start('__SOURCE__')
    }catch{
        Add-Type -AssemblyName System.Windows.Forms
        [void][Windows.Forms.MessageBox]::Show($_.Exception.Message,'Crystal OS')
    }
}
& $crystalUsb $PSCommandPath
'@
$all=($head+"`n"+$code+$tail).Replace('__MAC__',$SelfMac).Replace('__SELF__',$Self).Replace('__SOURCE__',$Source).Replace("`r`n","`n")
[IO.File]::WriteAllText($Out,$all,(New-Object Text.UTF8Encoding $false))
$errors=$null;[void][Management.Automation.Language.Parser]::ParseInput($all,[ref]$null,[ref]$errors);if($errors.Count){throw "install.ps1: $($errors[0].Message)"}
Write-Output "$Out ($([Math]::Round((Get-Item -LiteralPath $Out).Length/1KB)) KB)"
# The Mac version: one bash file that carries its window. Unix line ends, no BOM.
$read={param($n)[IO.File]::ReadAllText("$PSScriptRoot\mac\$n",[Text.Encoding]::UTF8).Replace("`r`n","`n").Replace([string][char]0xFEFF,'').TrimEnd()}
$html=& $read 'ui.html';$js=& $read 'ui.js';$sh=& $read 'install.template.sh'
if($html -match '(?m)^CRYSTAL_HTML$' -or $js -match '(?m)^CRYSTAL_JS$'){throw 'Here-document would end early'}
$sh=$sh.Replace('__SOURCE__',$Source).Replace('__POWERSHELL__',$Self).Replace('__SELF__',$SelfMac).Replace('__HTML__',$html).Replace('__JS__',$js)
$mac=Join-Path (Split-Path $Out) 'install.sh'
[IO.File]::WriteAllText($mac,$sh+"`n",(New-Object Text.UTF8Encoding $false))
Write-Output "$mac ($([Math]::Round((Get-Item -LiteralPath $mac).Length/1KB)) KB)"
