$ErrorActionPreference = 'Stop'
$buildDir = $PSScriptRoot
$media = Join-Path $buildDir 'Media'
$bootWim = Join-Path $media 'sources\boot.wim'
$wimlib = Join-Path $buildDir 'ModernSetup\Tools\wimlib\wimlib-imagex.exe'
$setupExe = Join-Path $buildDir 'ModernSetup\DarkCrystalSetup.exe'

if (!(Test-Path -LiteralPath $bootWim)) { throw "boot.wim missing: $bootWim" }
if (!(Test-Path -LiteralPath $wimlib)) { throw "wimlib-imagex.exe missing: $wimlib" }
if (!(Test-Path -LiteralPath $setupExe)) { throw "DarkCrystalSetup.exe missing: $setupExe" }

Set-ItemProperty -LiteralPath $bootWim -Name IsReadOnly -Value $false

# 1. Media Tag on ISO root so WinPE finds the USB/DVD media
$mediaModernSetup = Join-Path $media 'ModernSetup'
New-Item -ItemType Directory -Path $mediaModernSetup -Force | Out-Null
Set-Content (Join-Path $mediaModernSetup 'media.tag') 'DARKCRYSTAL_MEDIA_TAG' -Encoding ASCII
Copy-Item $setupExe $mediaModernSetup -Force

# 2. Prepare winpeshl.ini for WinPE auto-launch
$tempDir = Join-Path $env:TEMP "WinPE_Inject_$([Guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null

try {
    $winpeshl = Join-Path $tempDir 'winpeshl.ini'
    @'
[LaunchApps]
X:\ModernSetup\DarkCrystalSetup.exe
'@ | Set-Content $winpeshl -Encoding ASCII

    $cmdFile = Join-Path $tempDir 'wim-commands.txt'
    # Format for wimlib update commands
    $wimCommands = @(
        "add `"$setupExe`" /ModernSetup/DarkCrystalSetup.exe",
        "add `"$winpeshl`" /Windows/System32/winpeshl.ini"
    )
    
    $peDrivers = Join-Path $media '$WinPEDriver$'
    if (Test-Path -LiteralPath $peDrivers) {
        $wimCommands += "add `"$peDrivers`" /WinPE-Drivers"
    }
    
    $wimCommands | Set-Content $cmdFile -Encoding ASCII

    Write-Output "Injecting DarkCrystalSetup and winpeshl.ini into boot.wim (Image 2)..."
    Get-Content $cmdFile | & $wimlib update $bootWim 2
    if ($LASTEXITCODE -ne 0) { throw "wimlib update failed with code $LASTEXITCODE" }

    Write-Output "Verifying injection in boot.wim..."
    & $wimlib dir $bootWim 2 --path=/ModernSetup/DarkCrystalSetup.exe | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "DarkCrystalSetup.exe not found in boot.wim index 2" }

    & $wimlib dir $bootWim 2 --path=/Windows/System32/winpeshl.ini | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "winpeshl.ini not found in boot.wim index 2" }

    Write-Output "WinPE integration verified successfully."
} finally {
    $resolvedTemp=(Get-Item -LiteralPath $tempDir).FullName
    $tempRoot=(Get-Item -LiteralPath $env:TEMP).FullName
    if((Split-Path $resolvedTemp -Parent) -ne $tempRoot -or (Split-Path $resolvedTemp -Leaf) -notmatch '^WinPE_Inject_[0-9a-f]{32}$'){throw 'Unexpected temporary folder; cleanup blocked'}
    Remove-Item -LiteralPath $resolvedTemp -Recurse -Force
}

