using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Windows.Foundation;
using Windows.Media.Control;

namespace DarkCrystal {
    // A widget on the desktop. Drag it to move it, drag the corner at the bottom right to change its size.
    // It lies on the desktop itself, so every normal window covers it. The background is cut out of the wallpaper or of the live background.
    abstract class Tile : Form {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int w,int h,uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr window,ref Point p);
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=1000};
        Bitmap ground,all;string picture="";int tick=0,mode=0,pressed=-1;bool attached=false;Rectangle area,from;Point grab; // mode 1 moves, 2 resizes
        protected int over=-1;bool inside=false;
        public readonly string Key;protected abstract SizeF Design{get;}protected abstract float Top900{get;}
        protected virtual void Update1(){}protected virtual int Hit(PointF p){return -1;}protected virtual void Press(int id){}protected abstract void Draw(Graphics g,Bitmap ground);
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p;}}
        protected override bool ShowWithoutActivation{get{return true;}}
        protected Tile(string key){
            Key=key;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;BackColor=Look.Back;Text="CrystalOS "+key;
            timer.Tick+=delegate{timer.Interval=Wait(DateTime.Now);Step();};timer.Interval=Wait(DateTime.Now);timer.Start();Live.Moved+=Lit;
        }
        // Until just after the next full second, so that the clock changes together with the one of Windows and never skips one.
        public static int Wait(DateTime now){return 1015-now.Millisecond;}
        void Lit(Rectangle light){var s=Screen.PrimaryScreen.Bounds;light.Offset(s.Location);if(IsHandleCreated&&light.IntersectsWith(area))Invalidate();}
        protected void Begin(){area=Wanted();Bounds=area;}
        protected override void Dispose(bool disposing){if(disposing){Live.Moved-=Lit;timer.Dispose();if(ground!=null)ground.Dispose();if(all!=null)all.Dispose();}base.Dispose(disposing);}
        // Place as share of the free space and size in percent, so a corner stays a corner on every screen.
        public static Rectangle Place(Rectangle s,SizeF design,float top,int x,int y,int size){
            float u=s.Height/900f*Math.Max(60,Math.Min(220,size))/100f;int w=Math.Min(s.Width,(int)(design.Width*u)),h=Math.Min(s.Height,(int)(design.Height*u));float v=s.Height/900f;
            if(x<0||y<0)return Fit(s,new Rectangle(s.X+(int)(s.Width-28*v)-w,s.Y+(int)(top*v),w,h));
            return Fit(s,new Rectangle(s.X+(int)Math.Round((s.Width-w)*Math.Min(10000,x)/10000f),s.Y+(int)Math.Round((s.Height-h)*Math.Min(10000,y)/10000f),w,h));
        }
        static Rectangle Fit(Rectangle s,Rectangle r){r.X=Math.Max(s.X,Math.Min(s.Right-r.Width,r.X));r.Y=Math.Max(s.Y,Math.Min(s.Bottom-r.Height,r.Y));return r;}
        public static int[] Store(Rectangle s,Rectangle r,SizeF design){
            return new[]{s.Width>r.Width?(int)Math.Round((r.X-s.X)*10000f/(s.Width-r.Width)):0,s.Height>r.Height?(int)Math.Round((r.Y-s.Y)*10000f/(s.Height-r.Height)):0,(int)Math.Round(r.Width/(design.Width*s.Height/900f)*100)};
        }
        Rectangle Wanted(){return Place(Screen.PrimaryScreen.Bounds,Design,Top900,Desk.Get(Key+"X",-1),Desk.Get(Key+"Y",-1),Desk.Get(Key+"Size",100));}
        void Keep(){var v=Store(Screen.PrimaryScreen.Bounds,area,Design);Desk.Set(Key+"X",v[0]);Desk.Set(Key+"Y",v[1]);Desk.Set(Key+"Size",v[2]);area=Wanted();Put();}
        public static void Reset(){foreach(string key in new[]{"Widget","Music","Drives"})foreach(string end in new[]{"X","Y","Size","Bar"})Desk.Clear(key+end);}
        void Put(){var p=area.Location;IntPtr parent=GetParent(Handle);if(attached&&parent!=IntPtr.Zero)ScreenToClient(parent,ref p);SetWindowPos(Handle,IntPtr.Zero,p.X,p.Y,area.Width,area.Height,0x10);Invalidate();}
        void Cut(){if(ground!=null)ground.Dispose();ground=Widget.Cut(picture,area);}
        void Step(){
            if(mode!=0)return;var want=Wanted();bool moved=want!=area;if(moved)area=want;
            if(picture!=Desk.Wallpaper||moved){picture=Desk.Wallpaper;Cut();if(attached)Put();}
            if(tick++%5==0){if(!attached){attached=Glow.Attach(this,area,true);if(!attached){Hide();return;}}else SetWindowPos(Handle,IntPtr.Zero,0,0,0,0,0x13);}
            if(Glow.Busy())return;Update1();Invalidate();
        }
        PointF Unit(Point p){return new PointF(p.X*Design.Width/Math.Max(1,Width),p.Y*Design.Height/Math.Max(1,Height));}
        bool Corner(Point p){var q=Unit(p);return q.X>Design.Width-20&&q.Y>Design.Height-20;}
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button!=MouseButtons.Left)return;pressed=Hit(Unit(e.Location));if(pressed>=0)return;
            mode=Corner(e.Location)?2:1;grab=Cursor.Position;from=area;Capture=true;
        }
        protected override void OnMouseMove(MouseEventArgs e){
            inside=true;
            if(mode==0){int id=Hit(Unit(e.Location));bool corner=Corner(e.Location);Cursor=id>=0?Cursors.Hand:corner?Cursors.SizeNWSE:Cursors.SizeAll;if(id!=over){over=id;Invalidate();}else if(pressed<0)Invalidate();return;}
            var s=Screen.PrimaryScreen.Bounds;int dx=Cursor.Position.X-grab.X,dy=Cursor.Position.Y-grab.Y;if(area==from&&Math.Abs(dx)+Math.Abs(dy)<5)return;
            if(all==null)all=Widget.Cut(picture,s); // the whole wallpaper only while something moves
            if(mode==1){int g=Math.Max(1,s.Height/113);area=Fit(s,new Rectangle((from.X+dx)/g*g,(from.Y+dy)/g*g,from.Width,from.Height));}
            else{float full=Design.Width*s.Height/900f,part=Math.Max(.6f,Math.Min(2.2f,Math.Max((from.Width+dx)/full,(from.Height+dy)/(Design.Height*s.Height/900f))));area=Fit(s,new Rectangle(from.X,from.Y,(int)(full*part),(int)(Design.Height*s.Height/900f*part)));}
            Put();
        }
        protected override void OnMouseUp(MouseEventArgs e){
            if(e.Button!=MouseButtons.Left)return;int id=pressed;pressed=-1;if(id>=0){if(id==Hit(Unit(e.Location)))Press(id);return;}End();
        }
        protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture)End();}
        void End(){if(mode==0)return;mode=0;Capture=false;if(area!=from){Keep();Cut();}if(all!=null){all.Dispose();all=null;}Invalidate();}
        protected override void OnMouseLeave(EventArgs e){inside=false;over=-1;Invalidate();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;var s=Screen.PrimaryScreen.Bounds;
            var live=Live.Now;if(live!=null&&live.Size!=s.Size)live=null;
            if(live!=null)using(var part=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb)){using(var h=Graphics.FromImage(part))live.Paint(h,new Rectangle(area.X-s.X,area.Y-s.Y,Width,Height));Draw(g,part);}
            else if(all!=null)using(var part=new Bitmap(Width,Height,PixelFormat.Format32bppPArgb)){using(var h=Graphics.FromImage(part))h.DrawImage(all,new Rectangle(0,0,Width,Height),new Rectangle(area.X-s.X,area.Y-s.Y,Width,Height),GraphicsUnit.Pixel);Draw(g,part);}
            else Draw(g,ground);
            if(inside||mode!=0)using(var pen=new Pen(Look.Light,2){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawArc(pen,Design.Width-19,Design.Height-19,14,14,5,80);
        }
        public static void Start(Graphics g,int width,int height,SizeF design,Bitmap ground){
            if(ground!=null)g.DrawImageUnscaled(ground,0,0);else g.Clear(Look.Back);
            g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.ScaleTransform(width/design.Width,height/design.Height);
        }
        public static void Plate(Graphics g,SizeF d){using(var back=new SolidBrush(Color.FromArgb(150,Look.Back)))using(var path=Shape.Round(new RectangleF(2,2,d.Width-4,d.Height-4),18))g.FillPath(back,path);}
        public static void Ring(Graphics g,float x,float y,float r,float part,Color line,float width){
            using(var rest=new Pen(Color.FromArgb(70,70,76),1.4f))g.DrawEllipse(rest,x-r,y-r,2*r,2*r);part=Math.Max(0,Math.Min(1,part));
            if(part>.004f)using(var pen=new Pen(line,width){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawArc(pen,x-r,y-r,2*r,2*r,-90,Math.Min(359.9f,part*360));
            double a=part*2*Math.PI;float px=x+r*(float)Math.Sin(a),py=y-r*(float)Math.Cos(a);Look.Glow(g,px,py,12,line,.6f);Look.Dot(g,px,py,width+.4f,Look.Spark);
        }
    }

    // What Windows knows about the running music or video, whatever program plays it.
    static class Media {
        public sealed class State{public string Title="",Artist="";public bool Playing;public double Position,Length;public DateTime At;}
        static GlobalSystemMediaTransportControlsSessionManager manager;static int busy=0;static bool broken=false;public static volatile State Now;
        static T Wait<T>(IAsyncOperation<T> work){for(int i=0;i<300&&work.Status==AsyncStatus.Started;i++)Thread.Sleep(10);return work.Status==AsyncStatus.Completed?work.GetResults():default(T);}
        static GlobalSystemMediaTransportControlsSession Session(){if(manager==null)manager=Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());return manager==null?null:manager.GetCurrentSession();}
        static State Read(){
            var s=Session();if(s==null)return null;var info=s.GetPlaybackInfo();var text=Wait(s.TryGetMediaPropertiesAsync());if(text==null||string.IsNullOrEmpty(text.Title))return null;
            var time=s.GetTimelineProperties();return new State{Title=text.Title,Artist=text.Artist??"",Playing=info!=null&&info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,Position=(time.Position-time.StartTime).TotalSeconds,Length=(time.EndTime-time.StartTime).TotalSeconds,At=time.LastUpdatedTime.UtcDateTime};
        }
        // command: 0 only read, 1 back, 2 play or pause, 3 next
        public static void Refresh(int command,Action done){
            if(broken||Interlocked.Exchange(ref busy,1)==1&&command==0)return;
            ThreadPool.QueueUserWorkItem(delegate{
                try{
                    if(command>0){var s=Session();if(s!=null){Wait(command==1?s.TrySkipPreviousAsync():command==2?s.TryTogglePlayPauseAsync():s.TrySkipNextAsync());Thread.Sleep(250);}}
                    Now=Read();
                }catch(TypeLoadException ex){broken=true;Note.Log("Musik: "+ex.Message);}catch(Exception){manager=null;Now=null;} // a player that just closes
                finally{Interlocked.Exchange(ref busy,0);}
                done();
            });
        }
        public static float Part(State s,DateTime now){if(s==null||s.Length<1)return 0;double p=s.Position;if(s.Playing&&s.At.Year>2000)p+=(now-s.At).TotalSeconds;return (float)Math.Max(0,Math.Min(1,p/s.Length));}
        // For the tests: whether Windows answers. Titles are not written down.
        public static string Test(){try{var s=Session();return manager!=null?"Windows antwortet, Wiedergabe: "+(s!=null&&Read()!=null?"ja":"keine"):null;}catch(Exception){return null;}}
    }
    sealed class Music : Tile {
        static readonly SizeF size=new SizeF(248,92);int tick=0;
        public Music():base("Music"){Begin();}
        protected override SizeF Design{get{return size;}}protected override float Top900{get{return 380;}}
        void Ask(int command){Media.Refresh(command,delegate{try{if(IsHandleCreated)BeginInvoke(new Action(Invalidate));}catch(InvalidOperationException){}});}
        protected override void Update1(){if(tick++%2==0)Ask(0);}
        protected override int Hit(PointF p){if(Media.Now==null)return -1;if(Near(p,46,46,34))return 2;return Near(p,102,70,14)?1:Near(p,136,70,14)?3:-1;}
        static bool Near(PointF p,float x,float y,float r){return (p.X-x)*(p.X-x)+(p.Y-y)*(p.Y-y)<=r*r;}
        protected override void Press(int id){Ask(id);}
        protected override void Draw(Graphics g,Bitmap ground){Draw(g,Width,Height,ground,Media.Now,DateTime.UtcNow,over);}
        public static void Draw(Graphics g,int w,int h,Bitmap ground,Media.State s,DateTime now,int over){
            Start(g,w,h,size,ground);Plate(g,size);Ring(g,46,46,30,Media.Part(s,now),Look.Light,3);Color main=s==null?Color.FromArgb(94,94,101):over==2?Look.Spark:Look.Light;
            using(var fill=new SolidBrush(main)){
                if(s!=null&&s.Playing){g.FillRectangle(fill,38,36,5.5f,20);g.FillRectangle(fill,48.5f,36,5.5f,20);}else g.FillPolygon(fill,new[]{new PointF(39,35),new PointF(39,57),new PointF(57,46)});
            }
            Look.Text(g,s==null?"Keine Musik":s.Title,"Segoe UI Semibold",15,s==null?Look.Quiet:Look.Ink,new RectangleF(88,9,150,24),StringAlignment.Near,false);
            Look.Text(g,s==null?"Startet mit deinem Player":s.Artist,"Segoe UI",12.5f,Look.Quiet,new RectangleF(88,31,150,20),StringAlignment.Near,false);
            if(s==null)return;
            foreach(int id in new[]{1,3}){float x=id==1?102:136,way=id==1?-1:1;using(var fill=new SolidBrush(over==id?Look.Spark:Look.Soft)){g.FillPolygon(fill,new[]{new PointF(x-way*6,63.5f),new PointF(x-way*6,76.5f),new PointF(x+way*4,70)});g.FillRectangle(fill,x+way*5-1.1f,63.5f,2.2f,13);}}
        }
    }

    // One small ring for every built-in disk: the line is the used part.
    sealed class Drives : Tile {
        public sealed class Disk{public string Name;public long Free,Size;}
        static volatile List<Disk> disks=new List<Disk>();int tick=0;static int busy=0;
        public Drives():base("Drives"){if(disks.Count==0)disks=Read();Begin();}
        static SizeF Need(int n){return new SizeF(248,n>3?208:106);}
        protected override SizeF Design{get{return Need(disks.Count);}}protected override float Top900{get{return 484;}}
        public static List<Disk> Now{get{if(disks.Count==0)Poll();return disks;}}
        static int asked=0;
        public static void Poll(){int now=Environment.TickCount;if(disks.Count>0&&asked!=0&&now-asked<60000||Interlocked.Exchange(ref busy,1)==1)return;asked=now;ThreadPool.QueueUserWorkItem(delegate{try{disks=Read();}finally{Interlocked.Exchange(ref busy,0);}});}
        public static List<Disk> Read(){
            var list=new List<Disk>();foreach(var d in DriveInfo.GetDrives())try{if(d.DriveType==DriveType.Fixed&&d.IsReady&&list.Count<6)list.Add(new Disk{Name=d.Name.Substring(0,2),Free=d.AvailableFreeSpace,Size=d.TotalSize});}catch(IOException){}catch(UnauthorizedAccessException){}
            return list;
        }
        protected override void Update1(){if(tick++%60!=0||Interlocked.Exchange(ref busy,1)==1)return;ThreadPool.QueueUserWorkItem(delegate{try{disks=Read();}finally{Interlocked.Exchange(ref busy,0);}});}
        protected override void Draw(Graphics g,Bitmap ground){Draw(g,Width,Height,ground,disks);}
        public static void Draw(Graphics g,int w,int h,Bitmap ground,List<Disk> list){
            var size=Need(list.Count);Start(g,w,h,size,ground);Plate(g,size);var german=CultureInfo.GetCultureInfo("de-DE");
            for(int i=0;i<list.Count;i++){
                int row=i/3,inRow=Math.Min(3,list.Count-row*3);float cell=240f/inRow,x=4+cell*(i%3)+cell/2,y=42+row*102;var d=list[i];float used=d.Size>0?1-d.Free/(float)d.Size:0;bool full=used>.9f;
                Ring(g,x,y,28,used,full?Look.Danger:Look.Light,3);Look.Text(g,d.Name,"Segoe UI Light",19,Look.Ink,new RectangleF(x-28,y-16,56,32),StringAlignment.Center,false);
                double gb=d.Free/1073741824.0;Look.Text(g,(gb>=1000?(gb/1024).ToString("0.0",german)+" TB":Math.Floor(gb).ToString("0",german)+" GB")+" frei","Segoe UI",12.5f,full?Look.Danger:Look.Soft,new RectangleF(x-40,y+36,80,20),StringAlignment.Center,false);
            }
        }
    }
}
