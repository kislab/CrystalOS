using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace DarkCrystal {
    // Quick settings above the clock (draft 1): six tiles and two sliders. Windows + A or a click on sound, network or battery.
    sealed class Quick : Form {
        public sealed class Tile1{public string Icon="",Title="",Text="…";public bool On,More,Dead;}
        // Everything that is shown. It is read in the background, so the window is there at once with the last known values.
        public sealed class State{public readonly Tile1[] Tiles=new Tile1[6];public float Sound=-1,Light=-1;public bool Mute,Cable;public string Device="";public int Devices,Pace=-1;}
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        readonly System.Windows.Forms.Timer move=new System.Windows.Forms.Timer{Interval=15},again=new System.Windows.Forms.Timer{Interval=3000};readonly Stopwatch since=new Stopwatch();
        State now=Empty();float zoom=1;int hover=-1,drag=-1,reading=0;Point target;string word="";readonly bool live;QuickKeys keys;
        // Changes run one after the other in their own thread. Of a slider only the latest value counts.
        readonly object gate=new object();readonly List<Action> work=new List<Action>();float? wantSound,wantLight;bool working=false;int version=0;
        const float W=400,H=376;

        public Quick(bool live){
            this.live=live;Text="Crystal OS Schnelleinstellungen";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;BackColor=Look.Back;DoubleBuffered=true;KeyPreview=true;
            move.Tick+=delegate{Slide();};again.Tick+=delegate{Read();};Deactivate+=delegate{Shut();};IntPtr force=Handle;if(!live)return;keys=new QuickKeys(this,Toggle);Read();
        }
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x80;p.ClassStyle|=0x20000;return p;}}
        protected override void Dispose(bool disposing){if(disposing){if(keys!=null)keys.Dispose();move.Dispose();again.Dispose();}base.Dispose(disposing);}
        public void Check(){if(keys!=null)keys.Check(!Glow.Full());}
        void Shut(){again.Stop();drag=-1;Capture=false;if(Visible)Hide();}
        void Toggle(){if(Visible)Shut();else Open();}
        void Open(){
            var s=Screen.PrimaryScreen;using(var g=Graphics.FromHwnd(IntPtr.Zero))zoom=Math.Min(g.DpiX/96f*1.05f,s.WorkingArea.Height/420f);int w=(int)(W*zoom),h=(int)(H*zoom);Size=new Size(w,h);using(var path=Shape.Round(new RectangleF(0,0,w,h),16*zoom))Region=new Region(path);
            target=new Point(s.WorkingArea.Right-w-(int)(12*zoom),s.WorkingArea.Bottom-h-(int)(10*zoom));word="";hover=-1;Opacity=0;Location=new Point(target.X,target.Y+(int)(22*zoom));Show();since.Restart();move.Start();
            KeyHook.keybd_event(0xE8,0,0,IntPtr.Zero);KeyHook.keybd_event(0xE8,0,2,IntPtr.Zero);SetForegroundWindow(Handle);Activate();Read();again.Start();
        }
        void Slide(){float t=Math.Min(1,since.ElapsedMilliseconds/170f),k=1-(1-t)*(1-t)*(1-t);Opacity=k;Location=new Point(target.X,target.Y+(int)(22*zoom*(1-k)));if(t>=1)move.Stop();}

        static State Empty(){
            var s=new State();string[] all={"\uE701|WLAN","\uE702|Bluetooth","\uE709|Flugzeug","\uE708|Nachtlicht","\uE793|Dunkel","\uE945|Energie"};
            for(int i=0;i<6;i++){var p=all[i].Split('|');s.Tiles[i]=new Tile1{Icon=p[0],Title=p[1],More=i!=2&&i!=4};}return s;
        }
        public static State Sample(){var s=Empty();s.Sound=.68f;s.Light=.8f;s.Device="Lautsprecher (Realtek)";s.Devices=2;string[] t={"FRITZ!Box","An","Aus","Aus","An","Ausgewogen"};for(int i=0;i<6;i++){s.Tiles[i].Text=t[i];s.Tiles[i].On=i==0||i==1||i==4;}return s;}
        static bool Try(Action part){try{part();return true;}catch(Exception){return false;}}
        // The name of the network that is in use, as Windows shows it.
        static string Network(){
            object m=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")));
            try{foreach(object n in (System.Collections.IEnumerable)m.GetType().InvokeMember("GetNetworks",BindingFlags.InvokeMethod,null,m,new object[]{1}))return Convert.ToString(n.GetType().InvokeMember("GetName",BindingFlags.InvokeMethod,null,n,null));return "";}finally{Marshal.ReleaseComObject(m);}
        }
        static bool Up(NetworkInterfaceType kind){foreach(var n in NetworkInterface.GetAllNetworkInterfaces())if(n.OperationalStatus==OperationalStatus.Up&&n.NetworkInterfaceType==kind&&n.GetIPProperties().GatewayAddresses.Count>0)return true;return false;}
        static readonly string[] paces={"Sparsam","Ausgewogen","Schnell"};
        public static State Look1(){
            var s=Empty();bool? air=null,blue=null;Try(delegate{air=Pc.Air(false);});Try(delegate{blue=Pc.Air(true);});var t=s.Tiles;
            bool cable=false;Try(delegate{cable=Up(NetworkInterfaceType.Ethernet);});string name="";Try(delegate{name=Network();});
            if(air==null){s.Cable=true;t[0].Icon="\uE839";t[0].Title="Internet";t[0].On=cable||name.Length>0;t[0].Text=cable?"Über Kabel":t[0].On?name:"Getrennt";}
            else{bool linked=false;if(air.Value)Try(delegate{linked=Up(NetworkInterfaceType.Wireless80211);});t[0].On=air.Value;t[0].Text=!air.Value?"Aus":linked&&!cable&&name.Length>0?name:linked?"Verbunden":"Nicht verbunden";}
            t[1].Dead=blue==null;t[1].On=blue==true;t[1].Text=blue==null?"Nicht vorhanden":blue.Value?"An":"Aus";
            bool radio=air!=null||blue!=null;t[2].Dead=!radio;t[2].On=radio&&air!=true&&blue!=true;t[2].Text=!radio?"Kein Funk":t[2].On?"An":"Aus";
            bool? night=null;Try(delegate{night=Pc.Night();});t[3].On=night==true;t[3].Text=night==true?"An":"Aus";
            Try(delegate{t[4].On=Pc.Dark;t[4].Text=t[4].On?"An":"Aus";});
            Try(delegate{s.Pace=Pc.Pace();});t[5].On=s.Pace==0;t[5].Text=s.Pace>=0?paces[s.Pace]:"Öffnen";var p=SystemInformation.PowerStatus;if((p.BatteryChargeStatus&(BatteryChargeStatus.NoSystemBattery|BatteryChargeStatus.Unknown))==0&&p.BatteryLifePercent<=1)t[5].Title="Akku "+Math.Round(p.BatteryLifePercent*100)+" %";
            float level;bool mute;if(Volume.Read(out level,out mute)){s.Sound=level;s.Mute=mute;Try(delegate{int at;var all=Pc.Sounders(false,out at);s.Devices=all.Count;if(at>=0)s.Device=all[at].Name;});}
            Try(delegate{s.Light=Pc.Bright(-1);});return s;
        }
        // An answer that was asked for before the last change is thrown away.
        void Read(){
            if(!live||Interlocked.Exchange(ref reading,1)==1)return;int asked=version;
            ThreadPool.QueueUserWorkItem(delegate{State s=null;try{s=Look1();}catch(Exception ex){Note.Log("Schnelleinstellungen: "+ex.Message);}finally{Interlocked.Exchange(ref reading,0);}
                if(s!=null)try{BeginInvoke(new Action(delegate{bool old;lock(gate)old=working;if(asked!=version||old||drag>=0)return;now=s;Invalidate();}));}catch(InvalidOperationException){}});
        }
        void Do(Action change){version++;lock(gate){if(change!=null)work.Add(change);if(working)return;working=true;}ThreadPool.QueueUserWorkItem(delegate{Pump();});}
        void Pump(){
            while(true){
                Action next=null;float? sound,light;lock(gate){sound=wantSound;light=wantLight;wantSound=wantLight=null;if(sound==null&&light==null){if(work.Count==0){working=false;break;}next=work[0];work.RemoveAt(0);}}
                try{if(sound!=null)Volume.Write(sound.Value,false);if(light!=null)Pc.Bright(light.Value);if(next!=null)next();}
                catch(Exception ex){string m=(ex.InnerException??ex).Message;try{BeginInvoke(new Action(delegate{word=m;Invalidate();}));}catch(InvalidOperationException){}}
            }
            try{BeginInvoke(new Action(Read));}catch(InvalidOperationException){}
        }

        static RectangleF Place(int id){return id<6?new RectangleF(20+id%3*122,20+id/3*102,116,92):id<8?new RectangleF(20,226+(id-6)*42,360,40):id==8?new RectangleF(20,326,310,34):new RectangleF(340,326,40,34);}
        static RectangleF More(int i){var r=Place(i);return new RectangleF(r.Right-34,r.Y+4,30,34);}
        const float Bar0=64,Bar1=316;
        // 0-5 tiles, 6 sound, 7 light, 8 device, 9 all settings, 20-25 the small arrow of a tile
        int At(Point p){float x=p.X/zoom,y=p.Y/zoom;for(int i=0;i<10;i++)if(Place(i).Contains(x,y)){if(i<6&&now.Tiles[i].More&&!now.Tiles[i].Dead&&More(i).Contains(x,y))return 20+i;return i;}return -1;}
        protected override void OnMouseMove(MouseEventArgs e){if(drag>=0){Pull(e.X/zoom);return;}int id=At(e.Location);if(id!=hover){hover=id;Cursor=id>=0?Cursors.Hand:Cursors.Default;Invalidate();}}
        protected override void OnMouseLeave(EventArgs e){if(drag<0&&hover>=0){hover=-1;Invalidate();}}
        void Pull(float x){Level(drag,(x-Bar0)/(Bar1-Bar0));}
        void Level(int which,float v){
            v=Math.Max(0,Math.Min(1,(float)Math.Round(v*100)/100));if(which==6){if(now.Sound<0)return;now.Sound=v;now.Mute=false;lock(gate)wantSound=v;}else{if(now.Light<0)return;now.Light=v;lock(gate)wantLight=v;}Do(null);Invalidate();
        }
        protected override void OnMouseDown(MouseEventArgs e){if(e.Button!=MouseButtons.Left||!live)return;int id=At(e.Location);float x=e.X/zoom;if((id==6||id==7)&&x>Bar0-12&&x<Bar1+12){drag=id;Capture=true;Pull(x);}}
        protected override void OnMouseUp(MouseEventArgs e){
            if(drag>=0){drag=-1;Capture=false;return;}if(!live)return;int id=At(e.Location);if(e.Button==MouseButtons.Right&&id>=0&&id<6&&now.Tiles[id].More)id+=20;else if(e.Button!=MouseButtons.Left)return;Hit(id,e.X/zoom);
        }
        protected override void OnMouseWheel(MouseEventArgs e){int id=At(e.Location);if(id==7)Level(7,now.Light+Math.Sign(e.Delta)*.05f);else if(now.Sound>=0)Level(6,Volume.Step(now.Sound,Math.Sign(e.Delta)));}
        protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Escape)Shut();else if(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down){if(now.Sound>=0)Level(6,Volume.Step(now.Sound,e.KeyCode==Keys.Up?1:-1));}}
        void Page(string target){Shut();try{Settings.Windows(target);}catch(System.ComponentModel.Win32Exception ex){Note.Log(ex.Message);}}
        void Set(int i,bool on,string text){now.Tiles[i].On=on;now.Tiles[i].Text=text;}
        void Hit(int id,float x){
            word="";if(id<0)return;var t=id<6?now.Tiles[id]:null;if(t!=null&&t.Dead)return;
            switch(id){
                case 0:if(now.Cable){Page("ms-settings:network-status");return;}bool air=!t.On;Set(0,air,air?"Wird verbunden …":"Aus");Do(delegate{Pc.Air(false,air);});break;
                case 1:bool blue=!t.On;Set(1,blue,blue?"An":"Aus");Do(delegate{Pc.Air(true,blue);});break;
                case 2:Plane(!t.On);break;
                case 3:case 23:Page("ms-settings:nightlight");return; // Windows does not let other programs switch it
                case 4:bool dark=!t.On;Set(4,dark,dark?"An":"Aus");Do(delegate{Pc.Dark=dark;});break;
                case 5:if(now.Pace<0){Page("ms-settings:powersleep");return;}int pace=now.Pace=(now.Pace+1)%3;Set(5,pace==0,paces[pace]);Do(delegate{Pc.Pace(pace);});break;
                case 6:if(x>Bar0-12||now.Sound<0)return;bool mute=now.Mute=!now.Mute;float level=now.Sound;Do(delegate{Volume.Write(level,mute);});break;
                case 8:if(now.Devices<2)return;Do(delegate{int at;var all=Pc.Sounders(false,out at);if(all.Count>1)Pc.Sound(all[(at+1)%all.Count].Id);});break;
                case 9:Shut();Settings.Show(-1);return;
                case 20:Page(now.Cable?"ms-settings:network-status":"ms-settings:network-wifi");return;case 21:Page("ms-settings:bluetooth");return;case 25:Page("ms-settings:powersleep");return;
                default:return;
            }
            Invalidate();
        }
        // Switches every radio off and later only those on again that were on before.
        void Plane(bool on){
            Set(2,on,on?"An":"Aus");if(on){Set(0,now.Cable&&now.Tiles[0].On,now.Cable?now.Tiles[0].Text:"Aus");if(!now.Tiles[1].Dead)Set(1,false,"Aus");}
            Do(delegate{if(on){int was=(Pc.Air(false)==true?1:0)|(Pc.Air(true)==true?2:0);Desk.Set("PlaneRadios",was);if((was&1)!=0)Pc.Air(false,false);if((was&2)!=0)Pc.Air(true,false);}else{int was=Back(Desk.Get("PlaneRadios",0));if((was&1)!=0)Pc.Air(false,true);if((was&2)!=0)Pc.Air(true,true);Desk.Clear("PlaneRadios");}});
        }
        static int Back(int was){return was==0?3:was;} // the radios were already off: then both

        protected override void OnPaint(PaintEventArgs e){Draw(e.Graphics,zoom,now,hover,word);}
        public static void Draw(Graphics g,float zoom,State s,int hover,string word){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.Clear(Color.FromArgb(18,18,20));g.ScaleTransform(zoom,zoom);const string Text1="Segoe UI Variable Text",Bold="Segoe UI Variable Text Semibold",Signs="Segoe Fluent Icons";
            using(var path=Shape.Round(new RectangleF(.7f,.7f,W-1.4f,H-1.4f),15.4f))using(var pen=new Pen(Color.FromArgb(92,78,58),1.2f))g.DrawPath(pen,path);
            for(int i=0;i<6;i++){
                var t=s.Tiles[i];var r=Place(i);bool over=(hover==i||hover==20+i)&&!t.Dead;using(var path=Shape.Round(new RectangleF(r.X+.5f,r.Y+.5f,r.Width-1,r.Height-1),12)){using(var b=new SolidBrush(t.On?Color.FromArgb(over?52:43,over?45:38,over?37:32):Color.FromArgb(over?35:27,over?35:27,over?38:29)))g.FillPath(b,path);using(var pen=new Pen(t.On?Color.FromArgb(107,90,65):Color.FromArgb(44,43,46),1))g.DrawPath(pen,path);}
                Look.Text(g,t.Icon,Signs,20,t.Dead?Color.FromArgb(94,94,101):t.On?Look.Light:Look.Soft,new RectangleF(r.X+13,r.Y+11,30,26),StringAlignment.Near,false);
                Look.Text(g,t.Title,Bold,14,t.Dead?Look.Quiet:Look.Ink,new RectangleF(r.X+13,r.Y+42,r.Width-18,22),StringAlignment.Near,false);Look.Text(g,t.Text,Text1,12,Look.Quiet,new RectangleF(r.X+13,r.Y+63,r.Width-18,18),StringAlignment.Near,false);
                if(t.More&&!t.Dead){var m=More(i);float x=m.X+15,y=m.Y+17;using(var pen=new Pen(hover==20+i?Look.Light:Color.FromArgb(120,118,115),1.7f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})g.DrawLines(pen,new[]{new PointF(x-2.5f,y-5),new PointF(x+2.5f,y),new PointF(x-2.5f,y+5)});}
            }
            for(int i=0;i<2;i++){
                float v=i==0?s.Sound:s.Light;var r=Place(6+i);bool dead=v<0,quiet=dead||i==0&&s.Mute;float y=r.Y+20,x=Bar0+Math.Max(0,v)*(Bar1-Bar0);Look.Text(g,i==1?"\uE706":s.Mute?"\uE74F":"\uE767",Signs,20,quiet?Look.Quiet:Look.Light,new RectangleF(24,r.Y+6,30,28),StringAlignment.Near,false);
                if(dead){Look.Text(g,i==0?"Kein Lautsprecher":"Nur mit den Tasten des Bildschirms",Text1,13,Look.Quiet,new RectangleF(Bar0,r.Y+8,310,24),StringAlignment.Near,false);continue;}
                using(var pen=new Pen(Color.FromArgb(52,50,47),4){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(pen,Bar0,y,Bar1,y);if(x>Bar0+.5f)using(var pen=new Pen(quiet?Color.FromArgb(94,94,101):Look.Light,4){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(pen,Bar0,y,x,y);
                if(!quiet)Look.Glow(g,x,y,16,Look.Light,.4f);Look.Dot(g,x,y,hover==6+i?9:8,quiet?Look.Soft:Look.Spark);Look.Text(g,quiet?"Stumm":Math.Round(v*100)+" %",Text1,13,Look.Quiet,new RectangleF(328,r.Y+8,52,24),StringAlignment.Far,false);
            }
            using(var pen=new Pen(Color.FromArgb(42,40,38),1))g.DrawLine(pen,20,317,380,317);
            if(word.Length>0)Look.Text(g,word,Text1,13,Look.Danger,Place(8),StringAlignment.Near,false);
            else{Look.Text(g,"\uE7F5",Signs,16,Look.Quiet,new RectangleF(24,330,24,26),StringAlignment.Near,false);Look.Text(g,s.Devices>1&&hover==8?"Klick wechselt zum nächsten Gerät":s.Device,Text1,13,hover==8&&s.Devices>1?Look.Light:Look.Soft,new RectangleF(52,330,280,24),StringAlignment.Near,false);}
            Look.Text(g,"\uE713",Signs,18,hover==9?Look.Spark:Look.Light,Place(9),StringAlignment.Center,false);
        }
        public static string Test(){
            var bad=new List<string>();var s=Look1();foreach(var t in s.Tiles)if(t.Text=="…"||t.Title.Length==0)bad.Add(t.Title+" ohne Wert");if(s.Pace<-1||s.Pace>2||s.Sound>1||s.Light>1)bad.Add("Werte");
            for(int i=0;i<10;i++){if(!new RectangleF(0,0,W,H).Contains(Place(i)))bad.Add("Platz "+i);for(int k=0;k<i;k++)if(Place(i).IntersectsWith(Place(k)))bad.Add("Überschneidung "+i+" "+k);}if(Back(0)!=3||Back(2)!=2)bad.Add("Funk zurück");
            foreach(string n in new[]{"Lautsprecher: 68%","Kopfhörer (USB): Stumm","Netzwerk\nInternetzugriff","Netzwerk\r\nInternetzugriff","Heimnetz 5\nInternetzugriff","Heimnetz\nKein Internet","Nicht verbunden – Verbindungen sind verfügbar","Akkustand: 80 % verbleibend","Speakers: 40%"})if(!QuickKeys.Ours(n))bad.Add("Symbol fehlt: "+n);
            foreach(string n in new[]{"OneDrive - Persönlich\nNicht angemeldet","Windhawk","","Steam","VPN: Nicht verbunden","Discord","Temperatur 40%"})if(QuickKeys.Ours(n))bad.Add("fremdes Symbol: "+n);return string.Join("; ",bad.ToArray());
        }
    }

    // Windows + A and a left click on the signs for sound, network and battery. Their places are read once a second in the background;
    // the hook itself only compares numbers, in a thread of its own, so mouse and keyboard never wait.
    sealed class QuickKeys : IDisposable {
        delegate IntPtr Hook(int code,IntPtr message,IntPtr data);
        [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int kind,Hook hook,IntPtr module,uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string name,string title);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr window);
        [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr window,uint id,ref Guid kind,[MarshalAs(UnmanagedType.Interface)] out object item);
        readonly Form owner;readonly Action open;readonly Hook keyCall,mouseCall;IntPtr keyHook,mouseHook;Control post;readonly ManualResetEvent ready=new ManualResetEvent(false);Exception error;bool key=false,click=false,mouse=true;int busy=0;
        volatile Rectangle[] places=new Rectangle[0];IntPtr bar;
        public QuickKeys(Form owner,Action open){
            this.owner=owner;this.open=open;keyCall=Keyboard;mouseCall=Pointer;
            var thread=new Thread(delegate(){try{post=new Control();IntPtr force=post.Handle;keyHook=SetWindowsHookEx(13,keyCall,GetModuleHandle(null),0);if(keyHook==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();mouseHook=SetWindowsHookEx(14,mouseCall,GetModuleHandle(null),0);}catch(Exception ex){error=ex;ready.Set();return;}ready.Set();Application.Run();}){IsBackground=true,Name="Schnelleinstellungen-Tasten",Priority=ThreadPriority.Highest};
            thread.SetApartmentState(ApartmentState.STA);thread.Start();ready.WaitOne();if(error!=null)throw error;
        }
        static readonly Regex sound=new Regex("^(Lautsprecher|Kopfh|Headset|Speaker|Headphone|Digital|HDMI|Ton|Volume|.*(Audio|\\)))[^\\n]*: ?(\\d+ ?%|Stumm|Muted)$",RegexOptions.IgnoreCase),net=new Regex("^(Netzwerk|Network)\\b|^(Nicht verbunden|Not connected)|\\n(Internetzugriff|Kein Internet|Internet access|No internet|Gesichert|Secured)",RegexOptions.IgnoreCase),power=new Regex("^(Akku|Battery)|\\d ?% (verbleibend|verfügbar|remaining|available)",RegexOptions.IgnoreCase);
        public static bool Ours(string name){name=(name??"").Replace("\r","").Trim();return name.Length>0&&(sound.IsMatch(name)||net.IsMatch(name)||power.IsMatch(name));}
        static Rectangle[] Read(out IntPtr bar){
            var list=new List<Rectangle>();IntPtr t=FindWindowEx(IntPtr.Zero,IntPtr.Zero,"Shell_TrayWnd",null);foreach(string n in new[]{"TrayNotifyWnd","ToolbarWindow32"})if(t!=IntPtr.Zero)t=FindWindowEx(t,IntPtr.Zero,n,null);bar=t;if(t==IntPtr.Zero||IsHungAppWindow(t))return list.ToArray();
            var kind=new Guid("618736e0-3c3d-11cf-810c-00aa00389b71");object o;if(AccessibleObjectFromWindow(t,0xFFFFFFFC,ref kind,out o)!=0)return list.ToArray();var a=(Accessibility.IAccessible)o;
            try{for(int i=1;i<=a.accChildCount;i++){if((Convert.ToInt32(a.get_accState(i))&0x8000)!=0||!Ours(a.get_accName(i)))continue;int x,y,w,h;a.accLocation(out x,out y,out w,out h,i);if(w>0&&h>0)list.Add(new Rectangle(x,y,w,h));}}finally{Marshal.ReleaseComObject(o);}return list.ToArray();
        }
        // on: no program fills the screen; a game keeps its mouse to itself.
        public void Check(bool on){
            if(on!=mouse){mouse=on;post.BeginInvoke(new Action(delegate{if(on&&mouseHook==IntPtr.Zero)mouseHook=SetWindowsHookEx(14,mouseCall,GetModuleHandle(null),0);else if(!on&&mouseHook!=IntPtr.Zero){UnhookWindowsHookEx(mouseHook);mouseHook=IntPtr.Zero;}}));}
            if(!on||Interlocked.Exchange(ref busy,1)==1)return;ThreadPool.QueueUserWorkItem(delegate{try{IntPtr w;var p=Read(out w);bar=w;places=p;}catch(Exception){places=new Rectangle[0];}finally{Interlocked.Exchange(ref busy,0);}});
        }
        void Tell(){try{owner.BeginInvoke(open);}catch(InvalidOperationException){}}
        IntPtr Keyboard(int code,IntPtr message,IntPtr data){
            if(code>=0&&Marshal.ReadInt32(data)==0x41){
                int m=message.ToInt32();bool down=m==0x100||m==0x104;
                if(!down&&key){key=false;return new IntPtr(1);}
                if(down&&(KeyHook.Down(0x5B)||KeyHook.Down(0x5C))&&!KeyHook.Down(0x10)&&!KeyHook.Down(0x11)&&!KeyHook.Down(0x12)){if(!key){key=true;StartKeys.Joined=true;Tell();}return new IntPtr(1);}
            }
            return CallNextHookEx(keyHook,code,message,data);
        }
        IntPtr Pointer(int code,IntPtr message,IntPtr data){
            if(code>=0){int m=message.ToInt32();
                if(m==0x201){var p=new Point(Marshal.ReadInt32(data),Marshal.ReadInt32(data,4));foreach(var r in places)if(r.Contains(p)&&WindowFromPoint(p)==bar){click=true;Tell();return new IntPtr(1);}}
                else if(m==0x202&&click){click=false;return new IntPtr(1);}}
            return CallNextHookEx(mouseHook,code,message,data);
        }
        public void Dispose(){if(post!=null&&post.IsHandleCreated)post.BeginInvoke(new Action(delegate{UnhookWindowsHookEx(keyHook);if(mouseHook!=IntPtr.Zero)UnhookWindowsHookEx(mouseHook);Application.ExitThread();}));}
    }
}
