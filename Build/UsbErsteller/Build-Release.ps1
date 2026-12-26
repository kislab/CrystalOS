# Builds what goes to GitHub, from the finished folder "Media":
#   CrystalOS-Teile.zip    own and free parts for the USB creator (no Windows, no programs of other makers)
#   CrystalOS-Update.zip   the same programs and scripts for PCs that already run Crystal OS
#   CrystalOS-Zusatz.zip   PRIVATE, next to the ISO: pointer packs and the driver that may not be published
# First step before a new build: -Version 2026.12.26.1 -Repository owner/name -Prepare
param([string]$Version,[string]$Repository,[string]$Source,[switch]$Prepare,[string]$Out,[string]$Private)
$ErrorActionPreference='Stop'
$build=Split-Path $PSScriptRoot;$root=Split-Path $build;$plain=New-Object Text.UTF8Encoding $false
if(!$Out){$Out=Join-Path $root 'GitHub-Release'};if(!$Private){$Private=Join-Path $root 'CrystalOS-Zusatz.zip'}
if($Prepare){
    if($Version -notmatch '^\d{4}\.\d{1,2}\.\d{1,2}\.\d{1,3}$'){throw 'Version: year.month.day.number'}
    if(!$Source){if($Repository -notmatch '^[A-Za-z0-9-]+/[A-Za-z0-9._-]+$'){throw 'Repository: owner/name'};$Source="https://github.com/$Repository/releases"}
    [IO.File]::WriteAllText("$build\Version.json",([ordered]@{version=$Version;source=$Source}|ConvertTo-Json -Compress),$plain);"Version $Version, $Source";return
}
Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
$media=Join-Path $build 'Media';$setup='sources/$OEM$/$1/CustomSetup/'
$own=[IO.File]::ReadAllText("$build\Version.json")|ConvertFrom-Json;$Version=$own.version
# Only packs whose licence allows to pass them on (MIT).
$free='macos_cursors_for_windows_by_antiden_dblsn0e'
$payload=(Join-Path $media $setup.Replace('/','\')).TrimEnd('\')
if((Get-FileHash -LiteralPath "$payload\Version.json").Hash -ne (Get-FileHash -LiteralPath "$build\Version.json").Hash){throw 'The folder Media is older than Version.json. Build first.'}
$files=@(Get-ChildItem -LiteralPath "$media\ModernSetup","$media\sources\`$OEM`$" -Recurse -File -Force)+@(Get-Item -LiteralPath "$media\Autounattend.xml")
$public=@{};$secret=@{}
foreach($f in $files){
    $name=$f.FullName.Substring($media.Length+1).Replace('\','/');$in=if($name.StartsWith($setup)){$name.Substring($setup.Length)}else{''}
    if($in -like 'Apps/*' -or $in -in 'Installer-Hashes.json','Schemes.json'){continue}
    if($name.StartsWith('sources/$OEM$/$1/Drivers/') -or ($in -like 'Cursors/*' -and $in -notlike "Cursors/$free/*")){$secret[$name]=$f.FullName}else{$public[$name]=$f.FullName}
}
foreach($f in Get-ChildItem -LiteralPath "$media\`$WinPEDriver`$" -Recurse -File){$secret[$f.FullName.Substring($media.Length+1).Replace('\','/')]=$f.FullName}
$secret[$setup+'Schemes.json']="$payload\Schemes.json"
$temp=Join-Path $env:TEMP "CrystalRelease_$([Guid]::NewGuid().ToString('N'))";New-Item -ItemType Directory $temp | Out-Null
function Write-Zip($file,$list){
    if(Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file -Force}
    $z=[IO.Compression.ZipFile]::Open($file,'Create')
    try{foreach($k in ($list.Keys|Sort-Object)){[void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z,$list[$k],$k,'Optimal')}}finally{$z.Dispose()}
}
try{
    New-Item -ItemType Directory -Path $Out -Force | Out-Null
    Get-ChildItem -LiteralPath $Out -File | Where-Object Name -match '^CrystalOS-(Teile|Update)\.(zip|json)$' | Remove-Item -Force
    [object[]]$schemes=[IO.File]::ReadAllText("$payload\Schemes.json")|ConvertFrom-Json
    [object[]]$some=@($schemes|Where-Object {$_.Source -like "$free\*"});if(!$some.Count){throw 'No free pointer pack found'}
    [IO.File]::WriteAllText("$temp\Schemes.json",(ConvertTo-Json $some -Depth 5),(New-Object Text.UTF8Encoding $true));$public[$setup+'Schemes.json']="$temp\Schemes.json"
    [object[]]$apps=[IO.File]::ReadAllText("$build\Apps.json")|ConvertFrom-Json;$links=[IO.File]::ReadAllText("$PSScriptRoot\Quellen.json")|ConvertFrom-Json
    $list=foreach($a in $apps){$l=$links.($a.File);if(!$l){throw "No address for $($a.File)"};[ordered]@{name=$a.Name;file=$a.File;url=$l.url;signer=$l.signer;size=(Get-Item -LiteralPath "$payload\Apps\$($a.File)").Length}}
    [IO.File]::WriteAllText("$temp\apps.json",(ConvertTo-Json @($list) -Depth 3),$plain)
    [IO.File]::WriteAllText("$temp\winpeshl.ini","[LaunchApps]`r`nX:\ModernSetup\DarkCrystalSetup.exe`r`n",[Text.Encoding]::ASCII)
    $all=@{'apps.json'="$temp\apps.json";'windows.json'="$PSScriptRoot\Windows.json";'boot/winpeshl.ini'="$temp\winpeshl.ini";'boot/DarkCrystalSetup.exe'="$build\ModernSetup\DarkCrystalSetup.exe"}
    foreach($k in $public.Keys){$all["media/$k"]=$public[$k]}
    foreach($f in Get-ChildItem "$build\ModernSetup\Tools\wimlib" -File | Where-Object {$_.Name -match '^(COPYING.*\.txt|README\.txt|wimlib-imagex\.exe|libwim-15\.dll)$'}){$all["tools/wimlib/$($f.Name)"]=$f.FullName}
    $update=@{};foreach($k in $public.Keys){if($k.StartsWith($setup)){$in=$k.Substring($setup.Length);if($in -notlike 'Cursors/*' -and $in -notin 'Schemes.json','CrystalOS.scr'){$update[$in]=$public[$k]}}}
    # Nothing foreign and nothing personal may slip in.
    $trace=@("Users\$env:USERNAME\",$env:COMPUTERNAME,"$root\",'@gmail') | Where-Object {$_ -and $_.Length -gt 3}
    foreach($k in $all.Keys){
        if($k -match '\.(msi|sys|cat|esd|wim|swm|iso)$'){throw "Not allowed in the public package: $k"}
        if($k -notlike 'tools/*' -and $k -match '\.(ps1|json|xml|cmd|ini|txt|inf|exe|scr|dll)$'){
            $text=[Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes($all[$k])).Replace([string][char]0,'')
            foreach($word in $trace){if($text.IndexOf($word,[StringComparison]::OrdinalIgnoreCase) -ge 0){throw "Personal trace '$word' in $k"}}
        }
    }
    foreach($kind in @('CrystalOS-Teile',$all),@('CrystalOS-Update',$update)){
        $file=Join-Path $Out "$($kind[0]).zip";Write-Zip $file $kind[1]
        [IO.File]::WriteAllText((Join-Path $Out "$($kind[0]).json"),([ordered]@{version=$Version;tag="v$Version";name="$($kind[0]).zip";size=(Get-Item -LiteralPath $file).Length;sha256=(Get-FileHash -LiteralPath $file).Hash}|ConvertTo-Json),$plain)
        "$($kind[0]).zip: $($kind[1].Count) Dateien, $([math]::Round((Get-Item -LiteralPath $file).Length/1MB,1)) MB"
    }
    Write-Zip $Private $secret;"$Private (privat): $($secret.Count) Dateien, $([math]::Round((Get-Item -LiteralPath $Private).Length/1MB,1)) MB"
}finally{Remove-Item -LiteralPath $temp -Recurse -Force}
