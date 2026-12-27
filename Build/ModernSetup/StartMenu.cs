using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DarkCrystal {
    // Own start menu with tiles. Opens with the Windows key and the start button; when it is switched off, or while a program
    // with administrator rights is in front, the start menu that was there before opens as usual.
    sealed class StartMenu : Form {
        sealed class Spot{public RectangleF Area;public string Kind;public Search.Hit Hit;public string Text;public int Pin=-1;}
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string kind,string title);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string kind,string title);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Box box);
        [StructLayout(LayoutKind.Sequential)] struct Box{public int L,T,R,B;}
        const string Own="Software\\CrystalOS",Pins="StartPins";const int W=570,H=604,Columns=5,Most=15,Line=40,Lines=10;
        // Shown at the beginning, as far as they are installed. As soon as something is pinned by hand, the own list counts.
        static readonly string[] first={"Microsoft Edge","Explorer|Datei-Explorer","Discord","Steam","Epic Games Launcher","EA|EA app","Ubisoft Connect","VLC media player","Einstellungen","Rechner","Editor","Paint","Kurznotizen","Fotos","Microsoft Store","Terminal","Snipping Tool","Crystal OS","Windhawk","Uhr"};
        static readonly string[] foot={"open:ms-settings:|\uE713|Einstellungen","cmd:lock|\uE72E|PC sperren","cmd:sleep|\uE708|Energie sparen","cmd:restart|\uE777|Neu starten","cmd:off|\uE7E8|Herunterfahren"};
        readonly TextBox box=new Entry();readonly bool live;readonly StartKeys keys;readonly Icons icons;readonly System.Windows.Forms.Timer wait=new System.Windows.Forms.Timer{Interval=220},move=new System.Windows.Forms.Timer{Interval=15};readonly Stopwatch since=new Stopwatch();
        volatile List<Search.Hit> apps=new List<Search.Hit>();List<Search.Hit> recent=new List<Search.Hit>(),files=new List<Search.Hit>(),hits=new List<Search.Hit>();List<Spot> spots=new List<Spot>();List<string> pins;
        float zoom=1;int at=-1,over=-1,scroll=0,round=0,reading=0,fetching=0,drag=-1;bool all=false,dragging=false;Point down;Point target;string sure="";DateTime asked,read=DateTime.MinValue;ContextMenuStrip menu;

        public StartMenu(bool live){
            this.live=live;Text="CrystalOS Startmenü";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;BackColor=Look.Back;TopMost=true;KeyPreview=true;
            box.BorderStyle=BorderStyle.None;box.BackColor=Field;box.ForeColor=Look.Ink;box.MaxLength=120;Controls.Add(box);icons=new Icons(delegate{try{BeginInvoke(new Action(delegate{if(Visible)Invalidate();}));}catch(InvalidOperationException){}});
            box.TextChanged+=delegate{files=new List<Search.Hit>();scroll=0;sure="";Find();wait.Stop();wait.Start();};wait.Tick+=delegate{wait.Stop();FindFiles();};
            move.Tick+=delegate{Slide();};Deactivate+=delegate{if(menu==null||!menu.Visible)Hide();};pins=ReadPins();IntPtr force=Handle;if(!live)return;
            ReadApps();keys=new StartKeys(this,delegate{Toggle();});
        }
        // Says what can be typed, as long as nothing is typed.
        sealed class Entry : TextBox {
            protected override void WndProc(ref Message m){base.WndProc(ref m);if(m.Msg==0xF&&TextLength==0)using(var g=CreateGraphics()){g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;Look.Text(g,Hint,"Segoe UI",Font.Size*.95f,Look.Quiet,new RectangleF(3,-1,Width-3,Height),StringAlignment.Near,false);}}
        }
        const string Hint="Programme, Dateien oder Rechnung eintippen";
        static readonly Color Field=Color.FromArgb(21,21,24),Lit=Color.FromArgb(38,34,29),Edge=Color.FromArgb(110,92,66),Dim=Color.FromArgb(94,94,101);
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x80;p.ClassStyle|=0x20000;return p;}}
        protected override void Dispose(bool disposing){if(disposing){if(keys!=null)keys.Dispose();icons.Dispose();wait.Dispose();move.Dispose();if(menu!=null)menu.Dispose();}base.Dispose(disposing);}
        public void Check(){keys.Mouse(!Glow.Full());} // no part in the mouse of a game

        void Toggle(){if(Visible)Hide();else Open();}
        void Open(){
            if((DateTime.Now-read).TotalSeconds>45)ReadApps();ReadRecent();var screen=Screen.PrimaryScreen;zoom=screen.Bounds.Height/900f;int w=(int)(W*zoom),h=(int)(H*zoom);
            if(h>screen.WorkingArea.Height-16){zoom*=(screen.WorkingArea.Height-16f)/h;w=(int)(W*zoom);h=(int)(H*zoom);}
            // Above the start button: at the edge, or centred when the taskbar is centred.
            int x=screen.WorkingArea.X+(int)(10*zoom);Box b;IntPtr button=FindWindowEx(FindWindow("Shell_TrayWnd",null),IntPtr.Zero,"Start",null);if(button!=IntPtr.Zero&&GetWindowRect(button,out b)&&b.L-screen.Bounds.X>w/2)x=Math.Min(screen.WorkingArea.Right-w-8,(b.L+b.R-w)/2);
            target=new Point(x,screen.WorkingArea.Bottom-h-(int)(10*zoom));Size=new Size(w,h);using(var path=Shape.Round(new RectangleF(0,0,w,h),20*zoom))Region=new Region(path);
            var old=box.Font;box.Font=new Font("Segoe UI",16*zoom,GraphicsUnit.Pixel);if(old!=null&&old!=box.Font&&old!=DefaultFont)old.Dispose();box.SetBounds((int)(72*zoom),(int)(33*zoom),w-(int)(110*zoom),(int)(24*zoom));
            all=false;scroll=0;at=over=-1;sure="";drag=-1;dragging=false;pins=ReadPins();if(box.TextLength>0)box.Text="";else Find();
            Opacity=0;Location=new Point(target.X,target.Y+(int)(26*zoom));Show();since.Restart();move.Start();KeyHook.keybd_event(0xE8,0,0,IntPtr.Zero);KeyHook.keybd_event(0xE8,0,2,IntPtr.Zero);SetForegroundWindow(Handle);Activate();box.Focus();
        }
        void Slide(){double t=Math.Min(1,since.ElapsedMilliseconds/150.0),e=1-Math.Pow(1-t,3);Opacity=e;Location=new Point(target.X,target.Y+(int)((1-e)*26*zoom));if(t>=1)move.Stop();}

        void ReadApps(){
            if(Interlocked.Exchange(ref reading,1)==1)return;read=DateTime.Now;
            var thread=new Thread(delegate(){try{var list=Search.ListApps();if(list.Count>0){list.Sort(delegate(Search.Hit a,Search.Hit b){return string.Compare(a.Name,b.Name,StringComparison.CurrentCultureIgnoreCase);});apps=list;BeginInvoke(new Action(delegate{foreach(var p in Pinned())icons.Get(p.Target);if(Visible&&!dragging)Find();}));}}catch(InvalidOperationException){}catch(Exception ex){Note.Log("Startmenü: "+ex.Message);}finally{Interlocked.Exchange(ref reading,0);}});
            thread.SetApartmentState(ApartmentState.STA);thread.IsBackground=true;thread.Start();
        }
        void ReadRecent(){
            if(Interlocked.Exchange(ref fetching,1)==1)return;
            var thread=new Thread(delegate(){try{var list=Recent.Read(Environment.GetFolderPath(Environment.SpecialFolder.Recent),4);BeginInvoke(new Action(delegate{recent=list;if(Visible&&!dragging)Find();}));}catch(InvalidOperationException){}catch(Exception ex){Note.Log("Letzte Dateien: "+ex.Message);}finally{Interlocked.Exchange(ref fetching,0);}});
            thread.SetApartmentState(ApartmentState.STA);thread.IsBackground=true;thread.Start();
        }
        void FindFiles(){
            string text=box.Text.Trim();int mine=++round;if(text.Length<2)return;
            ThreadPool.QueueUserWorkItem(delegate{var found=Search.ReadIndex(text);try{BeginInvoke(new Action(delegate{if(mine!=round||!Visible||found.Count==0||sure.Length>0)return;string keep=Current==null||Current.Hit==null?"":Current.Hit.Target;files=found;Find();int i=spots.FindIndex(delegate(Spot s){return s.Hit!=null&&s.Hit.Target==keep;});if(i>=0)at=i;Invalidate();}));}catch(InvalidOperationException){}});
        }
        Spot Current{get{return at>=0&&at<spots.Count?spots[at]:null;}}

        static List<string> ReadPins(){using(var k=Registry.CurrentUser.OpenSubKey(Own)){var v=k==null?null:k.GetValue(Pins) as string[];return v==null?null:new List<string>(v);}}
        void SavePins(){using(var k=Registry.CurrentUser.CreateSubKey(Own))k.SetValue(Pins,pins.ToArray(),RegistryValueKind.MultiString);}
        List<Search.Hit> Pinned(){return Choose(apps,pins);}
        static List<Search.Hit> Choose(List<Search.Hit> apps,List<string> pins){
            var list=new List<Search.Hit>();
            if(pins!=null){foreach(string p in pins){var h=apps.Find(delegate(Search.Hit a){return a.Target==p;});if(h!=null)list.Add(h);}}
            else foreach(string names in first)foreach(string n in names.Split('|')){var h=apps.Find(delegate(Search.Hit a){return string.Equals(a.Name,n,StringComparison.CurrentCultureIgnoreCase);});if(h!=null&&!list.Contains(h)){list.Add(h);break;}}
            if(list.Count>Most)list.RemoveRange(Most,list.Count-Most);return list;
        }
        bool IsPinned(Search.Hit h){return Pinned().Contains(h);}
        // Programs that are gone at this moment keep their place in the list.
        void Pin(Search.Hit h,bool on){if(pins==null)pins=Pinned().ConvertAll(delegate(Search.Hit a){return a.Target;});pins.Remove(h.Target);if(on)pins.Add(h.Target);SavePins();Find();}
        void Shift(string what,string before){if(pins==null)pins=Pinned().ConvertAll(delegate(Search.Hit a){return a.Target;});int from=pins.IndexOf(what),to=pins.IndexOf(before);if(from<0||to<0||from==to)return;pins.RemoveAt(from);pins.Insert(to,what);SavePins();}

        bool Typed{get{return box.Text.Trim().Length>0;}}
        int Limit{get{return Math.Max(0,apps.Count-Lines);}}
        void Find(){
            string text=box.Text.Trim();if(text.Length>0)hits=Search.Collect(text,apps,files);
            scroll=Math.Max(0,Math.Min(scroll,Limit));spots=Build(text.Length>0,all,apps,hits,Pinned(),recent,scroll);if(text.Length>0)at=spots.FindIndex(delegate(Spot s){return s.Kind=="hit";});else if(at>=spots.Count)at=-1;over=-1;Invalidate();
        }
        static List<Spot> Build(bool typed,bool all,List<Search.Hit> apps,List<Search.Hit> hits,List<Search.Hit> pinned,List<Search.Hit> recent,int scroll){
            var list=new List<Spot>();
            if(typed)for(int i=0;i<hits.Count&&i<9;i++)list.Add(new Spot{Kind="hit",Hit=hits[i],Area=new RectangleF(20,84+i*48,530,44)});
            else if(all){list.Add(new Spot{Kind="back",Area=new RectangleF(20,80,120,28)});for(int i=0;i<Lines&&scroll+i<apps.Count;i++)list.Add(new Spot{Kind="app",Hit=apps[scroll+i],Area=new RectangleF(20,114+i*Line,516,Line-2)});}
            else{
                list.Add(new Spot{Kind="all",Area=new RectangleF(420,80,130,28)});for(int i=0;i<pinned.Count;i++)list.Add(new Spot{Kind="pin",Pin=i,Hit=pinned[i],Area=new RectangleF(20+i%Columns*106,112+i/Columns*98,100,92)});
                for(int i=0;i<recent.Count&&i<4;i++)list.Add(new Spot{Kind="recent",Hit=recent[i],Area=new RectangleF(20+i%2*266,442+i/2*38,260,34)});
            }
            list.Add(new Spot{Kind="user",Text="open:ms-settings:yourinfo",Area=new RectangleF(20,546,190,44)});for(int i=0;i<foot.Length;i++)list.Add(new Spot{Kind="foot",Text=foot[i],Area=new RectangleF(344+i*41,548,40,40)});return list;
        }

        void Run(Spot s){
            if(s==null)return;
            if(s.Kind=="all"||s.Kind=="back"){all=s.Kind=="all";scroll=0;at=-1;Find();return;}
            string act=s.Hit!=null?s.Hit.Target:s.Text.Split('|')[0];if(act.Length==0)return;
            if(act.StartsWith("say:")){Talk.Start(act.Substring(4),delegate{try{BeginInvoke(new Action(delegate{if(Visible)Find();}));}catch(InvalidOperationException){}});Find();return;}
            if(act.StartsWith("cmd:")&&Commands.Question(act)!=null){if(sure!=act){sure=act;asked=DateTime.Now;if(s.Hit!=null)s.Hit.Name=Commands.Question(act);Invalidate();return;}if((DateTime.Now-asked).TotalMilliseconds<600)return;}
            Hide();
            try{
                if((act.StartsWith("open:")||s.Hit!=null&&(s.Hit.Kind=="Programm"||s.Hit.Kind=="Einstellung"))&&Settings.Take(act.StartsWith("open:")?act.Substring(5):act))return;if(act.StartsWith("cmd:"))Commands.Run(act,Handle);else if(act.StartsWith("copy:"))Clipboard.SetText(act.Substring(5));
                else if(act.StartsWith("open:"))Process.Start(new ProcessStartInfo(act.Substring(5)){UseShellExecute=true});
                else if(s.Hit.Kind=="Programm")Process.Start(new ProcessStartInfo("explorer.exe","\"shell:AppsFolder\\"+act+"\""){UseShellExecute=false});
                else Process.Start(new ProcessStartInfo(act){UseShellExecute=true});
            }catch(Exception ex){Note.Log("Startmenü öffnet nicht: "+ex.Message);}
        }
        void Admin(Search.Hit h){Hide();try{Process.Start(new ProcessStartInfo("shell:AppsFolder\\"+h.Target){UseShellExecute=true,Verb="runas"});}catch(Exception ex){Note.Log("Als Administrator: "+ex.Message);}}
        void Choices(Spot s,Point p){
            if(s.Hit==null||s.Hit.Kind!="Programm")return;var hit=s.Hit;if(menu!=null)menu.Dispose();menu=new ContextMenuStrip{Renderer=new Dark(),ShowImageMargin=false,BackColor=Field,ForeColor=Look.Ink,Font=new Font("Segoe UI",14*zoom,GraphicsUnit.Pixel)};bool on=IsPinned(hit);
            menu.Items.Add(on?"Vom Start lösen":Pinned().Count<Most?"An Start anheften":"Start ist voll, erst etwas lösen",null,delegate{Pin(hit,!on);}).Enabled=on||Pinned().Count<Most;menu.Items.Add("Als Administrator starten",null,delegate{Admin(hit);});menu.Items.Add("Deinstallieren …",null,delegate{Hide();var w=new UninstallWindow(-1);w.Show();w.Activate();});
            foreach(ToolStripItem i in menu.Items)i.Padding=new Padding((int)(6*zoom),(int)(5*zoom),(int)(6*zoom),(int)(5*zoom));menu.Closed+=delegate{try{BeginInvoke(new Action(delegate{if(Visible&&ActiveForm!=this)Hide();}));}catch(InvalidOperationException){}};menu.Show(this,p);
        }
        internal sealed class Dark : ToolStripProfessionalRenderer {
            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){using(var b=new SolidBrush(e.Item.Selected&&e.Item.Enabled?Lit:Field))e.Graphics.FillRectangle(b,new Rectangle(Point.Empty,e.Item.Size));}
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(Field);}
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){using(var p=new Pen(Edge))e.Graphics.DrawRectangle(p,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);}
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){e.TextColor=e.Item.Enabled?e.Item.Selected?Look.Light:Look.Ink:Dim;base.OnRenderItemText(e);}
        }

        protected override bool ProcessCmdKey(ref Message m,Keys key){
            if(key==Keys.Escape){if(Typed)box.Text="";else if(all){all=false;Find();}else Hide();return true;}
            if(key==Keys.Enter){if((m.LParam.ToInt64()>>30&1)==0&&at>=0)Run(Current);return true;}
            if(key==Keys.Down||key==Keys.Up||key==Keys.Tab||(key==Keys.Left||key==Keys.Right)&&!Typed){Go(key==Keys.Tab?Keys.Right:key);return true;}
            if(all&&!Typed&&(key==Keys.PageDown||key==Keys.PageUp)){scroll+=key==Keys.PageDown?Lines:-Lines;Find();return true;}return base.ProcessCmdKey(ref m,key);
        }
        // The nearest place in the direction of the key.
        void Go(Keys key){
            sure="";if(at<0||at>=spots.Count){at=spots.FindIndex(delegate(Spot s){return s.Hit!=null;});Invalidate();return;}
            if(all&&!Typed&&spots[at].Kind=="app"){int i=at-1;if(key==Keys.Down&&i==Lines-1&&scroll<Limit){scroll++;int keep=at;Find();at=keep;return;}if(key==Keys.Up&&i==0&&scroll>0){scroll--;int keep=at;Find();at=keep;return;}}
            var c=spots[at].Area;float cx=c.X+c.Width/2,cy=c.Y+c.Height/2,best=float.MaxValue;int to=-1;
            for(int i=0;i<spots.Count;i++){if(i==at)continue;var a=spots[i].Area;float dx=a.X+a.Width/2-cx,dy=a.Y+a.Height/2-cy,ahead=key==Keys.Right?dx:key==Keys.Left?-dx:key==Keys.Down?dy:-dy,side=key==Keys.Right||key==Keys.Left?Math.Abs(dy):Math.Abs(dx);if(ahead<8)continue;float way=ahead+side*2.2f;if((key==Keys.Right||key==Keys.Left)&&side>30)way+=900;if(way<best){best=way;to=i;}}
            if(to>=0)at=to;Invalidate();
        }
        int At(Point p){return spots.FindIndex(delegate(Spot s){return s.Area.Contains(p.X/zoom,p.Y/zoom);});}
        protected override void OnMouseMove(MouseEventArgs e){
            int i=At(e.Location);if(drag>=0&&!dragging&&Math.Abs(e.X-down.X)+Math.Abs(e.Y-down.Y)>12*zoom)dragging=true;if(dragging){down=e.Location;over=i;Invalidate();return;}
            if(i==over)return;over=i;if(i>=0)at=i;Cursor=i>=0?Cursors.Hand:Cursors.Default;Invalidate();
        }
        protected override void OnMouseLeave(EventArgs e){if(over>=0){over=-1;Invalidate();}}
        protected override void OnMouseWheel(MouseEventArgs e){if(all&&!Typed){scroll-=Math.Sign(e.Delta)*3;Find();}}
        protected override void OnMouseDown(MouseEventArgs e){int i=At(e.Location);down=e.Location;drag=e.Button==MouseButtons.Left&&i>=0&&spots[i].Kind=="pin"?i:-1;dragging=false;}
        protected override void OnMouseUp(MouseEventArgs e){
            int i=At(e.Location);if(dragging){string what=spots[drag].Hit.Target;dragging=false;int from=drag;drag=-1;if(i>=0&&i!=from&&spots[i].Kind=="pin")Shift(what,spots[i].Hit.Target);Find();return;}drag=-1;box.Focus();if(i<0){sure="";Invalidate();return;}
            if(e.Button==MouseButtons.Right)Choices(spots[i],e.Location);else if(e.Button==MouseButtons.Left){if(sure.Length>0&&spots[i].Kind=="foot"&&!spots[i].Text.StartsWith(sure))sure="";Run(spots[i]);}
        }
        protected override void OnPaint(PaintEventArgs e){
            e.Graphics.ScaleTransform(zoom,zoom);Draw(e.Graphics,spots,at,dragging?drag:-1,new PointF(down.X/zoom,down.Y/zoom),box.TextLength==0,Typed,all,apps.Count,scroll,sure,icons.Get);
        }
        static void Fill(Graphics g,RectangleF r,float radius,Color fill,Color edge){using(var path=Shape.Round(r,radius)){using(var b=new SolidBrush(fill))g.FillPath(b,path);if(edge.A>0)using(var pen=new Pen(edge,1.2f))g.DrawPath(pen,path);}}
        static void Sign(Graphics g,string sign,float size,Color color,RectangleF r){Look.Text(g,sign,"Segoe Fluent Icons",size,color,r,StringAlignment.Center,false);}
        static string Glyph(Search.Hit h){string end=Path.GetExtension(h.Target).ToLowerInvariant();if(h.Kind.StartsWith("Ordner"))return "\uE8B7";if(".jpg.jpeg.png.gif.bmp.webp.heic".IndexOf(end)>=0&&end.Length>2)return "\uE8B9";if(".mp3.wav.flac.m4a.ogg.m3u".IndexOf(end)>=0&&end.Length>2)return "\uE8D6";if(".mp4.mkv.avi.mov.webm".IndexOf(end)>=0&&end.Length>2)return "\uE714";return "\uE8A5";}
        static void Picture(Graphics g,Func<string,Bitmap> icon,Search.Hit h,float x,float y,float size){
            var b=icon(h.Target);if(b!=null){g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(b,new RectangleF(x,y,size,size));}else{Fill(g,new RectangleF(x,y,size,size),size/4,Color.FromArgb(28,27,29),Look.Rest);Look.Text(g,h.Name.Substring(0,1),"Segoe UI",size*.5f,Look.Light,new RectangleF(x,y-1,size,size),StringAlignment.Center,false);}
        }
        static void Draw(Graphics g,List<Spot> spots,int at,int drag,PointF hand,bool empty,bool typed,bool all,int count,int scroll,string sure,Func<string,Bitmap> icon){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.Clear(Look.Back);
            using(var path=Shape.Round(new RectangleF(.8f,.8f,W-1.6f,H-1.6f),19))using(var pen=new Pen(Edge,1.4f))g.DrawPath(pen,path);
            Fill(g,new RectangleF(22,22,526,44),22,Field,Color.FromArgb(74,63,48));using(var pen=new Pen(Look.Light,2.2f))g.DrawEllipse(pen,42,36,16,16);Look.Glow(g,56,39,13,Look.Light,.7f);Look.Dot(g,56,39,3,Look.Spark);
            if(empty)Look.Text(g,Hint,"Segoe UI",15,Look.Quiet,new RectangleF(76,22,450,43),StringAlignment.Near,false);
            if(!typed){
                if(all){Look.Text(g,"Alle Programme","Segoe UI Semibold",14,Look.Light,new RectangleF(170,82,230,24),StringAlignment.Center,false);if(count>Lines){float size=Math.Max(28,Lines*Line*(float)Lines/count),y=114+(Lines*Line-size)*scroll/Math.Max(1,count-Lines);Fill(g,new RectangleF(543,y,4,size),2,Color.FromArgb(80,80,87),Color.Transparent);}}
                else{Look.Text(g,"Angeheftet","Segoe UI Semibold",14,Look.Light,new RectangleF(28,82,200,24),StringAlignment.Near,false);Look.Text(g,"Zuletzt geöffnet","Segoe UI Semibold",14,Look.Light,new RectangleF(28,412,240,24),StringAlignment.Near,false);
                    if(!spots.Exists(delegate(Spot s){return s.Kind=="recent";}))Look.Text(g,"Hier erscheinen deine letzten Dateien.","Segoe UI",13,Look.Quiet,new RectangleF(28,444,480,24),StringAlignment.Near,false);}
            }
            using(var pen=new Pen(Look.Rest,1))g.DrawLine(pen,1,532,W-1,532);string note=null;
            for(int i=0;i<spots.Count;i++){
                var s=spots[i];var r=s.Area;bool on=i==at;
                if(s.Kind=="all"||s.Kind=="back"){Look.Text(g,s.Kind=="all"?"Alle Programme  ›":"‹  Zurück","Segoe UI",13,on?Look.Spark:Look.Soft,new RectangleF(r.X+8,r.Y,r.Width-14,r.Height),s.Kind=="all"?StringAlignment.Far:StringAlignment.Near,false);continue;}
                if(s.Kind=="user"){if(on)Fill(g,r,12,Color.FromArgb(28,27,29),Color.Transparent);float x=r.X+24,y=r.Y+22;using(var pen=new Pen(Look.Light,2))g.DrawEllipse(pen,x-16,y-16,32,32);string who=Environment.UserName;Look.Text(g,who.Length>0?who.Substring(0,1):"•","Segoe UI",15,Look.Light,new RectangleF(x-16,y-17,32,32),StringAlignment.Center,false);if(sure.Length==0||typed)Look.Text(g,who,"Segoe UI",14,Look.Ink,new RectangleF(r.X+52,r.Y-1,r.Width-58,r.Height),StringAlignment.Near,false);continue;}
                if(s.Kind=="foot"){var p=s.Text.Split('|');bool hot=sure==p[0];if(on||hot)Fill(g,r,12,hot?Look.Light:Lit,Color.Transparent);Sign(g,p[1],17,hot?Look.Back:on?Look.Light:Look.Soft,r);if(hot&&!typed)note=p[0]=="cmd:off"?"Noch einmal: ausschalten":"Noch einmal: neu starten";else if(on&&sure.Length==0)note=p[2];continue;}
                if(s.Kind=="pin"){if(i==drag)continue;if(on)Fill(g,r,14,Lit,Edge);Picture(g,icon,s.Hit,r.X+30,r.Y+12,40);Look.Text(g,s.Hit.Name,"Segoe UI",12,on?Look.Ink:Look.Soft,new RectangleF(r.X+5,r.Y+62,r.Width-10,20),StringAlignment.Center,false);continue;}
                if(on)Fill(g,r,11,Lit,Color.Transparent);
                if(s.Kind=="recent"){Sign(g,Glyph(s.Hit),16,Look.Light,new RectangleF(r.X+8,r.Y,26,r.Height));Look.Text(g,s.Hit.Name,"Segoe UI",13,on?Look.Ink:Look.Soft,new RectangleF(r.X+42,r.Y-1,r.Width-50,r.Height),StringAlignment.Near,false);continue;}
                if(s.Kind=="app"){Picture(g,icon,s.Hit,r.X+12,r.Y+6,26);Look.Text(g,s.Hit.Name,"Segoe UI",14,on?Look.Ink:Look.Soft,new RectangleF(r.X+52,r.Y-1,r.Width-70,r.Height),StringAlignment.Near,false);continue;}
                if(s.Hit.Kind=="Programm")Picture(g,icon,s.Hit,r.X+12,r.Y+8,28);else{if(on)Look.Glow(g,r.X+26,r.Y+22,18,Look.Light,.6f);Look.Dot(g,r.X+26,r.Y+22,on?4.5f:3,on?Look.Spark:Dim);}
                Look.Text(g,s.Hit.Name,on?"Segoe UI Semibold":"Segoe UI",15,on?Look.Ink:Look.Soft,new RectangleF(r.X+54,r.Y-1,r.Width-190,r.Height),StringAlignment.Near,false);Look.Text(g,s.Hit.Kind,"Segoe UI",12,Look.Quiet,new RectangleF(r.Right-130,r.Y-1,118,r.Height),StringAlignment.Far,false);
            }
            if(note!=null)Look.Text(g,note,"Segoe UI",13,sure.Length>0?Look.Light:Look.Quiet,new RectangleF(170,548,166,39),StringAlignment.Far,false);
            if(drag>=0&&drag<spots.Count){Look.Glow(g,hand.X,hand.Y,44,Look.Light,.35f);Picture(g,icon,spots[drag].Hit,hand.X-22,hand.Y-22,44);}
        }

        // Pictures for the tests: tiles, all programs, search.
        public static Bitmap Sample(int what){
            var list=new List<Search.Hit>();foreach(string n in "Crystal OS|Discord|EA|Editor|Einstellungen|Epic Games Launcher|Fotos|Kurznotizen|Microsoft Edge|Microsoft Store|Paint|Rechner|Steam|Terminal|Ubisoft Connect|VLC media player|Windhawk".Split('|'))list.Add(new Search.Hit{Name=n,Kind="Programm",Target=n});
            var last=new List<Search.Hit>{new Search.Hit{Name="Rechnung.pdf",Kind="15:20 Uhr",Target="a.pdf"},new Search.Hit{Name="Urlaub.jpg",Kind="gestern",Target="a.jpg"},new Search.Hit{Name="Projekte",Kind="Ordner, gestern",Target="a"},new Search.Hit{Name="Playlist.mp3",Kind="gestern",Target="a.mp3"}};
            var hits=Search.Collect("ed",list,new List<Search.Hit>());var spots=Build(what==2,what==1,list,hits,Choose(list,null),last,0);var b=new Bitmap((int)(W*1.4f),(int)(H*1.4f));using(var g=Graphics.FromImage(b)){g.ScaleTransform(1.4f,1.4f);Draw(g,spots,what==2?0:what==3?-1:2,-1,PointF.Empty,what!=2,what==2,what==1,list.Count,0,what==3?"cmd:off":"",delegate(string s){return null;});}return b;
        }
        public static string Test(){
            var bad=new List<string>();var list=new List<Search.Hit>();for(int i=0;i<40;i++)list.Add(new Search.Hit{Name="Programm "+i,Kind="Programm",Target="p"+i});list.Add(new Search.Hit{Name="Steam",Kind="Programm",Target="steam"});
            if(Choose(list,null).Count!=1)bad.Add("Vorauswahl");if(Choose(list,new List<string>{"p3","weg","p1"}).Count!=2||Choose(list,new List<string>{"p3","weg","p1"})[1].Target!="p1")bad.Add("Reihenfolge");
            var all=new List<string>();foreach(var h in list)all.Add(h.Target);if(Choose(list,all).Count!=Most)bad.Add("Höchstzahl");
            foreach(int mode in new[]{0,1,2}){var spots=Build(mode==2,mode==1,list,list,Choose(list,all),new List<Search.Hit>{list[0],list[1],list[2],list[3]},mode==1?31:0);var frame=new RectangleF(0,0,W,H);for(int i=0;i<spots.Count;i++){if(!frame.Contains(spots[i].Area))bad.Add("außerhalb "+mode+" "+spots[i].Kind);for(int j=0;j<i;j++)if(spots[i].Area.IntersectsWith(spots[j].Area))bad.Add("überschneidet "+mode+" "+spots[i].Kind);}}
            using(var one=Icons.Load("Microsoft.Windows.Explorer",48))if(one==null)bad.Add("Symbol laden");return string.Join("; ",bad.ToArray());
        }

        // Finished pictures of the programs, read one after the other in a thread of its own.
        sealed class Icons : IDisposable {
            [StructLayout(LayoutKind.Sequential)] struct Sz{public int W,H;}
            [ComImport,Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IFactory{[PreserveSig] int GetImage(Sz size,int flags,out IntPtr bitmap);}
            [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path,IntPtr context,ref Guid id,[MarshalAs(UnmanagedType.IUnknown)] out object item);
            [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr item);
            readonly Dictionary<string,Bitmap> known=new Dictionary<string,Bitmap>();readonly Queue<string> open=new Queue<string>();readonly AutoResetEvent wake=new AutoResetEvent(false);readonly Action ready;volatile bool stop=false;Thread thread;
            public Icons(Action ready){this.ready=ready;}
            public Bitmap Get(string app){
                Bitmap b;lock(known){if(known.TryGetValue(app,out b))return b;known[app]=null;open.Enqueue(app);}
                if(thread==null){thread=new Thread(Work){IsBackground=true,Name="Programm-Symbole",Priority=ThreadPriority.BelowNormal};thread.SetApartmentState(ApartmentState.STA);thread.Start();}wake.Set();return null;
            }
            void Work(){
                while(!stop){
                    string app=null;int left;lock(known){if(open.Count>0)app=open.Dequeue();left=open.Count;}if(app==null){wake.WaitOne();continue;}
                    Bitmap b=null;try{b=Load(app,96);}catch(Exception ex){Note.Log("Symbol: "+ex.Message);}lock(known)known[app]=b;if(left%4==0)ready();
                }
            }
            public static Bitmap Load(string app,int size){
                var id=typeof(IFactory).GUID;object item;if(SHCreateItemFromParsingName("shell:AppsFolder\\"+app,IntPtr.Zero,ref id,out item)!=0||item==null)return null;IntPtr handle;
                try{if(((IFactory)item).GetImage(new Sz{W=size,H=size},5,out handle)!=0||handle==IntPtr.Zero)return null;}finally{Marshal.ReleaseComObject(item);}
                try{
                    using(var raw=Image.FromHbitmap(handle)){ // the copy forgets that there is transparency, the bytes do not
                        if(Image.GetPixelFormatSize(raw.PixelFormat)!=32)return new Bitmap(raw);var area=new Rectangle(Point.Empty,raw.Size);var data=raw.LockBits(area,ImageLockMode.ReadOnly,raw.PixelFormat);
                        try{using(var view=new Bitmap(raw.Width,raw.Height,data.Stride,PixelFormat.Format32bppPArgb,data.Scan0)){var b=new Bitmap(raw.Width,raw.Height,PixelFormat.Format32bppPArgb);using(var g=Graphics.FromImage(b))g.DrawImageUnscaled(view,0,0);return b;}}finally{raw.UnlockBits(data);}
                    }
                }finally{DeleteObject(handle);}
            }
            public void Dispose(){stop=true;wake.Set();}
        }
    }

    // Windows key alone, Ctrl + Esc and a click on the start button. The hooks have a thread of their own, so the keyboard never
    // waits for a window. Combinations such as Windows + E reach Windows unchanged.
    sealed class StartKeys : IDisposable {
        delegate IntPtr Hook(int code,IntPtr message,IntPtr data);
        [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int kind,Hook hook,IntPtr module,uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,StringBuilder text,int size);
        [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,Input[] inputs,int size);
        [StructLayout(LayoutKind.Sequential)] struct Input{public int Type;int pad;public ushort Key,Scan;public uint Flags,Time;public IntPtr Extra;long rest;}
        static readonly IntPtr Mark=new IntPtr(0x43525953);public static volatile bool Joined; // set by our other hooks when they keep a key: the Windows key was not pressed alone
        // Pure logic, so it can be tested without a keyboard. 0 let through, 1 swallow, 2 swallow and open, 3 replace the release and open.
        public sealed class Logic {
            int held=0;bool alone=false,escape=false,click=false;
            public int Key(int key,bool press,bool ctrl){
                if(key==0xE8)return 0;
                if(key==0x5B||key==0x5C){if(press){if(held==0){held=key;alone=true;}else if(held!=key)alone=false;return 0;}bool open=alone&&held==key;if(held==key)held=0;alone=false;return open?3:0;}
                if(press)alone=false;
                if(key==0x1B){if(press&&ctrl&&held==0){bool again=escape;escape=true;return again?1:2;}if(!press&&escape){escape=false;return 1;}}return 0;
            }
            public int Mouse(bool press,bool onStart){if(press){alone=false;click=onStart;return onStart?2:0;}bool mine=click;click=false;return mine?1:0;}
            public void Other(){alone=false;}public void Release(){held=0;alone=false;}
        }
        readonly Hook keyCall,mouseCall;IntPtr keyHook,mouseHook;readonly Logic logic=new Logic();readonly Thread thread;readonly Form owner;readonly Action open;Control post;readonly ManualResetEvent ready=new ManualResetEvent(false);bool mouse=true;Exception error;
        public StartKeys(Form owner,Action open){
            this.owner=owner;this.open=open;keyCall=Keyboard;mouseCall=Pointer;
            thread=new Thread(delegate(){try{post=new Control();IntPtr force=post.Handle;keyHook=SetWindowsHookEx(13,keyCall,GetModuleHandle(null),0);if(keyHook==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();mouseHook=SetWindowsHookEx(14,mouseCall,GetModuleHandle(null),0);}catch(Exception ex){error=ex;ready.Set();return;}ready.Set();Application.Run();}){IsBackground=true,Name="Startmenü-Tasten",Priority=ThreadPriority.Highest};
            thread.SetApartmentState(ApartmentState.STA);thread.Start();ready.WaitOne();if(error!=null)throw error;
        }
        public void Mouse(bool on){if(on==mouse)return;mouse=on;post.BeginInvoke(new Action(delegate{if(on&&mouseHook==IntPtr.Zero)mouseHook=SetWindowsHookEx(14,mouseCall,GetModuleHandle(null),0);else if(!on&&mouseHook!=IntPtr.Zero){UnhookWindowsHookEx(mouseHook);mouseHook=IntPtr.Zero;}}));}
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr window);
        static string Kind(IntPtr window){var name=new StringBuilder(32);return GetClassName(window,name,32)>0?name.ToString():"";}
        // Windows has a "Start" inside the taskbar; StartAllBack puts a button of its own over it, which belongs to the taskbar.
        static bool IsStart(IntPtr window){string kind=Kind(window);return kind=="Start"||kind=="Button"&&Kind(GetParent(window)).EndsWith("TrayWnd");}
        void Tell(){try{owner.BeginInvoke(open);}catch(InvalidOperationException){}}
        static Input Make(int key,bool up){return new Input{Type=1,Key=(ushort)key,Flags=(up?2u:0u)|(key==0x5B||key==0x5C?1u:0u),Extra=Mark};}
        IntPtr Keyboard(int code,IntPtr message,IntPtr data){
            if(code>=0&&Marshal.ReadIntPtr(data,16)!=Mark){
                int m=message.ToInt32(),key=Marshal.ReadInt32(data);bool press=m==0x100||m==0x104;
                // After Windows + L the release is never seen here. The state of the key does not contain this press yet.
                if(press&&(key==0x5B||key==0x5C)&&!KeyHook.Down(0x5B)&&!KeyHook.Down(0x5C))logic.Release();
                if(Joined){Joined=false;logic.Other();}int what=logic.Key(key,press,KeyHook.Down(0x11)&&!KeyHook.Down(0x10)&&!KeyHook.Down(0x12));
                if(what==3){
                    // Another key before the release: Windows takes it for a combination and keeps its own menu closed.
                    var send=new[]{Make(0xE8,false),Make(0xE8,true),Make(key,true)};if(SendInput(3,send,Marshal.SizeOf(typeof(Input)))==3){Tell();return new IntPtr(1);}
                }else if(what>0){if(what==2)Tell();return new IntPtr(1);}
            }
            return CallNextHookEx(keyHook,code,message,data);
        }
        IntPtr Pointer(int code,IntPtr message,IntPtr data){
            if(code>=0){int m=message.ToInt32();
                if(m==0x201||m==0x202){bool start=m==0x201&&IsStart(WindowFromPoint(new Point(Marshal.ReadInt32(data),Marshal.ReadInt32(data,4))));int what=logic.Mouse(m==0x201,start);if(what==2)Tell();if(what>0)return new IntPtr(1);}
                else if(m!=0x200)logic.Other();}
            return CallNextHookEx(mouseHook,code,message,data);
        }
        public void Dispose(){if(post!=null&&post.IsHandleCreated)post.BeginInvoke(new Action(delegate{UnhookWindowsHookEx(keyHook);if(mouseHook!=IntPtr.Zero)UnhookWindowsHookEx(mouseHook);Application.ExitThread();}));}
        public static string Test(){
            var bad=new List<string>();Func<string,string> run=delegate(string s){var l=new Logic();var r=new StringBuilder();foreach(string t in s.Split(' '))r.Append(t[0]=='M'?l.Mouse(t[1]=='+',t.EndsWith("s")):l.Key(int.Parse(t.Substring(1),System.Globalization.NumberStyles.HexNumber),t[0]=='+',t[1]=='1'&&t[2]=='B'));return r.ToString();};
            Action<string,string> want=delegate(string s,string w){string r=run(s);if(r!=w)bad.Add(s+" -> "+r);};
            want("+5B -5B","03");want("+5B +5B -5B","003");want("+5B +45 -45 -5B","0000");want("+5B +56 -5B -56 +5B -5B","000003");want("+5B +5C -5C -5B","0000");want("+5B M+ M- -5B","0000");want("M+s M-","21");want("M+ M-","00");want("+1B +1B -1B","211");want("+5C -5C","03");want("+A0 +5B -5B -A0","0030");
            if(Marshal.SizeOf(typeof(Input))!=40)bad.Add("Größe "+Marshal.SizeOf(typeof(Input)));return string.Join("; ",bad.ToArray());
        }
    }
}
