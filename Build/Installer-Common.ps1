# One entry per program for the graphical view: Waiting, Running, Installed, Skipped or Failed.
$SetupApps=@()
# Settings stay at both ends. In between: what is done, then everything that runs right now, then what still waits.
# The array is changed in place and keeps the order in which the programs finished.
function Sort-SetupApps {
    $places=@(for($i=0;$i -lt $SetupApps.Count;$i++){if($SetupApps[$i].Kind -eq 'App'){$i}})
    $list=@($places | ForEach-Object {$SetupApps[$_]})
    $sorted=@($list | Where-Object {$_.State -notin 'Running','Waiting'})+@($list | Where-Object {$_.State -eq 'Running'})+@($list | Where-Object {$_.State -eq 'Waiting'})
    for($i=0;$i -lt $places.Count;$i++){$SetupApps[$places[$i]]=$sorted[$i]}
}
function Write-SetupStatus([string]$Title,[string]$Detail,[string]$Phase='Running',[int]$Completed=0,[int]$Total=13) {
    Sort-SetupApps
    $value=[ordered]@{Title=$Title;Detail=$Detail;Phase=$Phase;Completed=$Completed;Total=$Total;Updated=(Get-Date).ToString('o');Apps=@($SetupApps)}
    $tmp=Join-Path $base 'State\Progress.tmp'
    [IO.File]::WriteAllText($tmp,($value | ConvertTo-Json -Compress),[Text.UTF8Encoding]::new($false))
    # An open editor or the graphical view may hold these files for a moment. That must never stop the setup.
    for($try=0;$try -lt 20;$try++){
        try{Move-Item -LiteralPath $tmp -Destination "$base\State\Progress.json" -Force -ErrorAction Stop;break}
        catch{if($try -eq 19){Write-Host "Fortschritt nicht geschrieben: $($_.Exception.Message)"};Start-Sleep -Milliseconds 50}
    }
    for($try=0;$try -lt 5;$try++){
        try{
            $stream=[IO.File]::Open("$base\Logs\Ablauf.log",'Append','Write','ReadWrite')
            try{$bytes=[Text.Encoding]::UTF8.GetBytes((Get-Date -Format 'HH:mm:ss')+'  '+$Title+' — '+$Detail+"`r`n");$stream.Write($bytes,0,$bytes.Length)}finally{$stream.Dispose()}
            break
        }catch{Start-Sleep -Milliseconds 50}
    }
    $color=switch($Phase){'Complete'{'Green'}'Warning'{'Yellow'}'Attention'{'Yellow'}'Error'{'Red'}default{'Cyan'}}
    Write-Host ("`n[{0}/{1}] {2}" -f $Completed,$Total,$Title) -ForegroundColor $color
    $percent=if($Total -gt 0){[Math]::Min(100,[Math]::Max(0,[int][Math]::Floor(($Completed*100.0)/$Total)))}else{0}
    $filled=[Math]::Floor($percent/5)
    $bar=('[{0}{1}] {2,3} %' -f ('#' * $filled),('-' * (20-$filled)),$percent)
    Write-Host $bar -ForegroundColor $color
    Write-Host $Detail -ForegroundColor Gray
}
function Invoke-SetupStep([string]$Name,[scriptblock]$Action,[int]$Completed=0,[int]$Total=13) {
    Write-SetupStatus $Name 'Einstellungen werden angewendet.' 'Running' $Completed $Total
    try { & $Action | Out-Null; return $true }
    catch { $_ | Out-String | Add-Content "$base\Logs\Anpassungen-Fehler.log"; Write-SetupStatus $Name $_.Exception.Message 'Warning' $Completed $Total; return $false }
}
# The graphical view writes one program name per line. Settings are mandatory and are never looked up here.
function Test-Skip([string]$Name) {
    $file="$base\State\Skip.txt"
    if(!(Test-Path -LiteralPath $file)){return $false}
    return @(Get-Content -LiteralPath $file -Encoding UTF8 -ErrorAction SilentlyContinue) -contains $Name
}
# Names of all installed programs; read once for several checks.
function Get-AppNames {
    $keys=@('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*','HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*','HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*')
    Get-ItemProperty -Path $keys -Name DisplayName -ErrorAction SilentlyContinue | ForEach-Object {$_.DisplayName}
}
function Test-App([string]$Pattern) {
    return @(Get-AppNames | Where-Object {$_ -match $Pattern}).Count -gt 0
}

