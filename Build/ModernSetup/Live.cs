using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace DarkCrystal {
    // The live background: the golden ring of the wallpaper, whose light wanders slowly around it.
    // Same formula as Wallpaper\Build-Wallpaper.ps1, but the light is a separate picture that only has to be moved.
    sealed class Live : IDisposable {
        public const double Start=.40,Turn=75; // where the still picture has its light, seconds for one round
        public static Live Now; // shared with the widgets, which lie on top and show the same background
        public static event Action<Rectangle> Moved;
        public readonly Size Size;readonly Bitmap ground,light;readonly float u,cx,cy,r,reach;public double At=Start;
        public Live(Size size){
            Size=size;u=size.Height/900f;cx=size.Width/2f;cy=size.Height*.47f;r=size.Height*620f/2160;reach=400*u;ground=Ground();light=Light();
        }
        public void Dispose(){if(Now==this)Now=null;ground.Dispose();light.Dispose();}
        static Bitmap Make(int w,int h,PixelFormat format,Action<int,int[]> row){
            var data=new int[w*h];Parallel.For(0,h,delegate(int y){var line=new int[w];row(y,line);Array.Copy(line,0,data,y*w,w);});
            var b=new Bitmap(w,h,format);var area=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,format);
            for(int y=0;y<h;y++)Marshal.Copy(data,y*w,IntPtr.Add(area.Scan0,y*area.Stride),w);b.UnlockBits(area);return b;
        }
        static int Byte(double v){return (int)Math.Max(0,Math.Min(255,Math.Round(v)));}
        // Everything that never changes: a soft shine all around the ring. The noise hides steps in the dark gradient.
        Bitmap Ground(){
            return Make(Size.Width,Size.Height,PixelFormat.Format32bppPArgb,delegate(int y,int[] line){
                var noise=new Random(y*7919+11);
                for(int x=0;x<line.Length;x++){
                    double dx=x+.5-cx,dy=y+.5-cy,d=Math.Sqrt(dx*dx+dy*dy)-r,outside=Math.Max(0,Math.Min(1,d/(.6*u)+.5)),n=noise.NextDouble()-noise.NextDouble();
                    double glow=outside>0?outside*(.13*Math.Exp(-d/(31*u))+.045*Math.Exp(-d/(230*u))):0;
                    line[x]=255<<24|Byte(12+243*glow+n)<<16|Byte(12+215*glow+n)<<8|Byte(14+170*glow+n);
                }
            });
        }
        // Falls to exactly zero at the edge, so that no border can be seen.
        double Fade(double l){double end=Math.Exp(-reach/(125*u)),wide=Math.Exp(-reach/(260*u));return l>=reach?0:.40*(Math.Exp(-l/(125*u))-end)/(1-end)+.17*(Math.Exp(-l/(260*u))-wide)/(1-wide);}
        Bitmap Light(){
            int side=(int)Math.Ceiling(2*reach)+2;double middle=side/2.0;
            return Make(side,side,PixelFormat.Format32bppPArgb,delegate(int y,int[] line){
                var noise=new Random(y*104729+7);
                for(int x=0;x<side;x++){
                    double l=Math.Sqrt((x+.5-middle)*(x+.5-middle)+(y+.5-middle)*(y+.5-middle)),power=Fade(l);if(power<=0)continue;
                    int a=Byte(255*power+(noise.NextDouble()-noise.NextDouble())*Math.Min(1,255*power));line[x]=a<<24|a<<16|a*227/255<<8|a*184/255;
                }
            });
        }
        PointF Spot(double at){double a=at*2*Math.PI;return new PointF(cx+r*(float)Math.Sin(a),cy-r*(float)Math.Cos(a));}
        Rectangle Box(double at){var p=Spot(at);float h=light.Width/2f+3;return Rectangle.Intersect(new Rectangle(Point.Empty,Size),Rectangle.Round(new RectangleF(p.X-h,p.Y-h,2*h,2*h)));}
        // Returns the part of the screen that has to be drawn again.
        public Rectangle Go(double seconds){
            var old=Box(At);At=(At+seconds/Turn)%1;var area=Rectangle.Union(old,Box(At));if(Moved!=null)Moved(area);return area;
        }
        // Draws one part of the screen; the upper left corner of that part becomes 0,0.
        public void Paint(Graphics g,Rectangle part){
            var state=g.Save();
            g.CompositingMode=CompositingMode.SourceCopy;g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(ground,new Rectangle(0,0,part.Width,part.Height),part,GraphicsUnit.Pixel);g.CompositingMode=CompositingMode.SourceOver;
            g.TranslateTransform(-part.X,-part.Y);var p=Spot(At);
            if(Box(At).IntersectsWith(part))g.DrawImageUnscaled(light,(int)Math.Round(p.X-light.Width/2f),(int)Math.Round(p.Y-light.Height/2f));
            if(new RectangleF(cx-r-4*u,cy-r-4*u,2*r+8*u,2*r+8*u).IntersectsWith(part)){
                g.SmoothingMode=SmoothingMode.AntiAlias;Look.Dot(g,cx,cy,r,Look.Back);
                using(var pen=new Pen(Look.Blend(Look.Rest,Look.Light,.62f),2.7f*u))g.DrawEllipse(pen,cx-r,cy-r,2*r,2*r);
                const int half=40;float step=2.6f,from=(float)(At*360)-90; // brighter and a little wider towards the light
                for(int i=-half;i<half;i++){
                    float a=(i+.5f)*step;double far=2*r*Math.Sin(Math.Abs(a)*Math.PI/360),near=Fade(far)/.57;if(near<=.01)continue;near=Math.Pow(near,.6);
                    using(var pen=new Pen(Look.Blend(Look.Blend(Look.Rest,Look.Light,.62f),Look.Light,(float)near),(2.7f+2.3f*(float)near)*u))g.DrawArc(pen,cx-r,cy-r,2*r,2*r,from+i*step,step+.5f);
                }
            }
            g.Restore(state);
        }
    }
}
