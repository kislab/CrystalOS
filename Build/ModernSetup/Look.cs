using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace DarkCrystal {
    // Same look as Setup.cpp: black, warm light, coral only for problems.
    static class Look {
        public static readonly Color Back=Color.FromArgb(12,12,14),Ink=Color.FromArgb(241,238,230),Soft=Color.FromArgb(196,195,192),Quiet=Color.FromArgb(150,150,156);
        public static readonly Color Light=Color.FromArgb(255,227,184),Spark=Color.FromArgb(255,250,240),Danger=Color.FromArgb(255,138,112),Rest=Color.FromArgb(43,43,48);
        public static Color Blend(Color a,Color b,float t){t=Math.Max(0,Math.Min(1,t));return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));}
        // The user can replace "Segoe UI" for the whole PC; then the drawing takes the chosen font, too.
        static string plain=null;
        // The newer cut of the font is sharper in small sizes. It steps back when it is missing or the user has chosen a font.
        static readonly System.Collections.Generic.Dictionary<string,string> cuts=new System.Collections.Generic.Dictionary<string,string>();
        static string Cut(string name){
            lock(cuts){string s;if(cuts.TryGetValue(name,out s))return s;bool bold=name.Contains("Semib");s=bold?"Segoe UI Semibold":"Segoe UI";if(Face("Segoe UI")=="Segoe UI")try{using(new FontFamily(name))s=name;}catch(ArgumentException){}else s=Face("Segoe UI");return cuts[name]=s;}
        }
        public static string Face(string name){
            if(name.StartsWith("Segoe UI Variable",StringComparison.Ordinal))return Cut(name);if(name!="Segoe UI")return name;if(plain!=null)return plain;
            try{using(new FontFamily(name))return plain=name;}catch(ArgumentException){}
            using(var pc=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))using(var k=pc.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\FontSubstitutes")){string s=k==null?"":Convert.ToString(k.GetValue(name));return plain=s.Length>0?s:"Segoe UI Semilight";}
        }
        public static void Text(Graphics g,string text,string face,float size,Color color,RectangleF area,StringAlignment align,bool wrap){
            using(var font=new Font(Face(face),size,FontStyle.Regular,GraphicsUnit.Pixel))using(var brush=new SolidBrush(color))using(var format=new StringFormat(StringFormat.GenericTypographic)){
                format.FormatFlags=wrap?0:StringFormatFlags.NoWrap;format.Alignment=align;format.LineAlignment=wrap?StringAlignment.Near:StringAlignment.Center;format.Trimming=StringTrimming.EllipsisCharacter;
                g.DrawString(text,font,brush,area,format);
            }
        }
        public static void Dot(Graphics g,float x,float y,float r,Color color){using(var brush=new SolidBrush(color))g.FillEllipse(brush,x-r,y-r,r*2,r*2);}
        public static void Glow(Graphics g,float x,float y,float r,Color color,float strength){
            using(var area=new GraphicsPath()){
                area.AddEllipse(x-r,y-r,r*2,r*2);
                using(var brush=new PathGradientBrush(area)){
                    // Many small steps along a smooth falloff: few stops show visible rings.
                    const int count=17;var blend=new ColorBlend(count);double end=Math.Exp(-4.4);
                    for(int i=0;i<count;i++){double d=1-i/(double)(count-1);blend.Positions[i]=i/(float)(count-1);blend.Colors[i]=Color.FromArgb((int)(255*strength*(Math.Exp(-4.4*d)-end)/(1-end)),color);}
                    brush.CenterPoint=new PointF(x,y);brush.InterpolationColors=blend;g.FillPath(brush,area);
                }
            }
        }
        public static void SparkRing(Graphics g,float cx,float cy,float radius,float turn,float tail,Color color,float pulse){
            double angle=turn*2*Math.PI;float x=cx+radius*(float)Math.Sin(angle),y=cy-radius*(float)Math.Cos(angle);
            Glow(g,x,y,radius*1.42f,color,.50f+.10f*pulse);
            Dot(g,cx,cy,radius,Back);
            using(var ring=new Pen(Rest,1.5f))g.DrawEllipse(ring,cx-radius,cy-radius,radius*2,radius*2);
            const int parts=60;
            for(int i=0;i<parts&&tail>0;i++){
                float power=(float)Math.Pow((i+1)/(double)parts,2.2);
                using(var pen=new Pen(Blend(Rest,color,.16f+.84f*power),1.5f+3*power))g.DrawArc(pen,cx-radius,cy-radius,radius*2,radius*2,(turn-tail+tail*i/parts)*360-90,tail*360/parts+.4f);
            }
            Dot(g,x,y,8+pulse,Spark);
        }
    }
}
