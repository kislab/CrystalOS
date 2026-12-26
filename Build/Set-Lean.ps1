# Resource savings of CrystalOS (list: Lean.json). Every item can be switched on and off on its own.
# Before a change the previous values are stored under Software\CrystalOS\Lean; -Off brings exactly these back.
# The entry in that key is also what the window "Crystal OS" shows as switched on.
# Never touched: virus protection, firewall, Windows Update and memory integrity.
#   -Default          recommended items, once per PC and once per user
#   -Id A,B -On|-Off  single items
#   -Part             Machine needs administrator rights, User only changes the current account
param([string]$Id,[switch]$On,[switch]$Off,[switch]$Default,[ValidateSet('Both','Machine','User')][string]$Part='Both',
    [string]$Root='HKCU:',[string]$MachineRoot='HKLM:',[switch]$RegistryOnly)
$ErrorActionPreference='Stop'
if(@($On,$Off,$Default | Where-Object {$_}).Count -ne 1){throw 'Genau eines angeben: -On, -Off oder -Default.'}
[object[]]$items=[IO.File]::ReadAllText("$PSScriptRoot\Lean.json",[Text.Encoding]::UTF8) | ConvertFrom-Json
$problems=[Collections.Generic.List[string]]::new()
function Get-Raw([string]$Key,[string]$Name){
    if(!(Test-Path -LiteralPath $Key)){return $null}
    return (Get-Item -LiteralPath $Key).GetValue($Name,$null)
}
function Set-Raw([string]$Key,[string]$Name,$Value){
    if($null -eq $Value){if(Test-Path -LiteralPath $Key){Remove-ItemProperty -LiteralPath $Key -Name $Name -ErrorAction SilentlyContinue};return}
    if(!(Test-Path -LiteralPath $Key)){New-Item -Path $Key -Force | Out-Null}
    New-ItemProperty -LiteralPath $Key -Name $Name -Value $Value -PropertyType $(if($Value -is [string]){'String'}else{'DWord'}) -Force | Out-Null
}
function Set-ServiceStart([string]$Name,[int]$Start,[bool]$Delayed){
    if($RegistryOnly){Set-Raw "$MachineRoot\SYSTEM\CurrentControlSet\Services\$Name" 'Start' $Start;return}
    $word=switch($Start){2{if($Delayed){'delayed-auto'}else{'auto'}}3{'demand'}4{'disabled'}default{throw "Unbekannte Startart $Start"}}
    & "$env:WINDIR\System32\sc.exe" config $Name start= $word | Out-Null
    if($LASTEXITCODE -ne 0){throw "Dienst $Name (Code $LASTEXITCODE)"}
    # A service that does not stop in time is gone after the next start.
    if($Start -eq 4){& "$env:WINDIR\System32\sc.exe" stop $Name | Out-Null}elseif($Start -eq 2){& "$env:WINDIR\System32\sc.exe" start $Name | Out-Null}
    $global:LASTEXITCODE=0
}
function Get-TaskEnabled([string]$Path){
    $cut=$Path.LastIndexOf('\')+1
    $task=Get-ScheduledTask -TaskPath $Path.Substring(0,$cut) -TaskName $Path.Substring($cut) -ErrorAction SilentlyContinue
    if($task){return $task.State -ne 'Disabled'}
}
function Set-TaskEnabled([string]$Path,[bool]$Enabled){
    $cut=$Path.LastIndexOf('\')+1;$place=@{TaskPath=$Path.Substring(0,$cut);TaskName=$Path.Substring($cut)}
    if($Enabled){Enable-ScheduledTask @place | Out-Null}else{Disable-ScheduledTask @place | Out-Null}
}
# The active hours of Windows Update move along with the clock (Set-ActiveHours.ps1), four times a day is enough for 18 hours.
function Set-RollingHours([bool]$Enabled){
    $task='CrystalOS-Aktive-Stunden'
    if(!$Enabled){if(Get-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue){Unregister-ScheduledTask -TaskName $task -Confirm:$false};return}
    $action=New-ScheduledTaskAction -Execute "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -Argument ('-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File "'+$PSScriptRoot+'\Set-ActiveHours.ps1"')
    $times=@(New-ScheduledTaskTrigger -AtStartup)+@(1,7,13,19 | ForEach-Object {New-ScheduledTaskTrigger -Daily -At ([datetime]::Today.AddHours($_))})
    $settings=New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 5)
    Register-ScheduledTask -TaskName $task -Action $action -Trigger $times -Settings $settings -User 'S-1-5-18' -RunLevel Highest -Force | Out-Null
    & "$PSScriptRoot\Set-ActiveHours.ps1"
}
function Switch-Part($Item,[bool]$Save,[string]$Side){
    $hive=if($Side -eq 'Machine'){$MachineRoot}else{$Root}
    $store="$hive\Software\CrystalOS\Lean"
    $kept=Get-Raw $store $Item.Id
    if($Save -eq [bool]$kept){return} # already in this state
    $values=@($Item.$Side | Where-Object {$_})
    $services=@();$tasks=@();$hibernate=$false;$roll=$Side -eq 'Machine' -and $Item.Roll -and !$RegistryOnly
    if($Side -eq 'Machine'){$services=@($Item.Services | Where-Object {$_});if(!$RegistryOnly){$tasks=@($Item.Tasks | Where-Object {$_})};$hibernate=[bool]$Item.Hibernate}
    if($Save){
        $old=[ordered]@{Values=@();Services=@();Tasks=@();Hibernate=$null}
        foreach($v in $values){$before=if($v.PSObject.Properties['Normal']){$v.Normal}else{Get-Raw "$hive\$($v.Key)" $v.Name};$old.Values+=@{Key=$v.Key;Name=$v.Name;Old=$before}}
        foreach($s in $services){
            $key="$MachineRoot\SYSTEM\CurrentControlSet\Services\$s";$start=Get-Raw $key 'Start'
            if($null -ne $start){$old.Services+=@{Name=$s;Start=$start;Delayed=((Get-Raw $key 'DelayedAutostart') -eq 1)}}
        }
        foreach($t in $tasks){$state=Get-TaskEnabled $t;if($null -ne $state){$old.Tasks+=@{Path=$t;Enabled=$state}}}
        if($hibernate){$old.Hibernate=((Get-Raw "$MachineRoot\SYSTEM\CurrentControlSet\Control\Power" 'HibernateEnabled') -eq 1)}
        # Written first: whatever happens next, the way back is known.
        Set-Raw $store $Item.Id ($old | ConvertTo-Json -Depth 5 -Compress)
        foreach($v in $values){Set-Raw "$hive\$($v.Key)" $v.Name $v.Value}
        foreach($s in $old.Services){try{Set-ServiceStart $s.Name 4 $false}catch{$problems.Add("$($Item.Title): $($_.Exception.Message)")}}
        foreach($t in $old.Tasks){if($t.Enabled){try{Set-TaskEnabled $t.Path $false}catch{$problems.Add("$($Item.Title): $($t.Path)")}}}
        if($hibernate -and !$RegistryOnly){& "$env:WINDIR\System32\powercfg.exe" /hibernate off | Out-Null}
        if($roll){Set-RollingHours $true}
    }else{
        $old=$kept | ConvertFrom-Json;$before=$problems.Count
        if($roll){Set-RollingHours $false} # first, otherwise it could overwrite the restored hours
        foreach($v in @($old.Values | Where-Object {$_})){Set-Raw "$hive\$($v.Key)" $v.Name $v.Old}
        foreach($s in @($old.Services | Where-Object {$_})){try{Set-ServiceStart $s.Name $s.Start $s.Delayed}catch{$problems.Add("$($Item.Title): $($_.Exception.Message)")}}
        foreach($t in @($old.Tasks | Where-Object {$_})){if($t.Enabled -and !$RegistryOnly){try{Set-TaskEnabled $t.Path $true}catch{$problems.Add("$($Item.Title): $($t.Path)")}}}
        if($old.Hibernate -and !$RegistryOnly){& "$env:WINDIR\System32\powercfg.exe" /hibernate on | Out-Null}
        # The stored values stay until everything is back, so it can be tried again.
        if($problems.Count -eq $before){Set-Raw $store $Item.Id $null}
    }
}
$wanted=if($Default){@($items | Where-Object Default)}else{
    $ids=@($Id -split ',' | ForEach-Object {$_.Trim()} | Where-Object {$_})
    foreach($name in $ids){if($items.Id -notcontains $name){throw "Unbekannter Punkt: $name"}}
    @($items | Where-Object {$ids -contains $_.Id})
}
foreach($side in 'Machine','User'){
    if($Part -ne 'Both' -and $Part -ne $side){continue}
    $own=$(if($side -eq 'Machine'){$MachineRoot}else{$Root})+'\Software\CrystalOS'
    if($Default -and (Get-Raw $own 'LeanDone') -eq 1){continue} # the choice of the user stays
    foreach($item in $wanted){
        $has=if($side -eq 'User'){[bool]$item.User}else{[bool]($item.Machine -or $item.Services -or $item.Hibernate)}
        if($has){try{Switch-Part $item (!$Off) $side}catch{$problems.Add("$($item.Title): $($_.Exception.Message)")}}
    }
    if($Default){Set-Raw $own 'LeanDone' 1}
}
if($problems.Count){
    $text='Nicht alles ließ sich umstellen: '+($problems -join '; ')
    if($Default){Write-Warning $text}else{[Console]::Error.WriteLine($text);exit 3}
}
Write-Output 'Ressourcen-Einstellungen angewendet.'
exit 0
