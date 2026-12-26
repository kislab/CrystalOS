using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DarkCrystal {
    // How far the program buttons in the taskbar reach. They are asked through the accessibility interface, which only reads.
    static class Buttons {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string name,string title);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string name,string title);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr window);
        [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr window,uint id,ref Guid kind,[MarshalAs(UnmanagedType.Interface)] out object item);
        [DllImport("oleacc.dll")] static extern int AccessibleChildren(Accessibility.IAccessible item,int first,int count,[Out,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=2)] object[] children,out int got);
        static int busy=0;public static volatile int Edge=-1; // -1: not known
        public static void Poll(Action changed){
            if(Interlocked.Exchange(ref busy,1)==1)return;
            ThreadPool.QueueUserWorkItem(delegate{int now=-1;try{now=Read();}catch(Exception){}bool other=now!=Edge;Edge=now;Interlocked.Exchange(ref busy,0);if(other&&changed!=null)changed();});
        }
        public static int Read(){
            IntPtr list=FindWindow("Shell_TrayWnd",null);foreach(string name in new[]{"ReBarWindow32","MSTaskSwWClass","MSTaskListWClass"}){if(list==IntPtr.Zero)return -1;list=FindWindowEx(list,IntPtr.Zero,name,null);}
            if(list==IntPtr.Zero||IsHungAppWindow(list))return Edge;
            var kind=new Guid("618736E0-3C3D-11CF-810C-00AA00389B71");object found;if(AccessibleObjectFromWindow(list,0xFFFFFFFC,ref kind,out found)!=0)return -1;
            var item=found as Accessibility.IAccessible;if(item==null)return -1;int edge=-1,count=item.accChildCount,got;if(count<1)return -1;var children=new object[count];AccessibleChildren(item,0,count,children,out got);
            for(int i=0;i<got;i++){int x,y,w,h;var own=children[i] as Accessibility.IAccessible;try{if(own!=null)own.accLocation(out x,out y,out w,out h,0);else item.accLocation(out x,out y,out w,out h,children[i]);}catch(COMException){continue;}catch(ArgumentException){continue;}if(w>0)edge=Math.Max(edge,x+w);}
            return edge;
        }
    }

    // Widgets in the taskbar, directly to the left of the notification area. Which ones lie here is chosen in the window "Crystal OS".
    // The strip belongs to the taskbar: it hides with it, lies in front of it and disappears with Explorer (the helper builds a new one).
    sealed class Strip : Overlay {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string name,string title);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string name,string title);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Box box);
        [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] static extern IntPtr SetLong(IntPtr window,int index,IntPtr value);
        [StructLayout(LayoutKind.Sequential)] struct Box{public int L,T,R,B;}
        static readonly string[] order={"Drives","Music","Widget"};static bool flat=true; // from left to right
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=250};int tick=0,right=0,left=0;float load=0;bool over=false;Rectangle bar;
        public static bool Wants(string key){return Desk.Get(key+"Bar",0)==1&&flat;}
        public static bool Needed{get{Side();return Lying().Count>0&&Tray!=IntPtr.Zero;}}
        static IntPtr Tray{get{return FindWindow("Shell_TrayWnd",null);}}
        // On a taskbar at the side of the screen there is no room; the widgets then stay on the desktop.
        static void Side(){Box b;IntPtr tray=Tray;if(tray!=IntPtr.Zero&&GetWindowRect(tray,out b))flat=b.R-b.L>b.B-b.T;}
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle&=~0x20;return p;}} // clickable
        public Strip(){Text="CrystalOS Taskleiste";Sensors.Cpu();Flow.Refresh();timer.Tick+=delegate{Step();};timer.Start();}
        protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
        public void Begin(){SetLong(Handle,-8,Tray);Step();}
        static List<string> Lying(){var list=new List<string>();foreach(string key in order)if(Wants(key)&&Desk.Get(key,1)==1&&(key!="Widget"||Parts.Any(true)))list.Add(key);return list;}
        void Step(){
            IntPtr tray=Tray;Box t,n;if(tray==IntPtr.Zero||!GetWindowRect(tray,out t))return;var screen=Screen.PrimaryScreen.Bounds;
            if(!IsWindowVisible(tray)||t.T>=screen.Bottom-4||t.B<=screen.Top+4||Glow.Full()){if(Visible)Hide();return;}
            IntPtr notes=FindWindowEx(tray,IntPtr.Zero,"TrayNotifyWnd",null);int end=notes!=IntPtr.Zero&&GetWindowRect(notes,out n)&&n.L>t.L?n.L:t.R-300;
            var now=Rectangle.FromLTRB(t.L,t.T,t.R,t.B);bool moved=now!=bar||end!=right;bar=now;right=end;
            if(tick%2==0)Buttons.Poll(Again);
            if(tick++%4==0){
                var keys=Lying();if(keys.Contains("Widget")){load+=(Sensors.Cpu()-load)*.6f;Flow.Refresh();if(tick%20==1)Sensors.Refresh();}
                if(keys.Contains("Music")&&tick%8==1)Media.Refresh(0,Again);if(keys.Contains("Drives"))Drives.Poll();moved=true;
            }
            if(moved)Paint1();
        }
        void Again(){try{if(IsHandleCreated)BeginInvoke(new Action(Paint1));}catch(InvalidOperationException){}}
        void Paint1(){
            if(bar.Height<1)return;bool[] on;var keys=Fitting(out on);if(keys.Count==0){Hide();return;}
            using(var picture=Draw(bar.Height,keys,load,Sensors.Ram(),Flow.Gpu,Flow.Down,Flow.Up,Media.Now,DateTime.UtcNow,Drives.Now,over,on)){left=right-picture.Width-(int)(6*bar.Height/40f);if(!Visible){Show();SetLong(Handle,-8,Tray);}Put(picture,left,bar.Top,255);}
        }
        // The programs come first: what does not fit beside their buttons is left out and returns as soon as there is room again.
        List<string> Fitting(out bool[] on){
            float u=bar.Height/40f;int edge=Buttons.Edge;if(edge<0)edge=bar.Left+bar.Width*2/3;return Fit(Lying(),Parts.Now,Drives.Now.Count,(right-edge)/u-14,out on);
        }
        public static List<string> Fit(List<string> keys,bool[] show,int disks,float room,out bool[] on){
            var left=new List<string>(keys);on=(bool[])show.Clone();
            for(int step=0;left.Count>0&&All(left,disks,on)>room;step++){
                int at=left.IndexOf("Music");
                if(step==0){if(at>=0)left[at]="Ring";}else if(step==1)left.Remove("Drives");else if(step==2)left.Remove("Ring");
                else if(step==3)on[4]=on[5]=false;else if(step==4)on[3]=false;else if(step==5)on[2]=false;else left.Clear();
                if(!(on[1]||on[2]||on[3]||on[4]||on[5]))left.Remove("Widget");
            }
            return left;
        }
        public static float All(List<string> keys,int disks,bool[] on){float all=-Gap;foreach(string key in keys)all+=Wide(key,disks,on)+Gap;return all;}
        // The play ring is the only part that can be pressed.
        bool Play(Point p){
            bool[] on;var keys=Fitting(out on);if(Media.Now==null||!(keys.Contains("Music")||keys.Contains("Ring")))return false;
            float u=bar.Height/40f,x=p.X/u-(keys.Contains("Drives")?Wide("Drives",Drives.Now.Count,null)+Gap:0);return x>=4&&x<=36;
        }
        protected override void OnMouseMove(MouseEventArgs e){bool now=Play(e.Location);Cursor=now?Cursors.Hand:Cursors.Default;if(now!=over){over=now;Paint1();}}
        protected override void OnMouseLeave(EventArgs e){if(over){over=false;Paint1();}}
        protected override void OnMouseUp(MouseEventArgs e){if(e.Button==MouseButtons.Left&&Play(e.Location))Media.Refresh(2,Again);}
        const float Gap=10;
        static float Wide(string key,int disks,bool[] on){return key=="Widget"?((on[1]?1:0)+(on[2]?1:0)+(on[3]?1:0))*44+(on[4]||on[5]?90:0):key=="Music"?176:key=="Ring"?40:Math.Max(1,Math.Min(3,disks))*70;}
        public static Bitmap Draw(int height,List<string> keys,float load,int ram,int gpu,double down,double up,Media.State music,DateTime now,List<Drives.Disk> disks,bool over,bool[] on){
            float u=height/40f,all=All(keys,disks.Count,on);var picture=new Bitmap((int)Math.Ceiling(all*u),height,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(picture)){
                g.Clear(Color.FromArgb(1,0,0,0));g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.ScaleTransform(u,u);
                float x=0;foreach(string key in keys){if(key=="Widget")Numbers(g,x,load,ram,gpu,down,up,on);else if(key=="Music"||key=="Ring")Song(g,x,music,now,over,key=="Ring");else Disks(g,x,disks);x+=Wide(key,disks.Count,on)+Gap;}
            }
            return picture;
        }
        static void Numbers(Graphics g,float x,float load,int ram,int gpu,double down,double up,bool[] on){
            string[] value={Math.Round(load*100)+" %",ram+" %",gpu<0?"–":gpu+" %"},name={"CPU","RAM","GPU"};
            for(int i=0;i<3;i++){if(!on[1+i])continue;Look.Text(g,value[i],"Segoe UI Semibold",12.5f,Look.Ink,new RectangleF(x,3,44,18),StringAlignment.Center,false);Look.Text(g,name[i],"Segoe UI",10,Look.Quiet,new RectangleF(x,20,44,15),StringAlignment.Center,false);x+=44;}
            for(int i=0;i<2;i++){
                if(!on[4+i])continue;double v=i==0?down:up;float y=!on[4]||!on[5]?20:i==0?11.5f:27.5f,s=i==0?1:-1,ax=x+10;
                using(var pen=new Pen(v>=1024?Look.Light:Look.Quiet,1.5f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){g.DrawLine(pen,ax,y-4*s,ax,y+4*s);g.DrawLines(pen,new[]{new PointF(ax-3,y+s),new PointF(ax,y+4*s),new PointF(ax+3,y+s)});}
                Look.Text(g,Flow.Text(v),"Segoe UI",11.5f,v<0?Look.Quiet:Look.Soft,new RectangleF(x+19,y-9,71,18),StringAlignment.Near,false);
            }
        }
        static void Song(Graphics g,float x,Media.State s,DateTime now,bool over,bool small){
            Tile.Ring(g,x+20,20,13,Media.Part(s,now),Look.Light,2);
            using(var fill=new SolidBrush(s==null?Color.FromArgb(94,94,101):over?Look.Spark:Look.Light)){if(s!=null&&s.Playing){g.FillRectangle(fill,x+16,15.5f,2.8f,9);g.FillRectangle(fill,x+21.2f,15.5f,2.8f,9);}else g.FillPolygon(fill,new[]{new PointF(x+17,15),new PointF(x+17,25),new PointF(x+25.5f,20)});}
            if(small)return;
            Look.Text(g,s==null?"Keine Musik":s.Title,"Segoe UI Semibold",12,s==null?Look.Quiet:Look.Ink,new RectangleF(x+42,3,134,18),StringAlignment.Near,false);
            Look.Text(g,s==null?"Startet mit dem Player":s.Artist,"Segoe UI",10.5f,Look.Quiet,new RectangleF(x+42,20,134,15),StringAlignment.Near,false);
        }
        static void Disks(Graphics g,float x,List<Drives.Disk> disks){
            for(int i=0;i<Math.Min(3,disks.Count);i++){
                var d=disks[i];float used=d.Size>0?1-d.Free/(float)d.Size:0,at=x+i*70;bool full=used>.9f;double gb=d.Free/1073741824.0;
                Tile.Ring(g,at+16,20,11,used,full?Look.Danger:Look.Light,2);Look.Text(g,d.Name.Substring(0,1),"Segoe UI",11,Look.Ink,new RectangleF(at+5,11,22,18),StringAlignment.Center,false);
                Look.Text(g,gb>=1000?(gb/1024).ToString("0.0",CultureInfo.GetCultureInfo("de-DE")):Math.Floor(gb).ToString("0"),"Segoe UI Semibold",12,full?Look.Danger:Look.Ink,new RectangleF(at+32,3,38,18),StringAlignment.Near,false);
                Look.Text(g,gb>=1000?"TB frei":"GB frei","Segoe UI",10,Look.Quiet,new RectangleF(at+32,20,38,15),StringAlignment.Near,false);
            }
        }
    }
}