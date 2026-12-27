# The entry for the Chrome design: right number, right file, may run twice, foreign entries survive. Uses a key of its own.
$ErrorActionPreference='Stop'
$root="HKCU:\Software\CrystalTest-$([Guid]::NewGuid().ToString('N'))";$crx="$PSScriptRoot\Extras\CrystalOS-Chrome.crx"
try{
    New-Item "$root\fremd" -Force | Out-Null
    1..2 | ForEach-Object {& "$PSScriptRoot\Set-ChromeLook.ps1" -Root $root -File $crx}
    $keys=@(Get-ChildItem $root | ForEach-Object PSChildName);if($keys.Count -ne 2 -or $keys -notcontains 'fremd'){throw "Entries: $($keys -join ', ')"}
    $id=@($keys | Where-Object {$_ -ne 'fremd'})[0];$v=Get-ItemProperty "$root\$id"
    # The number is the fingerprint of the key inside the signed file.
    $x=[IO.File]::ReadAllBytes($crx);$i=0;for($k=12;$k -lt 600;$k++){if($x[$k] -eq 0x30 -and $x[$k+1] -eq 0x82 -and $x[$k+4] -eq 0x30){$i=$k;break}}
    $h=[Security.Cryptography.SHA256]::Create().ComputeHash($x,$i,4+256*$x[$i+2]+$x[$i+3]);$real=-join($h[0..15] | ForEach-Object {[char](97+($_ -shr 4));[char](97+($_ -band 15))})
    if($id -ne $real){throw "$id does not belong to the file ($real)"}
    $m=[IO.File]::ReadAllText("$PSScriptRoot\Chrome-Design\manifest.json") | ConvertFrom-Json;if($v.path -ne $crx -or $v.version -ne $m.version){throw 'Path or version'}
    if(@($m.PSObject.Properties.Name | Where-Object {$_ -notin 'manifest_version','name','description','version','theme'}).Count){throw 'The design may only hold colours'}
    try{& "$PSScriptRoot\Set-ChromeLook.ps1" -Root $root -File "$PSScriptRoot\fehlt.crx";throw 'missing file accepted'}catch{if($_.Exception.Message -notlike '*fehlt.'){throw}}
}finally{Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue}
Write-Output 'PASS: Chrome design entry matches the signed file, runs twice, foreign entries survive, only colours inside.'