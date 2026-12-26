# Switches every resource item on and off in throwaway keys. This PC is not changed.
$ErrorActionPreference='Stop'
$name='CrystalOS-Test-'+[guid]::NewGuid().ToString('N');$user="HKCU:\Software\$name\User";$pc="HKCU:\Software\$name\PC"
$svc="$pc\SYSTEM\CurrentControlSet\Services"
function Get-V($Key,$Name){if(Test-Path -LiteralPath $Key){(Get-Item -LiteralPath $Key).GetValue($Name,$null)}}
function Invoke-Lean([string[]]$Arguments){
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\Set-Lean.ps1" -Root $user -MachineRoot $pc -RegistryOnly @Arguments | Out-Null
    if($LASTEXITCODE){throw "Set-Lean $Arguments : $LASTEXITCODE"}
}
function Get-Picture{ # everything except the own notes
    @(Get-ChildItem -LiteralPath "HKCU:\Software\$name" -Recurse | Where-Object {$_.Name -notlike '*\CrystalOS*'} | ForEach-Object {$k=$_;foreach($n in $k.GetValueNames()){"$($k.Name)|$n|$($k.GetValue($n))|$($k.GetValueKind($n))"}} | Sort-Object) -join "`n"
}
try{
    foreach($s in @('SysMain',2),@('DiagTrack',2),@('WSearch',2),@('Spooler',2),@('MapsBroker',2),@('WerSvc',3),@('InventorySvc',2)){New-Item "$svc\$($s[0])" -Force | Out-Null;New-ItemProperty "$svc\$($s[0])" Start -Value $s[1] -PropertyType DWord | Out-Null}
    New-ItemProperty "$svc\WSearch" DelayedAutostart -Value 1 -PropertyType DWord | Out-Null
    New-Item "$user\Control Panel\Desktop\WindowMetrics" -Force | Out-Null;New-ItemProperty "$user\Control Panel\Desktop\WindowMetrics" MinAnimate -Value '1' | Out-Null
    foreach($v in @("$user\Software\Microsoft\Windows\CurrentVersion\GameDVR",'AppCaptureEnabled'),@("$user\System\GameConfigStore",'GameDVR_Enabled'),@("$user\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",'EnableTransparency')){New-Item $v[0] -Force | Out-Null;New-ItemProperty $v[0] $v[1] -Value 1 -PropertyType DWord | Out-Null}
    $before=Get-Picture
    $ids=@(([IO.File]::ReadAllText("$PSScriptRoot\Lean.json",[Text.Encoding]::UTF8) | ConvertFrom-Json) | ForEach-Object {$_}).Id
    if($ids.Count -ne @($ids | Select-Object -Unique).Count){throw 'Ids must be unique'}
    # Recommended items on, the others stay as they were.
    Invoke-Lean '-Default'
    if((Get-V "$svc\SysMain" Start) -ne 4 -or (Get-V "$svc\DiagTrack" Start) -ne 4){throw 'Recommended services must be off'}
    if((Get-V "$svc\WSearch" Start) -ne 2 -or (Get-V "$svc\Spooler" Start) -ne 2){throw 'Search index and printing must stay on by default'}
    if((Get-V "$pc\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy" LetAppsRunInBackground) -ne 2){throw 'Background apps'}
    # One item off: a second run of the recommendation must not bring it back.
    Invoke-Lean '-Id','Preload','-Off';Invoke-Lean '-Default'
    if((Get-V "$svc\SysMain" Start) -ne 2 -or (Get-V "$pc\Software\CrystalOS\Lean" Preload)){throw 'The choice of the user was overwritten'}
    # Everything on (twice), then everything off: exactly the state of the beginning.
    Invoke-Lean '-Id',($ids -join ','),'-On';Invoke-Lean '-Id',($ids -join ','),'-On'
    if((Get-V "$svc\WSearch" Start) -ne 4 -or (Get-V "$user\Control Panel\Desktop\WindowMetrics" MinAnimate) -ne '0'){throw 'All on'}
    Invoke-Lean '-Id',($ids -join ','),'-Off'
    $after=Get-Picture
    if($after -ne $before){throw "State differs after switching everything off:`n$(Compare-Object ($before -split "`n") ($after -split "`n") | Out-String)"}
    if(@((Get-Item "$pc\Software\CrystalOS\Lean").GetValueNames()).Count){throw 'Notes left behind'}
    # At every hour "now" and the next six hours are inside the active hours.
    foreach($hour in 0..23){
        & "$PSScriptRoot\Set-ActiveHours.ps1" -MachineRoot $pc -Hour $hour;$ux="$pc\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings";$from=Get-V $ux ActiveHoursStart;$to=Get-V $ux ActiveHoursEnd
        if(($to-$from+24)%24 -ne 18){throw "Active hours too long at $hour"}
        foreach($next in 0..6){if((($hour+$next-$from+24)%24) -ge 18){throw "Restart possible at $hour + $next"}}
    }
    foreach($word in 'WinDefend','MpsSvc','wuauserv','HypervisorEnforcedCodeIntegrity','wscsvc'){if((Get-Content "$PSScriptRoot\Lean.json" -Raw) -match $word){throw "Protection must stay untouched: $word"}}
}finally{if(Test-Path "HKCU:\Software\$name"){Remove-Item "HKCU:\Software\$name" -Recurse -Force}}
"PASS: $($ids.Count) resource items switch on and off, previous values return exactly, user choice stays, protection untouched."
