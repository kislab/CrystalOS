# Draws the start button, the folder icon and the program icon and calculates the start sound. No foreign material.
param([string]$Output=$PSScriptRoot)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$light=[Drawing.Color]::FromArgb(255,227,184)
function New-Ring([int]$Size,[int]$State){ # 0 normal, 1 hover, 2 pressed
    $b=New-Object Drawing.Bitmap $Size,$Size,([Drawing.Imaging.PixelFormat]::Format32bppArgb);$g=[Drawing.Graphics]::FromImage($b);$g.SmoothingMode='AntiAlias';$g.PixelOffsetMode='Half';$g.ScaleTransform($Size/100,$Size/100)
    if($State -eq 1){foreach($i in 1..12){$p=New-Object Drawing.Pen ([Drawing.Color]::FromArgb(9,$light)),(10+$i*2);$g.DrawEllipse($p,20,20,60,60);$p.Dispose()}}
    $fill=New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255,12,12,14));$g.FillEllipse($fill,20,20,60,60)
    foreach($k in 0..71){$a=$k*5;$near=[Math]::Max(0.0,[Math]::Cos(($a+2.5-54)*[Math]::PI/180));$v=.62+.38*$near;if($State -eq 2){$v*=.75}
        $p=New-Object Drawing.Pen ([Drawing.Color]::FromArgb(255,[int](255*$v),[int](227*$v),[int](184*$v))),(6+3*$near);$g.DrawArc($p,20,20,60,60,$a,5.6);$p.Dispose()}
    $g.Dispose();return $b
}
function New-Folder([int]$Size){
    $b=New-Object Drawing.Bitmap $Size,$Size,([Drawing.Imaging.PixelFormat]::Format32bppArgb);$g=[Drawing.Graphics]::FromImage($b);$g.SmoothingMode='AntiAlias';$g.PixelOffsetMode='Half';$g.ScaleTransform($Size/100,$Size/100)
    function Path($x,$y,$w,$h,$r){$p=New-Object Drawing.Drawing2D.GraphicsPath;$p.AddArc($x,$y,2*$r,2*$r,180,90);$p.AddArc($x+$w-2*$r,$y,2*$r,2*$r,270,90);$p.AddArc($x+$w-2*$r,$y+$h-2*$r,2*$r,2*$r,0,90);$p.AddArc($x,$y+$h-2*$r,2*$r,2*$r,90,90);$p.CloseFigure();return ,$p}
    $dark=New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0x9A,0x71,0x38))
    $g.FillPath($dark,(Path 6 16 42 30 6));$g.FillPath($dark,(Path 6 24 88 58 6))
    $front=New-Object Drawing.Drawing2D.LinearGradientBrush (New-Object Drawing.PointF 0,33),(New-Object Drawing.PointF 0,87),([Drawing.Color]::FromArgb(0xF2,0xCB,0x93)),([Drawing.Color]::FromArgb(0xC0,0x90,0x4E))
    $g.FillPath($front,(Path 6 34 88 52 6))
    if($Size -ge 32){$p=New-Object Drawing.Pen ([Drawing.Color]::FromArgb(150,0x55,0x3D,0x1B)),3.2;$g.DrawEllipse($p,41,51,18,18)}
    $g.Dispose();return $b
}
function Save-Icon([scriptblock]$Draw,[string]$File){
    $sizes=16,20,24,32,40,48,64,96,256;$parts=foreach($s in $sizes){$b=& $Draw $s;$m=New-Object IO.MemoryStream
        if($s -ge 256){$b.Save($m,[Drawing.Imaging.ImageFormat]::Png)}else{ # small sizes uncompressed, every program can read them
            $i=New-Object IO.BinaryWriter $m;$i.Write([int]40);$i.Write([int]$s);$i.Write([int](2*$s));$i.Write([int16]1);$i.Write([int16]32);foreach($z in 1..6){$i.Write([int]0)}
            for($y=$s-1;$y -ge 0;$y--){for($x=0;$x -lt $s;$x++){$i.Write([int]$b.GetPixel($x,$y).ToArgb())}}
            $i.Write((New-Object byte[] ([int]([Math]::Ceiling($s/32)*4*$s))));$i.Flush()}
        $b.Dispose();,$m.ToArray()}
    $w=New-Object IO.BinaryWriter ([IO.File]::Create($File));$w.Write([uint16]0);$w.Write([uint16]1);$w.Write([uint16]$sizes.Count);$at=6+16*$sizes.Count
    for($i=0;$i -lt $sizes.Count;$i++){$w.Write([byte]($sizes[$i]%256));$w.Write([byte]($sizes[$i]%256));$w.Write([uint16]0);$w.Write([uint16]1);$w.Write([uint16]32);$w.Write([uint32]$parts[$i].Length);$w.Write([uint32]$at);$at+=$parts[$i].Length}
    foreach($p in $parts){$w.Write([byte[]]$p)};$w.Dispose()
}
# Three states below each other, as StartAllBack expects.
$orb=New-Object Drawing.Bitmap 96,288,([Drawing.Imaging.PixelFormat]::Format32bppArgb);$g=[Drawing.Graphics]::FromImage($orb);foreach($i in 0..2){$r=New-Ring 96 $i;$g.DrawImageUnscaled($r,0,96*$i);$r.Dispose()};$g.Dispose();$orb.Save("$Output\Startknopf.png");$orb.Dispose()
Save-Icon {param($s) New-Folder $s} "$Output\Ordner.ico"
Save-Icon {param($s) New-Ring $s 0} "$Output\CrystalOS.ico"
# Soft bell of three notes, 2.2 seconds, 44.1 kHz stereo.
Add-Type -TypeDefinition @"
using System;using System.IO;
public static class Tone{public static void Write(string file){const int rate=44100;int n=(int)(rate*2.2);using(var w=new BinaryWriter(File.Create(file))){
w.Write(0x46464952);w.Write(36+n*4);w.Write(0x45564157);w.Write(0x20746D66);w.Write(16);w.Write((short)1);w.Write((short)2);w.Write(rate);w.Write(rate*4);w.Write((short)4);w.Write((short)16);w.Write(0x61746164);w.Write(n*4);
double[] f={293.66,440,739.99},s={0,.14,.30},v={.30,.22,.14};
for(int i=0;i<n;i++)for(int c=0;c<2;c++){double t=i/(double)rate,x=0;for(int k=0;k<3;k++){double d=t-s[k];if(d<0)continue;double e=Math.Min(1,d/.03)*Math.Exp(-2.4*d);x+=v[k]*e*(Math.Sin(2*Math.PI*f[k]*(1+(c==0?.0008:-.0008))*d)+.18*Math.Sin(4*Math.PI*f[k]*d)*Math.Exp(-4*d));}
x*=Math.Min(1,(2.2-t)/.4);w.Write((short)(x*22000));}}}}
"@
[Tone]::Write("$Output\Startton.wav")
Get-ChildItem $Output -File | Select-Object Name,Length
