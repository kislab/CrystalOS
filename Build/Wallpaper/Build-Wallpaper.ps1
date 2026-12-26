# PNG on purpose: JPEG removes the fine noise and shows colour rings in the dark gradient.
# Lock and sign-in screen, one large ring around the clock, the account picture and the password field:
#   Build-Wallpaper.ps1 -Output CrystalOS11-Sperrbildschirm.png -Centre .45 -Radius 885
# Draws the desktop background in the look of the setup: black with one glowing ring.
param([string]$Output="$PSScriptRoot\CrystalOS11.png",[int]$Width=3840,[int]$Height=2160,[double]$Centre=.47,[int]$Radius=620)
$ErrorActionPreference='Stop'
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
public static class CrystalWallpaper {
    static double Clamp(double v){return v<0?0:v>1?1:v;}
    public static void Draw(string path,int w,int h,double centre,int radius){
        double u=h/2160.0,cx=w*.5,cy=h*centre,r=radius*u,turn=.40,angle=turn*2*Math.PI;
        double hx=cx+r*Math.Sin(angle),hy=cy-r*Math.Cos(angle);
        double[] back={12,12,14},light={255,227,184},rest={43,43,48};
        int stride=w*3;var data=new byte[stride*h];
        Parallel.For(0,h,y=>{
            var noise=new Random(y*7919+11);
            for(int x=0;x<w;x++){
                double px=x+.5,py=y+.5,dx=px-cx,dy=py-cy,d=Math.Sqrt(dx*dx+dy*dy),lx=px-hx,ly=py-hy,l=Math.Sqrt(lx*lx+ly*ly);
                // Light outside the ring only; the inside stays dark as in the setup.
                double outside=Clamp((d-r)/(1.5*u)+.5);
                double glow=outside*(.40*Math.Exp(-l/(250*u))+.16*Math.Exp(-l/(700*u)));
                // The whole ring is lit; it only gets a little stronger towards the light.
                double near=Math.Exp(-l/(620*u)),power=.62+.38*near;
                glow+=outside*(.13+.10*near)*Math.Exp(-(d-r)/(75*u));
                double half=(3.2+2.8*near)*u,line=Clamp(half-Math.Abs(d-r)+.5);
                for(int c=0;c<3;c++){
                    double v=back[c]+(light[c]-back[c])*glow;
                    double ink=rest[c]+(light[c]-rest[c])*power;
                    v+=(Math.Max(ink,v)-v)*line;
                    // Triangular noise of one step hides banding in the very dark gradient.
                    v+=noise.NextDouble()-noise.NextDouble();
                    data[y*stride+x*3+2-c]=(byte)Math.Max(0,Math.Min(255,Math.Round(v)));
                }
            }
        });
        using(var bitmap=new Bitmap(w,h,PixelFormat.Format24bppRgb)){
            var area=bitmap.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,bitmap.PixelFormat);
            for(int y=0;y<h;y++)Marshal.Copy(data,y*stride,IntPtr.Add(area.Scan0,y*area.Stride),stride);
            bitmap.UnlockBits(area);
            if(path.EndsWith(".png",StringComparison.OrdinalIgnoreCase)){bitmap.Save(path,ImageFormat.Png);return;}
            ImageCodecInfo jpeg=Array.Find(ImageCodecInfo.GetImageEncoders(),e=>e.FormatID==ImageFormat.Jpeg.Guid);
            using(var options=new EncoderParameters(1)){options.Param[0]=new EncoderParameter(Encoder.Quality,96L);bitmap.Save(path,jpeg,options);}
        }
    }
}
'@
[CrystalWallpaper]::Draw([IO.Path]::GetFullPath($Output),$Width,$Height,$Centre,$Radius)
Get-Item -LiteralPath $Output | Select-Object Name,Length
