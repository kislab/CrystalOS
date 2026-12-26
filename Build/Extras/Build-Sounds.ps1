# Calculates the system sounds from the same soft bell as Startton.wav (Build-Extras.ps1). No foreign material.
param([string]$Output=(Join-Path $PSScriptRoot 'Klang'))
$ErrorActionPreference='Stop'
New-Item -ItemType Directory -Path $Output -Force | Out-Null
Add-Type -TypeDefinition @"
using System;using System.IO;
public static class Bell{public static void Write(string file,double length,double decay,double[] f,double[] s,double[] v){const int rate=44100;int n=(int)(rate*length);using(var w=new BinaryWriter(File.Create(file))){
w.Write(0x46464952);w.Write(36+n*4);w.Write(0x45564157);w.Write(0x20746D66);w.Write(16);w.Write((short)1);w.Write((short)2);w.Write(rate);w.Write(rate*4);w.Write((short)4);w.Write((short)16);w.Write(0x61746164);w.Write(n*4);
for(int i=0;i<n;i++)for(int c=0;c<2;c++){double t=i/(double)rate,x=0;for(int k=0;k<f.Length;k++){double d=t-s[k];if(d<0)continue;double e=Math.Min(1,d/.012)*Math.Exp(-decay*d);x+=v[k]*e*(Math.Sin(2*Math.PI*f[k]*(1+(c==0?.0008:-.0008))*d)+.18*Math.Sin(4*Math.PI*f[k]*d)*Math.Exp(-4*d));}
x*=Math.Min(1,(length-t)/.15);w.Write((short)(Math.Max(-1,Math.Min(1,x))*22000));}}}}
"@
# Notes of the start sound: D4 293.66, A4 440, D5 587.33, F#5 739.99. Rising is good news, falling is a problem.
$sounds=[ordered]@{
    Hinweis   =@(0.9,5.0,@(587.33),@(0.0),@(.26))
    Meldung   =@(1.3,3.8,@(440,739.99),@(0,.11),@(.24,.18))
    Nachricht =@(0.8,6.0,@(739.99,880),@(0,.08),@(.17,.17))
    Warnung   =@(1.1,4.5,@(440,440),@(0,.17),@(.26,.22))
    Fehler    =@(1.3,3.6,@(293.66,220),@(0,.15),@(.30,.32))
    Frage     =@(1.2,4.0,@(293.66,587.33),@(0,.12),@(.24,.20))
    An        =@(0.8,6.0,@(293.66,440),@(0,.09),@(.24,.22))
    Ab        =@(0.8,6.0,@(440,293.66),@(0,.09),@(.22,.24))
    Papierkorb=@(0.8,8.0,@(880,587.33,440),@(0,.06,.12),@(.12,.16,.18))
}
foreach($name in $sounds.Keys){$x=$sounds[$name];[Bell]::Write("$Output\$name.wav",$x[0],$x[1],[double[]]$x[2],[double[]]$x[3],[double[]]$x[4])}
Get-ChildItem $Output -Filter *.wav | Select-Object Name,Length
