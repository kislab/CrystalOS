# Repacks Windows 11 Home from the strongly compressed install.esd into a WIM that unpacks much faster.
# The result is cached and only rebuilt when the original image changes.
param([Parameter(Mandatory)][string]$SourceEsd)
$ErrorActionPreference='Stop'
$edition='Windows 11 Home'
$wimlib=Join-Path $PSScriptRoot 'ModernSetup\Tools\wimlib\wimlib-imagex.exe'
$cache=Join-Path $PSScriptRoot 'FastImage'
$wim=Join-Path $cache 'install.wim'
$stamp=Join-Path $cache 'source.txt'
$item=Get-Item -LiteralPath $SourceEsd
$key="$($item.Length)|$($item.LastWriteTimeUtc.Ticks)|$edition"
New-Item -ItemType Directory -Path $cache -Force | Out-Null
if(!(Test-Path -LiteralPath $wim) -or !(Test-Path -LiteralPath $stamp) -or (Get-Content -LiteralPath $stamp -Raw).Trim() -ne $key){
    Write-Output "Repacking $edition for fast installation (takes a few minutes, only once)..."
    if(Test-Path -LiteralPath "$wim.partial"){Remove-Item -LiteralPath "$wim.partial" -Force}
    & $wimlib export $SourceEsd $edition "$wim.partial" --compress=LZX --check | Out-Null
    if($LASTEXITCODE -ne 0){throw "Image export failed: $LASTEXITCODE"}
    Move-Item -LiteralPath "$wim.partial" -Destination $wim -Force
    Set-Content -LiteralPath $stamp $key
}
# In parts below 4 GB, so that the files of the ISO fit on a FAT32 stick, the only format every PC starts from.
$splitStamp=Join-Path $cache 'split.txt';$splitKey="$key|$((Get-Item -LiteralPath $wim).Length)|3800"
if(!(Test-Path -LiteralPath $splitStamp) -or (Get-Content -LiteralPath $splitStamp -Raw).Trim() -ne $splitKey -or !(Test-Path -LiteralPath (Join-Path $cache 'install.swm'))){
    Write-Output 'Splitting the image...'
    Get-ChildItem -LiteralPath $cache -Filter 'install*.swm' -File | Remove-Item -Force
    & $wimlib split $wim (Join-Path $cache 'install.swm') 3800 --check | Out-Null
    if($LASTEXITCODE -ne 0){throw "Image split failed: $LASTEXITCODE"}
    Set-Content -LiteralPath $splitStamp $splitKey
}
$sources=Join-Path $PSScriptRoot 'Media\sources'
foreach($file in @(Get-ChildItem -LiteralPath $sources -File | Where-Object {$_.Name -match '^install\d*\.(wim|esd|swm)$'})){Set-ItemProperty -LiteralPath $file.FullName -Name IsReadOnly -Value $false;Remove-Item -LiteralPath $file.FullName -Force}
$parts=@(Get-ChildItem -LiteralPath $cache -Filter 'install*.swm' -File)
if($parts.Count -lt 2 -or @($parts | Where-Object Length -gt 4294967295).Count){throw 'Unexpected image parts'}
foreach($part in $parts){
    # A hard link needs no second copy; fall back to copying on file systems without links.
    $target=Join-Path $sources $part.Name
    try{New-Item -ItemType HardLink -Path $target -Target $part.FullName -ErrorAction Stop | Out-Null}catch{Copy-Item -LiteralPath $part.FullName -Destination $target}
}
Write-Output "$edition is ready in $($parts.Count) parts ($([math]::Round(($parts | Measure-Object Length -Sum).Sum/1GB,2)) GB)."
