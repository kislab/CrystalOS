# Compiles the own mod "Crystal OS Explorer" with the compiler that comes with Windhawk, using the same
# options as Windhawk itself, and writes the new checksums to Mods.json. Nothing is installed.
param([string]$Windhawk="$env:ProgramFiles\Windhawk")
$ErrorActionPreference='Stop'
$id='local@crystal-os-explorer';$folder="$PSScriptRoot\Windhawk";$source="$folder\$id.wh.cpp";$library="$folder\$id.dll"
$compiler="$Windhawk\Compiler\bin\clang++.exe"
$engine=Get-ChildItem "$Windhawk\Engine\*\64\windhawk.lib" | Sort-Object FullName | Select-Object -Last 1
if(!(Test-Path -LiteralPath $compiler) -or !$engine){throw 'Der Compiler von Windhawk fehlt.'}
$text=[IO.File]::ReadAllText($source)
$version=[regex]::Match($text,'(?m)^// @version\s+(\S+)').Groups[1].Value
$options=[regex]::Match($text,'(?m)^// @compilerOptions\s+(.+?)\s*$').Groups[1].Value
$answers=Join-Path $env:TEMP "crystal-mod-$([guid]::NewGuid().ToString('N')).txt"
$temporary="$library.new"
function Quote([string]$Path){'"'+$Path.Replace('\','/')+'"'}
$lines='-std=c++23','-O2','-shared','-DUNICODE','-D_UNICODE','-DWINVER=0x0A00','-D_WIN32_WINNT=0x0A00','-D_WIN32_IE=0x0A00','-DNTDDI_VERSION=0x0A000008',
    '-D__USE_MINGW_ANSI_STDIO=0','-DWH_MOD',"-DWH_MOD_ID=L\`"$id\`"","-DWH_MOD_VERSION=L\`"$version\`"",(Quote $engine.FullName),'-x','c++',(Quote $source),
    '-include','windhawk_api.h','-target','x86_64-w64-mingw32','-Wl,--export-all-symbols','-o',(Quote $temporary),$options
try{
    [IO.File]::WriteAllLines($answers,[string[]]$lines)
    & $compiler "@$answers"
    if($LASTEXITCODE){throw "Compiler: $LASTEXITCODE"}
    Move-Item -LiteralPath $temporary -Destination $library -Force
}finally{foreach($f in $answers,$temporary){if(Test-Path -LiteralPath $f){Remove-Item -LiteralPath $f}}}
$list=[IO.File]::ReadAllText("$folder\Mods.json")
foreach($file in "$id.dll","$id.wh.cpp"){
    $hash=(Get-FileHash -LiteralPath "$folder\$file").Hash
    $pattern='("File":\s*"'+[regex]::Escape($file)+'",\s*"Hash":\s*")[0-9A-F]*"'
    if(![regex]::IsMatch($list,$pattern)){throw "$file fehlt in Mods.json"}
    $list=[regex]::Replace($list,$pattern,('${1}'+$hash+'"'))
}
[IO.File]::WriteAllText("$folder\Mods.json",$list)
"$id $version, $((Get-Item -LiteralPath $library).Length) Bytes"
