# Draws the icons of the drives, of "Dieser PC" and of the personal folders in the look of the ring. No foreign material.
# -Sheet writes a picture with all icons in several sizes, only for looking at them.
param([string]$Output="$PSScriptRoot\Symbole",[string]$Sheet)
$ErrorActionPreference='Stop'
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;using System.Collections.Generic;using System.Drawing;using System.Drawing.Drawing2D;using System.Drawing.Imaging;using System.IO;
public static class ShellIcons{
    public static readonly string[] Names={"System","Festplatte","USB","Netzwerk","Getrennt","CD","PC","Papierkorb","Papierkorb-voll","Desktop","Downloads","Dokumente","Bilder","Musik","Videos","Screenshots","Start","Galerie","Ordner-hinten","Ordner-vorn"};
    static readonly Color Light=Color.FromArgb(255,227,184),Mid=Color.FromArgb(227,185,124),Deep=Color.FromArgb(150,110,56);
    static GraphicsPath Box(float x,float y,float w,float h,float r){var p=new GraphicsPath();p.AddArc(x,y,2*r,2*r,180,90);p.AddArc(x+w-2*r,y,2*r,2*r,270,90);p.AddArc(x+w-2*r,y+h-2*r,2*r,2*r,0,90);p.AddArc(x,y+h-2*r,2*r,2*r,90,90);p.CloseFigure();return p;}
    static void Body(Graphics g,float x,float y,float w,float h,float r,float line,Color a,Color b){
        using(var p=Box(x,y,w,h,r)){
            using(var f=new LinearGradientBrush(new PointF(0,y-1),new PointF(0,y+h+1),Color.FromArgb(52,50,50),Color.FromArgb(18,18,20)))g.FillPath(f,p);
            using(var f=new LinearGradientBrush(new PointF(x-1,y-1),new PointF(x+w+1,y+h+1),a,b))using(var q=new Pen(f,line))g.DrawPath(q,p);}
    }
    // The ring of Crystal OS: brightest at the lower right, where the spark sits.
    static void Ring(Graphics g,float x,float y,float r,float line,float dim,bool spark){
        for(int k=0;k<72;k++){double near=Math.Max(0,Math.Cos((k*5+2.5-40)*Math.PI/180)),v=(.55+.45*near)*dim;
            using(var p=new Pen(Color.FromArgb(255,(int)(255*v),(int)(227*v),(int)(184*v)),(float)(line*(1+.5*near))))g.DrawArc(p,x-r,y-r,2*r,2*r,k*5,5.8f);}
        if(!spark)return;float sx=x+r*(float)Math.Cos(40*Math.PI/180),sy=y+r*(float)Math.Sin(40*Math.PI/180);
        for(int i=1;i<=24;i++){float h=line*(.9f+i*.1f);using(var f=new SolidBrush(Color.FromArgb(6,Light)))g.FillEllipse(f,sx-h,sy-h,2*h,2*h);}
        using(var f=new SolidBrush(Color.FromArgb(255,253,248)))g.FillEllipse(f,sx-line,sy-line,2*line,2*line);
    }
    static void Dot(Graphics g,float x,float y,float r,Color c){using(var f=new SolidBrush(c))g.FillEllipse(f,x-r,y-r,2*r,2*r);}
    static void Line(Graphics g,float x1,float y1,float x2,float y2,float w,Color c){using(var p=new Pen(c,w){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(p,x1,y1,x2,y2);}
    // A simple sign inside a square of 100. Everything is drawn with the same line.
    static void Sign(Graphics g,string name,float w,Color c){
        using(var p=new Pen(c,w){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})using(var f=new SolidBrush(c)){
            if(name=="Desktop"){using(var q=Box(12,18,76,52,9))g.DrawPath(p,q);g.DrawLine(p,34,86,66,86);g.DrawLine(p,28,56,44,56);}
            else if(name=="Downloads"){g.DrawLine(p,50,12,50,62);g.DrawLines(p,new[]{new PointF(28,42),new PointF(50,64),new PointF(72,42)});g.DrawLine(p,18,86,82,86);}
            else if(name=="Dokumente"){using(var q=Box(20,10,60,80,9))g.DrawPath(p,q);g.DrawLine(p,36,36,64,36);g.DrawLine(p,36,52,64,52);g.DrawLine(p,36,68,52,68);}
            else if(name=="Bilder"){using(var q=Box(10,16,80,68,10))g.DrawPath(p,q);g.DrawLines(p,new[]{new PointF(16,72),new PointF(38,48),new PointF(54,66),new PointF(64,56),new PointF(83,74)});g.FillEllipse(f,60,28,14,14);}
            else if(name=="Musik"){g.DrawLines(p,new[]{new PointF(36,74),new PointF(36,22),new PointF(80,14),new PointF(80,66)});g.FillEllipse(f,13,61,27,24);g.FillEllipse(f,57,53,27,24);}
            else if(name=="Videos"){using(var q=Box(10,18,80,64,10))g.DrawPath(p,q);g.FillPolygon(f,new[]{new PointF(41,34),new PointF(41,66),new PointF(67,50)});}
            else if(name=="Screenshots"){float a=12,b=88,k=22;foreach(var q in new[]{new[]{new PointF(a,a+k),new PointF(a,a),new PointF(a+k,a)},new[]{new PointF(b-k,a),new PointF(b,a),new PointF(b,a+k)},new[]{new PointF(b,b-k),new PointF(b,b),new PointF(b-k,b)},new[]{new PointF(a+k,b),new PointF(a,b),new PointF(a,b-k)}})g.DrawLines(p,q);g.DrawEllipse(p,34,34,32,32);}
            else if(name=="Start"){g.DrawLines(p,new[]{new PointF(10,50),new PointF(50,14),new PointF(90,50)});g.DrawLines(p,new[]{new PointF(22,46),new PointF(22,86),new PointF(78,86),new PointF(78,46)});g.DrawLine(p,50,86,50,64);}
            else{using(var q=Box(10,30,64,56,9))g.DrawPath(p,q);g.DrawLines(p,new[]{new PointF(28,13),new PointF(81,13),new PointF(90,22),new PointF(90,66)});g.DrawLines(p,new[]{new PointF(18,76),new PointF(36,56),new PointF(48,68),new PointF(56,60),new PointF(67,74)});} // Galerie
        }
    }
    // Small: only the sign. Large: the golden folder with the sign on it, "Start" and "Galerie" are no folders.
    static void Place(Graphics g,string name,int size){
        if(name.StartsWith("Ordner-")){ // both halves of the folder that shows its content; pictures sit between them
            bool back=name=="Ordner-hinten";using(var f=new LinearGradientBrush(new PointF(0,back?15:52),new PointF(0,87),back?Color.FromArgb(0xA8,0x7D,0x40):Color.FromArgb(0xF2,0xCB,0x93),back?Color.FromArgb(0x86,0x61,0x2E):Color.FromArgb(0xC0,0x90,0x4E))){
                if(back)using(var p=Box(6,16,42,30,6))g.FillPath(f,p);using(var p=back?Box(6,24,88,58,6):Box(6,53,88,33,6))g.FillPath(f,p);}
            if(!back&&size>=32)using(var p=new Pen(Color.FromArgb(150,0x55,0x3D,0x1B),2.8f))g.DrawEllipse(p,43,62.5f,14,14);return;}
        bool folder=name!="Start"&&name!="Galerie";
        if(size<40||!folder){using(var keep=g.Transform){float k=size<24?1:.9f;g.TranslateTransform(50-50*k,50-50*k);g.ScaleTransform(k,k);Sign(g,name,size<24?10:size<40?8:6,size<24?Light:Color.FromArgb(243,209,158));g.Transform=keep;}return;}
        using(var d=new SolidBrush(Color.FromArgb(0x9A,0x71,0x38)))foreach(var r in new[]{new RectangleF(6,16,42,30),new RectangleF(6,24,88,58)})using(var p=Box(r.X,r.Y,r.Width,r.Height,6))g.FillPath(d,p);
        using(var front=new LinearGradientBrush(new PointF(0,33),new PointF(0,87),Color.FromArgb(0xF2,0xCB,0x93),Color.FromArgb(0xC0,0x90,0x4E)))using(var p=Box(6,34,88,52,6))g.FillPath(front,p);
        using(var keep=g.Transform){g.TranslateTransform(33,43);g.ScaleTransform(.34f,.34f);Sign(g,name,size<64?11:9,Color.FromArgb(0x4A,0x34,0x14));g.Transform=keep;}
    }
    public static Bitmap Draw(string name,int size){
        var b=new Bitmap(size,size,PixelFormat.Format32bppArgb);using(var g=Graphics.FromImage(b)){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.ScaleTransform(size/100f,size/100f);
            bool small=size<32,tiny=size<24;float t=tiny?6.5f:small?5:size<64?3.6f:2.4f,ring=tiny?8:small?6.5f:5; // thicker lines keep small sizes readable
            if(name=="System"){ // the eclipse of the wallpaper
                for(int i=1;i<=9&&!small;i++)using(var f=new SolidBrush(Color.FromArgb(8,Light)))g.FillEllipse(f,51-37-i,51-37-i,74+2*i,74+2*i);
                Dot(g,50,50,37,Color.FromArgb(14,14,16));Ring(g,50,50,37,ring*1.1f,1,true);
                float q=tiny?15:13; // four panes
                using(var f=new LinearGradientBrush(new PointF(30,30),new PointF(70,70),Light,Mid))foreach(float x in new[]{50-q-1.5f,50+1.5f})foreach(float y in new[]{50-q-1.5f,50+1.5f})g.FillRectangle(f,x,y,q,q);
            }else if(name=="Festplatte"){
                Body(g,8,14,84,72,14,t,Light,Deep);Ring(g,50,50,24,ring,1,!tiny);Dot(g,50,50,tiny?7:5,Light);
                if(!small){Dot(g,19,25,2.4f,Deep);Dot(g,81,25,2.4f,Deep);Dot(g,19,75,2.4f,Deep);Dot(g,81,75,2.4f,Light);}
            }else if(name=="USB"){
                Body(g,34,6,32,30,4,t,Light,Mid);if(!small){Dot(g,44,18,3.2f,Light);Dot(g,56,18,3.2f,Light);}
                Body(g,24,30,52,64,14,t,Light,Deep);Ring(g,50,62,tiny?12:15,ring*.9f,1,!small);
            }else if(name=="Netzwerk"||name=="Getrennt"){
                bool on=name=="Netzwerk";Color a=on?Light:Color.FromArgb(150,146,140),c=on?Deep:Color.FromArgb(84,82,80);
                Body(g,14,8,72,54,13,t,a,c);Ring(g,50,35,17,ring*.9f,on?1:.5f,on&&!small);
                float w=small?6:4;Line(g,50,64,50,82,w,a);Line(g,14,84,86,84,w,a);
                if(on)Dot(g,50,84,small?11:8,Light);else{Color red=Color.FromArgb(229,112,92);Line(g,41,75,59,93,small?9:6,red);Line(g,59,75,41,93,small?9:6,red);}
            }else if(name=="CD"){
                using(var p=new GraphicsPath()){p.AddEllipse(8,8,84,84);p.AddEllipse(38,38,24,24);using(var f=new LinearGradientBrush(new PointF(8,8),new PointF(92,92),Color.FromArgb(58,54,50),Color.FromArgb(18,18,20)))g.FillPath(f,p);
                    if(!small)foreach(float s in new[]{205f,25f})using(var f=new SolidBrush(Color.FromArgb(70,Light))){var keep=g.Clip;g.SetClip(p);g.FillPie(f,8,8,84,84,s,32);g.Clip=keep;}}
                Ring(g,50,50,42,ring*.8f,1,!small);using(var p=new Pen(Mid,t))g.DrawEllipse(p,38,38,24,24);
            }else if(name.StartsWith("Papierkorb")){
                bool full=name!="Papierkorb";
                if(full){ // crumpled paper above the edge
                    foreach(var q in new[]{new[]{27f,31f,39f,8f,50f,14f,49f,33f},new[]{44f,33f,55f,4f,69f,11f,66f,33f},new[]{61f,33f,73f,15f,80f,24f,75f,33f}}){var pts=new PointF[4];for(int i=0;i<4;i++)pts[i]=new PointF(q[2*i],q[2*i+1]);
                        using(var fill=new LinearGradientBrush(new PointF(0,0),new PointF(0,36),Color.FromArgb(255,246,228),Mid))g.FillPolygon(fill,pts);using(var edge=new Pen(Deep,small?0.1f:1.4f){LineJoin=LineJoin.Round})g.DrawPolygon(edge,pts);}
                }
                using(var p=new GraphicsPath()){p.AddLine(18,32,82,32);p.AddLine(82,32,75,86);p.AddArc(61,80,14,14,8,82);p.AddArc(25,80,14,14,90,82);p.CloseFigure();
                    using(var fill=new LinearGradientBrush(new PointF(0,30),new PointF(0,96),Color.FromArgb(52,50,50),Color.FromArgb(18,18,20)))g.FillPath(fill,p);
                    using(var edge=new LinearGradientBrush(new PointF(16,30),new PointF(84,96),Light,Deep))using(var pen=new Pen(edge,t){LineJoin=LineJoin.Round})g.DrawPath(pen,p);}
                Line(g,13,32,87,32,t*1.35f,Light);Ring(g,50,62,tiny?12:15,ring*.9f,full?1:.8f,!small&&full);
            }else if(Array.IndexOf(Names,name)>=Array.IndexOf(Names,"Desktop")){Place(g,name,size);
            }else{ // PC
                Body(g,6,12,88,60,10,t,Light,Deep);Ring(g,50,42,tiny?15:17,ring*.9f,1,!small);
                float w=small?7:5;Line(g,50,73,50,86,w,Mid);Line(g,32,88,68,88,w,Mid);
            }}
        return b;
    }
    public static void Save(string name,string file){
        int[] sizes={16,20,24,32,40,48,64,96,256};var parts=new List<byte[]>();
        foreach(int s in sizes)using(var b=Draw(name,s))using(var m=new MemoryStream()){
            if(s>=256)b.Save(m,ImageFormat.Png);
            else{var w=new BinaryWriter(m);w.Write(40);w.Write(s);w.Write(2*s);w.Write((short)1);w.Write((short)32);for(int z=0;z<6;z++)w.Write(0);for(int y=s-1;y>=0;y--)for(int x=0;x<s;x++)w.Write(b.GetPixel(x,y).ToArgb());w.Write(new byte[(s+31)/32*4*s]);w.Flush();}
            parts.Add(m.ToArray());}
        using(var w=new BinaryWriter(File.Create(file))){w.Write((short)0);w.Write((short)1);w.Write((short)sizes.Length);int at=6+16*sizes.Length;
            for(int i=0;i<sizes.Length;i++){w.Write((byte)sizes[i]);w.Write((byte)sizes[i]);w.Write((short)0);w.Write((short)1);w.Write((short)32);w.Write(parts[i].Length);w.Write(at);at+=parts[i].Length;}foreach(var p in parts)w.Write(p);}
    }
}
"@
New-Item -ItemType Directory -Force -Path $Output | Out-Null
foreach($n in [ShellIcons]::Names){[ShellIcons]::Save($n,"$Output\$n.ico")}
if($Sheet){
    $b=New-Object Drawing.Bitmap 1600,900;$g=[Drawing.Graphics]::FromImage($b);$g.Clear([Drawing.Color]::FromArgb(12,12,14));$g.TextRenderingHint='AntiAliasGridFit';$f=New-Object Drawing.Font 'Segoe UI',12;$i=0
    foreach($n in [ShellIcons]::Names){$x=20+($i%8)*197;$y=300*[Math]::Floor($i/8);$at=0;foreach($s in 128,48,32,20,16){$p=[ShellIcons]::Draw($n,$s);if($s -eq 128){$g.DrawImage($p,$x+20,$y+20,128,128)}else{$g.DrawImage($p,$x+$at,$y+175+(48-$s)/2,$s,$s);$at+=$s+12};$p.Dispose()};$g.DrawString($n,$f,[Drawing.Brushes]::White,$x+40,$y+240);$i++}
    $g.Dispose();$b.Save($Sheet);$b.Dispose()
}
Get-ChildItem $Output | Select-Object Name,Length