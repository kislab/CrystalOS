param([string]$SourceDrive = '',[string]$OutputName='CrystalOS11-Final.iso',[switch]$Force)
$ErrorActionPreference = 'Stop'
$media = Join-Path $PSScriptRoot 'Media'
$output = Join-Path (Split-Path $PSScriptRoot) $OutputName
$partial = "$output.partial"
if((Test-Path -LiteralPath $output) -and !$Force){ throw "Output already exists: $output" }
# Without an explicit drive, mount the original Windows.iso next to build.bat.
$mountedSource = $null
if(!$SourceDrive){
    $sourceIso = Join-Path (Split-Path $PSScriptRoot) 'Windows.iso'
    if(!(Test-Path -LiteralPath $sourceIso)){ throw "Source ISO missing: $sourceIso" }
    if(!(Get-DiskImage -ImagePath $sourceIso).Attached){
        Mount-DiskImage -ImagePath $sourceIso -Access ReadOnly | Out-Null
        $mountedSource = $sourceIso
    }
    $SourceDrive = (Get-DiskImage -ImagePath $sourceIso | Get-Volume).DriveLetter + ':\'
}
try {
if(!(Test-Path -LiteralPath "$SourceDrive\sources\install.esd")){throw 'Mounted source ISO missing'}
$expectedMedia = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'Media')).TrimEnd('\')
$resolvedBuild = [IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')
if((Split-Path $expectedMedia -Parent).TrimEnd('\') -ne $resolvedBuild -or (Split-Path $expectedMedia -Leaf) -ne 'Media') {
    throw "Unexpected staging path; mirror operation blocked: $expectedMedia"
}
Write-Output 'Copying Windows installation media...'
& robocopy $SourceDrive $expectedMedia /MIR /XF install.esd install.wim install*.swm /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
if($LASTEXITCODE -ge 8){throw "Robocopy failed: $LASTEXITCODE"}
& "$PSScriptRoot\Set-BootLook.ps1" -Store "$expectedMedia\boot\bcd","$expectedMedia\efi\microsoft\boot\bcd"
& "$PSScriptRoot\Prepare-FastImage.ps1" -SourceEsd "$SourceDrive\sources\install.esd"
& "$PSScriptRoot\ModernSetup\Build-Welcome.ps1"
& "$PSScriptRoot\ModernSetup\Build-Setup.ps1" # before the payload, which contains CrystalBegin.exe
& "$PSScriptRoot\Prepare-Payload.ps1"
& "$PSScriptRoot\Prepare-StorageDrivers.ps1"
& "$PSScriptRoot\Integrate-WinPE.ps1"
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
public static class IsoStreamWriter {
    public static void Write(object source, string path) {
        IStream stream = (IStream)source;
        IntPtr count = Marshal.AllocHGlobal(4);
        byte[] buffer = new byte[4*1024*1024];
        try {
            using(FileStream file = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) {
                while(true) {
                    stream.Read(buffer, buffer.Length, count);
                    int n = Marshal.ReadInt32(count);
                    if(n == 0) break;
                    file.Write(buffer, 0, n);
                }
                file.Flush(true);
            }
        } finally { Marshal.FreeHGlobal(count); }
    }
}
'@
$fsi = New-Object -ComObject IMAPI2FS.MsftFileSystemImage
$fsi.FileSystemsToCreate = 4
$fsi.UDFRevision = 0x102
$fsi.FreeMediaBlocks = 15000000
$fsi.VolumeName = 'WIN_CUSTOM'
$boots = @(); $streams = @()
foreach($entry in @(@{Path='boot\etfsboot.com';Platform=0},@{Path='efi\microsoft\boot\efisys.bin';Platform=239})) {
    $stream = New-Object -ComObject ADODB.Stream
    $stream.Type = 1
    $stream.Open()
    $stream.LoadFromFile((Join-Path $media $entry.Path))
    $boot = New-Object -ComObject IMAPI2FS.BootOptions
    $boot.AssignBootImage($stream)
    $boot.Manufacturer = 'Microsoft'
    $boot.PlatformId = $entry.Platform
    $boot.Emulation = 0
    $boots += [Runtime.InteropServices.DispatchWrapper]::new($boot); $streams += $stream
}
$fsi.BootImageOptionsArray = $boots
Write-Output 'Building UDF ISO with BIOS and UEFI boot entries...'
$fsi.Root.AddTree($media,$false)
$result = $fsi.CreateResultImage()
# Write to a temporary name first: the previous ISO survives any failed build.
if(Test-Path -LiteralPath $partial){ Remove-Item -LiteralPath $partial -Force }
[IsoStreamWriter]::Write($result.ImageStream,$partial)
foreach($stream in $streams){$stream.Close()}
Move-Item -LiteralPath $partial -Destination $output -Force
Get-Item -LiteralPath $output | Select-Object FullName,Length
Get-FileHash -LiteralPath $output -Algorithm SHA256 | Format-List
} finally {
    if($mountedSource){ Dismount-DiskImage -ImagePath $mountedSource | Out-Null }
}

