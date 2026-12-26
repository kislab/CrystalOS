$ErrorActionPreference = 'Stop'
$zig = Join-Path $PSScriptRoot 'Tools\zig\zig-x86_64-windows-0.15.2\zig.exe'
if (!(Test-Path -LiteralPath $zig)) { throw "Zig compiler missing at: $zig" }

$source = Join-Path $PSScriptRoot 'Setup.cpp'
$output = Join-Path $PSScriptRoot 'DarkCrystalSetup.exe'

Write-Output 'Compiling DarkCrystalSetup.exe with Zig...'
& $zig c++ -target x86_64-windows-gnu -O2 -municode $source -o $output -lgdiplus -lgdi32 -luser32 -lkernel32 -ladvapi32 -lole32 -loleaut32 -luuid -lcomctl32
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with code $LASTEXITCODE" }

# Small starter for the first start of the installed Windows. It needs no further files.
& $zig c++ -target x86_64-windows-gnu -O2 -municode -static '-Wl,--subsystem,windows' (Join-Path $PSScriptRoot 'Begin.cpp') -o (Join-Path $PSScriptRoot 'CrystalBegin.exe') -lgdiplus -lgdi32 -luser32 -lkernel32 -ladvapi32 -lshell32 -lole32
if ($LASTEXITCODE -ne 0) { throw "Compilation of CrystalBegin.exe failed with code $LASTEXITCODE" }

Write-Output "Successfully built $output"
Get-Item -LiteralPath $output | Select-Object Name, Length, LastWriteTime


