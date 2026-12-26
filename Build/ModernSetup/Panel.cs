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
    // "Crystal OS": accent colour, mouse pointers, background and start sound of the current user.
    //   --background   started at logon: plays the sound once and runs the background parts (Helper.cs)
    //   --sounds       own system sounds, called once by Set-Extras.ps1
    //   --explorer     look of the Explorer on or off, started with administrator rights
    //   --font         font of Windows, started with administrator rights by the window "Schriftart"
    //   --shred        window to destroy the files that follow, used by "Send to" of the Explorer
    //   --screenshots  own folder for screenshots, called once by Set-Extras.ps1
    //   --autostart    switches one entry for all users, started with administrator rights by the page "Autostart"
    //   --update       loads and replaces the own programs, started with administrator rights by the sign at the top right
    //   /s /p /c       screen saver, when this program is called CrystalOS.scr
    static class Desk {
        public const string Own="Software\\CrystalOS";
        public static readonly string Folder=AppDomain.CurrentDomain.BaseDirectory;
        public static string Picture{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Web\\Wallpaper\\CrystalOS\\CrystalOS11.png");}}
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern bool SystemParametersInfo(uint action,uint value,string text,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr SendMessageTimeout(IntPtr window,uint message,IntPtr w,string l,uint flags,uint wait,out IntPtr result);
        public static int Get(string name,int other){using(var k=Registry.CurrentUser.OpenSubKey(Own)){object v=k==null?null:k.GetValue(name);return v is int?(int)v:other;}}
        public static void Set(string name,int value){using(var k=Registry.CurrentUser.CreateSubKey(Own))k.SetValue(name,value,RegistryValueKind.DWord);}
        public static void Clear(string name){using(var k=Registry.CurrentUser.CreateSubKey(Own))k.DeleteValue(name,false);}
        public static string Wallpaper{get{using(var k=Registry.CurrentUser.OpenSubKey("Control Panel\\Desktop"))return k==null?"":Convert.ToString(k.GetValue("WallPaper"));}}
        public static bool OwnPicture{get{return string.Equals(Wallpaper,Picture,StringComparison.OrdinalIgnoreCase);}}
        public static void SetWallpaper(string file){
            using(var k=Registry.CurrentUser.CreateSubKey("Control Panel\\Desktop")){k.SetValue("WallpaperStyle","10");k.SetValue("TileWallpaper","0");}
            SystemParametersInfo(20,0,file,3);
        }
        public static void SetAccent(Color c){
            // Three lighter shades, the colour itself, three darker ones, and the fixed last entry of Windows.
            var data=new List<byte>();foreach(float f in new[]{.66f,.42f,.20f,0f,-.20f,-.42f,-.62f}){Color s=Look.Blend(c,f>0?Color.White:Color.Black,Math.Abs(f));data.AddRange(new byte[]{s.R,s.G,s.B,255});}
            data.AddRange(new byte[]{0x88,0x17,0x98,0});
            Color dark=Look.Blend(c,Color.Black,.2f);int abgr=unchecked((int)0xFF000000)|c.B<<16|c.G<<8|c.R,menu=unchecked((int)0xFF000000)|dark.B<<16|dark.G<<8|dark.R,argb=unchecked((int)0xC4000000)|c.R<<16|c.G<<8|c.B;
            using(var k=Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Accent")){k.SetValue("AccentPalette",data.ToArray(),RegistryValueKind.Binary);k.SetValue("AccentColorMenu",abgr,RegistryValueKind.DWord);k.SetValue("StartColorMenu",menu,RegistryValueKind.DWord);}
            using(var k=Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\DWM")){k.SetValue("AccentColor",abgr,RegistryValueKind.DWord);k.SetValue("ColorizationColor",argb,RegistryValueKind.DWord);k.SetValue("ColorizationAfterglow",argb,RegistryValueKind.DWord);}
            IntPtr r;SendMessageTimeout(new IntPtr(0xFFFF),0x1A,IntPtr.Zero,"ImmersiveColorSet",2,2000,out r);
        }
        public static void Refresh(){IntPtr r;SendMessageTimeout(new IntPtr(0xFFFF),0x1A,IntPtr.Zero,"ImmersiveColorSet",2,2000,out r);}
        public static int Accent{get{using(var k=Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\DWM")){object v=k==null?null:k.GetValue("AccentColor");if(!(v is int))return 0;int x=(int)v;return (x&255)<<16|x&0xFF00|x>>16&255;}}}
        public static string Scheme{get{using(var k=Registry.CurrentUser.OpenSubKey("Control Panel\\Cursors"))return k==null?"":Convert.ToString(k.GetValue(""));}}
        public static List<string> Schemes(){var all=new List<string>();using(var k=Registry.CurrentUser.OpenSubKey("Control Panel\\Cursors\\Schemes"))if(k!=null)all.AddRange(k.GetValueNames());all.Sort(StringComparer.CurrentCultureIgnoreCase);return all;}
        public static void SetScheme(string name){Pointers.Set(name);}
    }

    // The live background (Live.cs) in a window behind the desktop icons.
    sealed class Glow : Form {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string name,string title);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string name,string title);
        [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child,IntPtr parent);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int w,int h,uint flags);
        [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetLong(IntPtr window,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] static extern IntPtr SetLong(IntPtr window,int index,IntPtr value);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr window,ref Point p);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr window,uint key,byte alpha,uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Box box);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,StringBuilder text,int size);
        [StructLayout(LayoutKind.Sequential)] struct Box{public int L,T,R,B;}
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window,uint next);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr window,uint message,IntPtr w,IntPtr l,uint flags,uint wait,out IntPtr result);
        // Explorer may put its picture between the icons and this window later on.
        void Under(){IntPtr icons=FindWindowEx(GetParent(Handle),IntPtr.Zero,"SHELLDLL_DefView",null);if(icons!=IntPtr.Zero&&GetWindow(icons,2)!=Handle)SetWindowPos(Handle,icons,0,0,0,0,0x13);}
        readonly Live live;readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();readonly Stopwatch watch=Stopwatch.StartNew();
        int tick=0;IntPtr host;
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}}
        protected override bool ShowWithoutActivation{get{return true;}}
        public static bool Wanted{get{return Desk.Get("Animated",1)==1&&Desk.OwnPicture;}}
        public Glow(){
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;BackColor=Look.Back;Text="CrystalOS Hintergrund";
            Bounds=Screen.PrimaryScreen.Bounds;live=new Live(Bounds.Size);DarkCrystal.Live.Now=live;timer.Interval=66;timer.Tick+=Tick;timer.Start();
        }
        protected override void Dispose(bool disposing){if(disposing){timer.Dispose();if(live!=null)live.Dispose();}base.Dispose(disposing);}
        // Explorer keeps the picture in a window behind the icons. Newer versions place it inside Progman.
        bool Attach(){if(!Attach(this,Screen.PrimaryScreen.Bounds,false))return false;host=Handle;return true;}
        public static bool Attach(Form form,Rectangle area,bool above){
            IntPtr Handle=form.Handle;
            IntPtr progman=FindWindow("Progman",null);if(progman==IntPtr.Zero)return false;IntPtr r;
            // The second message separates the icons from the picture. Without it both are one window, and nothing can be shown between them.
            foreach(int step in new[]{0,1})SendMessageTimeout(progman,0x052C,new IntPtr(0xD),new IntPtr(step),0,1000,out r);
            IntPtr icons=FindWindowEx(progman,IntPtr.Zero,"SHELLDLL_DefView",null),parent=progman;
            if(icons==IntPtr.Zero){for(IntPtr w=IntPtr.Zero;(w=FindWindowEx(IntPtr.Zero,w,"WorkerW",null))!=IntPtr.Zero;)if(FindWindowEx(w,IntPtr.Zero,"SHELLDLL_DefView",null)!=IntPtr.Zero){parent=above?w:FindWindowEx(IntPtr.Zero,w,"WorkerW",null);break;}}
            if(parent==IntPtr.Zero)return false;
            SetLong(Handle,-16,new IntPtr((GetLong(Handle,-16).ToInt64()&~0x80000000L)|0x40000000L));
            if(SetParent(Handle,parent)==IntPtr.Zero)return false;
            // Only now, on the desktop: a window that was transparent before keeps no picture there and stays invisible (Windows 11 25H2).
            SetLong(Handle,-20,new IntPtr(GetLong(Handle,-20).ToInt64()|0x80000));SetLayeredWindowAttributes(Handle,0,255,2);
            var at=area.Location;ScreenToClient(parent,ref at); // with a second screen on the left the desktop does not begin at 0
            SetWindowPos(Handle,above?IntPtr.Zero:icons,at.X,at.Y,area.Width,area.Height,0x50);return true; // directly below the icons, or on top of them to be clickable
        }
        // Nothing moves while a game or film fills the screen, or on battery.
        public static bool Busy(){
            if(SystemInformation.PowerStatus.PowerLineStatus==PowerLineStatus.Offline)return true;
            return Full();
        }
        public static bool Full(){
            IntPtr front=GetForegroundWindow();Box b;if(front==IntPtr.Zero||!GetWindowRect(front,out b))return false;
            var name=new StringBuilder(64);GetClassName(front,name,64);if(name.ToString()=="Progman"||name.ToString()=="WorkerW")return false;
            var s=Screen.PrimaryScreen.Bounds;return b.L<=s.Left&&b.T<=s.Top&&b.R>=s.Right&&b.B>=s.Bottom;
        }
        void Tick(object sender,EventArgs e){
            double gone=Math.Min(.25,watch.Elapsed.TotalSeconds);watch.Restart();
            if(tick++%15==0||timer.Interval>1000){
                if(!Wanted||Screen.PrimaryScreen.Bounds.Size!=live.Size){Close();return;} // the helper builds a new one if it is still wanted
                timer.Interval=Busy()||IsZoomed(GetForegroundWindow())?2000:66; // nobody sees it behind a maximized window
                if(host==IntPtr.Zero&&!Attach()){Hide();return;}
                Under();
            }
            if(timer.Interval>1000)return;
            Invalidate(live.Go(gone));
        }
        protected override void OnPaint(PaintEventArgs e){var part=Rectangle.Intersect(e.ClipRectangle,ClientRectangle);if(part.Width<1||part.Height<1)return;e.Graphics.TranslateTransform(part.X,part.Y);live.Paint(e.Graphics,part);}
        protected override void OnPaintBackground(PaintEventArgs e){}
    }

    // The list of savings (Lean.json). Set-Lean.ps1 does the work and keeps the previous values.
    sealed class Lean {
        public string Id,Title,Note;public bool Default,User,Machine;
        static string File{get{string f=Path.Combine(Desk.Folder,"Scripts\\Lean.json");return System.IO.File.Exists(f)?f:Path.Combine(Desk.Folder,"..\\Lean.json");}}
        public static List<Lean> Read(){
            var list=new List<Lean>();if(!System.IO.File.Exists(File))return list;
            foreach(object o in new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<object[]>(System.IO.File.ReadAllText(File,Encoding.UTF8))){
                var d=(Dictionary<string,object>)o;list.Add(new Lean{Id=(string)d["Id"],Title=(string)d["Title"],Note=(string)d["Note"],Default=(bool)d["Default"],User=d.ContainsKey("User"),Machine=d.ContainsKey("Machine")||d.ContainsKey("Services")||d.ContainsKey("Hibernate")});
            }
            return list;
        }
        public bool On{get{using(var hive=RegistryKey.OpenBaseKey(Machine?RegistryHive.LocalMachine:RegistryHive.CurrentUser,RegistryView.Registry64))using(var k=hive.OpenSubKey("Software\\CrystalOS\\Lean"))return k!=null&&k.GetValue(Id)!=null;}}
        // Own account first and without administrator rights, then the part for the whole PC. Returns an error text or null.
        public static string Switch(List<Lean> items,bool on){
            foreach(bool machine in new[]{false,true}){
                var ids=new List<string>();foreach(var i in items)if(machine?i.Machine:i.User)ids.Add(i.Id);if(ids.Count==0)continue;
                var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"WindowsPowerShell\\v1.0\\powershell.exe"),"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \""+Path.Combine(Desk.Folder,"Scripts\\Set-Lean.ps1")+"\" -Id "+string.Join(",",ids.ToArray())+(on?" -On":" -Off")+" -Part "+(machine?"Machine":"User")){WindowStyle=ProcessWindowStyle.Hidden};
                if(machine){info.UseShellExecute=true;info.Verb="runas";}else{info.UseShellExecute=false;info.CreateNoWindow=true;}
                try{using(var p=Process.Start(info)){p.WaitForExit();if(p.ExitCode!=0)return "Nicht alles ließ sich umstellen. Nach einem Neustart klappt es meist.";}}catch(System.ComponentModel.Win32Exception ex){return ex.Message;}
            }
            return null;
        }
    }

    sealed class Panel : Form {
        static readonly string[] names={"Gold","Kupfer","Silber","Eisblau","Smaragd","Rubin"};
        static readonly Color[] colours={Color.FromArgb(0xC9,0x9A,0x58),Color.FromArgb(0xC0,0x74,0x4E),Color.FromArgb(0x9C,0xA3,0xAD),Color.FromArgb(0x5E,0x9C,0xC4),Color.FromArgb(0x4E,0xA0,0x7C),Color.FromArgb(0xB8,0x4F,0x5B)};
        readonly bool preview;readonly string capture;readonly List<string> schemes;int first=0,hover=-1,frame=0;string scheme;int accent;bool animated,sound,own,saver,klang;int explorer=0;int page=0;List<Lean> lean=new List<Lean>();readonly HashSet<string> active=new HashSet<string>();bool busy=false;string leanError=null;List<StartItem> starts=new List<StartItem>();int firstStart=0;
        float zoom;readonly Stopwatch clock=Stopwatch.StartNew();readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();const int Rows=8,Down=26; // room for the page names
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);int dark=1;DwmSetWindowAttribute(Handle,20,ref dark,4);}
        static readonly string[] keys={"VolumeRing","Search","","ShotNames"},tileKeys={"Widget","Music","Drives"};
        static readonly string[] titles={"Lautstärke als goldener Ring","Schnellsuche mit Alt + Leertaste","Bildschirmschoner nach 10 Minuten","Screenshots bekommen das Datum als Namen","Screenshots öffnen","Treiber prüfen","PC auffrischen …","Doppelte Dateien finden …"};
        static readonly string[] notes={"Ersetzt die Leiste von Windows bei den Lautstärke-Tasten","Programme, letzte Dateien, Rechnen, Uhrzeiten, Befehle","Der Ring mit Uhrzeit, wandert langsam über den Bildschirm","Windows + Druck speichert in deinen Ordner „Screenshots“","Zeigt den Ordner mit deinen Bildern","Zeigt Geräte, die nicht richtig laufen","Leert Zwischenspeicher und Papierkorb, fragt vorher","Gleicher Inhalt, Kopien kommen in den Papierkorb"};
        static readonly string[] moreKeys={"Clip","Mixer","DiskWatch","CamSign","NetWatch","UsbSign"};
        static readonly string[] moreTitles={"Zwischenablage mit Windows + V","Strg + Lautstärke-Taste für ein Programm","Warnung vor kaputten Festplatten","Zeichen bei Kamera und Mikrofon","Meldung, wenn das Internet ausfällt","USB-Stick: Meldung und Auswerfen","Lautstärke-Mischer …","Festplatten prüfen","Programme deinstallieren …","Schriftart für Windows …","Internet-Tempo messen …","Dateien sicher löschen …"};
        static readonly string[] moreNotes={"Texte, Bilder und Dateien im Crystal-OS-Stil","Regelt nur das Programm im Vordergrund","Prüft zweimal am Tag, meldet sich nur bei Problemen","Oben am Bildschirm steht, wer gerade zugreift","Auch bei getrenntem WLAN, und wenn es wieder geht","Sagt, wenn alles geschrieben ist, ein Klick wirft aus","Ein Ring für jedes Programm mit Ton","Zeigt, was sie über ihren Zustand melden","Sucht danach nach Überbleibseln","Eine andere Schrift in Fenstern und Menüs","Herunterladen, Hochladen und Antwortzeit","Überschreibt den Inhalt, dann ist er endgültig weg"};
        public Panel(string capture):this(capture,0){}
        public Panel(string capture,int start){page=start;lean=Lean.Read();
            this.capture=capture;preview=capture!=null;Text="Crystal OS";BackColor=Look.Back;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;KeyPreview=true;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))zoom=preview?1.3f:Math.Min(g.DpiX/96f*1.15f,Screen.PrimaryScreen.WorkingArea.Height/660f);
            ClientSize=new Size((int)(860*zoom),(int)(580*zoom));StartPosition=FormStartPosition.CenterScreen;
            try{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch(ArgumentException){}
            schemes=Desk.Schemes();if(schemes.Count==0&&preview)schemes.AddRange("Aero Dark|DarkCrystal|DarkElegant|Glass|Material|Neon|Onyx|Volta".Split('|'));Load();
            timer.Interval=50;timer.Tick+=delegate{frame++;if(this.capture!=null&&frame==12){using(var b=new Bitmap(ClientSize.Width,ClientSize.Height)){DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));b.Save(this.capture,ImageFormat.Png);}Close();return;}if(frame%10==0&&Updates.Now!=Updates.State.Current)Invalidate();if(page<2)Invalidate(Rectangle.Round(new RectangleF(20*zoom,(56+Down)*zoom,300*zoom,290*zoom)));};timer.Start();if(!preview)Updates.Look1();
        }
        new void Load(){scheme=Desk.Scheme;accent=Desk.Accent;own=Desk.OwnPicture;animated=Desk.Get("Animated",1)==1;sound=Desk.Get("Sound",1)==1;saver=preview||Saver.On;klang=preview||Sounds.On(Registry.CurrentUser);explorer=preview?1:ExplorerStyle.State();ReadLean();if(page==3)starts=preview?SampleStarts():StartItem.Read();firstStart=Math.Max(0,Math.Min(firstStart,starts.Count-14));if(preview){scheme="DarkCrystal";accent=colours[0].ToArgb()&0xFFFFFF;own=true;}first=Math.Max(0,Math.Min(schemes.IndexOf(scheme)-2,schemes.Count-Rows));Invalidate();}
        void ReadLean(){active.Clear();foreach(var i in lean)if(preview?i.Default:i.On)active.Add(i.Id);}
        static List<StartItem> SampleStarts(){
            var list=new List<StartItem>();foreach(string s in "Crystal OS|Startton, leuchtender Ring, Widget, Suche und Lautstärke|1,Discord|Discord Inc.|0,EA App|Electronic Arts, für alle Benutzer|0,Epic Games Launcher|Epic Games, Inc.|0,Logitech G HUB|Logitech, Inc., für alle Benutzer|1,Microsoft Edge|Microsoft Corporation|0,Steam|Valve Corporation|0,Windhawk|Ramen Software, für alle Benutzer|1".Replace(", ","; ").Split(',')){var p=s.Replace("; ",", ").Split('|');list.Add(new StartItem{Title=p[0],Note=p[1],On=p[2]=="1"});}return list;
        }
        void SwitchLean(List<Lean> items,bool on){if(items.Count>0)Work(delegate{return Lean.Switch(items,on);});}
        void Work(Func<string> work){
            if(busy)return;busy=true;leanError=null;Invalidate();
            ThreadPool.QueueUserWorkItem(delegate{
                string error;try{error=work();}catch(Exception ex){error=ex.Message;}
                try{BeginInvoke(new Action(delegate{busy=false;leanError=error;Desk.Refresh();Load();}));}catch(InvalidOperationException){}
            });
        }
        // Every clickable place: 0-5 colours, 10-13 switches, 20-27 functions, 30-35 and 84-89 page "Mehr", 40-45 pages, 80-83 widgets, 90-92 their place, 93-98 values of the first one, 50-52 all savings, 53 Windows settings, 60-79 savings, 100+ pointers, 1000+ autostart
        RectangleF Place(int id){
            if(id==46)return new RectangleF(684,20,140,34);
            if(id>=40&&id<46)return new RectangleF(id==40?48:id==41?152:id==42?264:id==43?382:id==44?482:572,20,id==40?92:id==44?80:100,34);
            if(id>=30&&id<36)return new RectangleF(48,140+(id-30)*62,376,52);if(id>=84&&id<90)return new RectangleF(444,140+(id-84)*62,376,52);
            if(id>=93&&id<99)return new RectangleF(48+(id-93)*128,328,120,34);if(id==83)return new RectangleF(48,392,300,34);
            if(id>=90&&id<93)return new RectangleF(600,112+(id-90)*57,212,34);
            if(id>=80&&id<83)return new RectangleF(48,112+(id-80)*57,540,52);
            if(id==53)return new RectangleF(48,524,300,34);if(id>=1000)return Place(60+id-1000-firstStart);
            if(id>=50&&id<53)return new RectangleF(48+(id-50)*150,524,140,34);
            if(id>=60&&id<80)return new RectangleF(48+(id-60)/7*396,112+(id-60)%7*57,376,52);
            if(id>=20&&id<28)return new RectangleF(360,(id<24?76:112)+(id-20)*54,460,50);
            if(id<6)return new RectangleF(360+id*76,78,64,72);
            if(id==10)return new RectangleF(360,212,460,34);if(id==11)return new RectangleF(360,248,460,34);if(id>=12&&id<16)return new RectangleF(48,id==15?392:id==12?424:id==14?456:488,250,32);
            return new RectangleF(360,336+(id-100-first)*26,460,26);
        }
        int At(Point p){
            float x=p.X/zoom,y=p.Y/zoom;foreach(int id in new[]{40,41,42,43,44,45})if(Place(id).Contains(x,y))return id;if((Updates.Now==Updates.State.Ready||Updates.Now==Updates.State.Failed)&&Place(46).Contains(x,y))return 46;if(page<2)y-=Down;
            if(page==5){for(int id=30;id<90;id++)if((id<36||id>83)&&Place(id).Contains(x,y))return id;return -1;}
            if(page==4){for(int id=80;id<99;id++)if((id<84||id>89)&&Place(id).Contains(x,y))return id;return -1;}
            if(page==3){for(int i=firstStart;i<Math.Min(starts.Count,firstStart+14);i++)if(Place(1000+i).Contains(x,y))return 1000+i;return Place(53).Contains(x,y)?53:-1;}
            if(page==2){for(int id=60;id<60+lean.Count;id++)if(Place(id).Contains(x,y))return id;foreach(int id in new[]{50,51,52})if(Place(id).Contains(x,y))return id;return -1;}
            foreach(int id in new[]{12,13,14,15})if(Place(id).Contains(x,y))return id;
            if(page==1){for(int id=20;id<28;id++)if(Place(id).Contains(x,y))return id;return -1;}
            foreach(int id in new[]{0,1,2,3,4,5,10,11})if(Place(id).Contains(x,y))return id;
            for(int i=first;i<Math.Min(schemes.Count,first+Rows);i++)if(Place(100+i).Contains(x,y))return 100+i;return -1;
        }
        protected override void OnMouseMove(MouseEventArgs e){int id=At(e.Location);if(id!=hover){hover=id;Cursor=id>=0?Cursors.Hand:Cursors.Default;Invalidate();}}
        protected override void OnMouseWheel(MouseEventArgs e){if(page==3){firstStart=Math.Max(0,Math.Min(starts.Count-14,firstStart-Math.Sign(e.Delta)*2));Invalidate();return;}first=Math.Max(0,Math.Min(schemes.Count-Rows,first-Math.Sign(e.Delta)*3));Invalidate();}
        protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Escape)Close();}
        protected override void OnMouseClick(MouseEventArgs e){
            int id=At(e.Location);if(id<0||e.Button!=MouseButtons.Left||preview)return;
            try{
                if(id>=40&&id<46){page=id-40;leanError=null;}
                else if(id==46){if(Updates.Now==Updates.State.Failed){MessageBox.Show(this,Updates.Error,"Crystal OS");Updates.Now=Updates.State.Unknown;Updates.Look1();}else Updates.Start(delegate{try{BeginInvoke(new Action(Close));}catch(InvalidOperationException){}});return;}
                else if(id>=80&&id<83){Desk.Set(tileKeys[id-80],Desk.Get(tileKeys[id-80],1)==1?0:1);StartGlow();}
                else if(id==83)Tile.Reset();
                else if(id>=93&&id<99){Desk.Set(Parts.Keys[id-93],Desk.Get(Parts.Keys[id-93],1)==1?0:1);StartGlow();}
                else if(id>=90&&id<93){string key=tileKeys[id-90]+"Bar";Desk.Set(key,Desk.Get(key,0)==1?0:1);Desk.Set(tileKeys[id-90],1);StartGlow();}
                else if(id>=30&&id<36){Desk.Set(moreKeys[id-30],Desk.Get(moreKeys[id-30],1)==1?0:1);StartGlow();}
                else if(id==84)new MixerWindow(false).Show();
                else if(id==85)Health.Check(true);
                else if(id==86)new UninstallWindow(-1).Show();
                else if(id==87)new FontWindow(null).Show();
                else if(id==88)new SpeedWindow(-1).Show();
                else if(id==89)new ShredWindow(null).Show();
                else if(id==53)Process.Start(new ProcessStartInfo("ms-settings:startupapps"){UseShellExecute=true});
                else if(id>=1000){var start=starts[id-1000];Work(delegate{return start.Switch(!start.On);});return;}
                else if(id>=50&&id<53){SwitchLean(lean.FindAll(delegate(Lean i){return id==50?i.Default&&!active.Contains(i.Id):id==51?!active.Contains(i.Id):active.Contains(i.Id);}),id!=52);return;}
                else if(id>=60&&id<80){var item=lean[id-60];SwitchLean(new List<Lean>{item},!active.Contains(item.Id));return;}
                else if(id==22)Saver.Set(!saver);
                else if(id>=20&&id<24){Desk.Set(keys[id-20],Desk.Get(keys[id-20],1)==1?0:1);StartGlow();}
                else if(id==24){string folder=Shots.Folder;if(folder.Length>0){Directory.CreateDirectory(folder);Process.Start(new ProcessStartInfo("explorer.exe","\""+folder+"\""){UseShellExecute=false});}}
                else if(id==25)Drivers.CheckAndTell(true);
                else if(id==26)Freshen.Ask(this);
                else if(id==27)new TwinWindow().Show();
                else if(id==15){Work(ExplorerStyle.Switch);return;}
                else if(id==14){Sounds.Set(Registry.CurrentUser,!klang);if(!klang)Sounds.Play("Meldung");}
                else if(id<6)Desk.SetAccent(colours[id]);
                else if(id>=100)Desk.SetScheme(schemes[id-100]);
                else if(id==10){if(!own)Desk.SetWallpaper(Desk.Picture);Desk.Set("Animated",own&&animated?0:1);StartGlow();}
                else if(id==11)using(var pick=new OpenFileDialog{Title="Eigenes Hintergrundbild",Filter="Bilder|*.jpg;*.jpeg;*.png;*.bmp"}){if(pick.ShowDialog(this)==DialogResult.OK)Desk.SetWallpaper(pick.FileName);}
                else if(id==12){Desk.Set("Sound",sound?0:1);if(!sound)Chime();}
                else if(id==13){Desk.SetAccent(colours[0]);if(schemes.Contains("DarkCrystal"))Desk.SetScheme("DarkCrystal");Desk.SetWallpaper(Desk.Picture);Desk.Set("Animated",1);Desk.Set("Sound",1);Sounds.Set(Registry.CurrentUser,true);StartGlow();}
            }catch(Exception ex){MessageBox.Show(this,ex.Message,"Crystal OS");}
            int keep=first;Load();if(id>=100)first=keep;
        }
        static void StartGlow(){Process.Start(new ProcessStartInfo(Path.Combine(Desk.Folder,"CrystalPanel.exe"),"--background --silent"){UseShellExecute=false});}
        public static void Chime(){string file=Path.Combine(Desk.Folder,"Extras\\Startton.wav");if(File.Exists(file))using(var player=new System.Media.SoundPlayer(file))player.PlaySync();}
        void Head(Graphics g,string text,float y){Look.Text(g,text,"Segoe UI Semibold",16,Look.Ink,new RectangleF(360,y,460,26),StringAlignment.Near,false);}
        void Switch(Graphics g,int id,string text,bool on){
            var r=Place(id);bool lit=id==hover;Look.Dot(g,r.X+7,r.Y+r.Height/2,on?5:3,on?Look.Light:Color.FromArgb(94,94,101));
            Look.Text(g,text,"Segoe UI",15,lit?Look.Light:on?Look.Ink:Look.Soft,new RectangleF(r.X+24,r.Y,r.Width-24,r.Height),StringAlignment.Near,false);
        }
        protected override void OnPaint(PaintEventArgs e){
            Graphics g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.Clear(Look.Back);g.ScaleTransform(zoom,zoom);
            foreach(int id in new[]{40,41,42,43,44,45}){
                var r=Place(id);bool on=page==id-40;Look.Text(g,id==40?"Aussehen":id==41?"Funktionen":id==42?"Ressourcen":id==43?"Autostart":id==44?"Widgets":"Mehr",on?"Segoe UI Semibold":"Segoe UI",16,on?Look.Ink:id==hover?Look.Light:Look.Quiet,r,StringAlignment.Near,false);
                if(on)using(var pen=new Pen(Look.Light,2){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(pen,r.X+1,r.Bottom,r.X+26,r.Bottom);
            }
            string fresh=preview?"Update laden":Updates.Text;if(fresh.Length>0){var r=Place(46);bool gold=preview||Updates.Now==Updates.State.Ready||Updates.Now==Updates.State.Working;if(gold){float w=g.MeasureString(fresh,new Font("Segoe UI Semibold",11)).Width;Look.Glow(g,r.Right-w-16,r.Y+17,14,Look.Light,.6f);Look.Dot(g,r.Right-w-16,r.Y+17,3.5f,Look.Spark);}Look.Text(g,fresh,gold?"Segoe UI Semibold":"Segoe UI",14,Updates.Now==Updates.State.Failed?Look.Danger:hover==46?Look.Spark:gold?Look.Light:Look.Quiet,r,StringAlignment.Far,false);}
            if(page==2){DrawLean(g);return;}if(page==3){DrawStarts(g);return;}if(page==4){DrawTiles(g);return;}if(page==5){DrawMore(g);return;}
            g.TranslateTransform(0,Down);float pulse=.5f+.5f*(float)Math.Sin(clock.ElapsedMilliseconds%3600/3600.0*2*Math.PI);
            Look.SparkRing(g,163,190,112,.40f,1,Look.Light,pulse);Look.Text(g,"Crystal OS","Segoe UI Light",31,Look.Ink,new RectangleF(51,158,224,60),StringAlignment.Center,false);
            Look.Text(g,busy?"Wird umgestellt …":leanError??(own?animated?"Live-Hintergrund":"Ring":"Eigenes Bild"),"Segoe UI",14,leanError!=null&&!busy?Look.Danger:Look.Quiet,new RectangleF(13,340,300,24),StringAlignment.Center,false);
            Switch(g,15,explorer<0?"Explorer-Stil (Windhawk fehlt)":"Explorer im Crystal-OS-Stil",explorer==1);Switch(g,12,"Startton",sound);Switch(g,14,"Eigene Systemklänge",klang);Switch(g,13,"Alles zurück auf Schwarz-Gold",false);
            if(page==1){
                Head(g,"Immer dabei",40);Head(g,"Werkzeuge",296);
                for(int i=0;i<8;i++){
                    var r=Place(20+i);bool lit=hover==20+i,tool=i>3,on=!tool&&(i==2?saver:preview||Desk.Get(keys[i],1)==1),blocked=i==1&&on&&!preview&&Desk.Get("SearchBlocked",0)==1;
                    if(on)Look.Glow(g,r.X+7,r.Y+16,18,Look.Light,.45f);Look.Dot(g,r.X+7,r.Y+16,on?5:3,on?Look.Spark:tool?Look.Light:Color.FromArgb(94,94,101));
                    Look.Text(g,titles[i],"Segoe UI",16,lit?Look.Light:on||tool?Look.Ink:Look.Soft,new RectangleF(r.X+24,r.Y+3,r.Width-24,26),StringAlignment.Near,false);
                    Look.Text(g,blocked?"Alt + Leertaste gehört gerade einem anderen Programm":notes[i],"Segoe UI",13,blocked?Look.Danger:Look.Quiet,new RectangleF(r.X+24,r.Y+26,r.Width-24,20),StringAlignment.Near,false);
                }
                return;
            }
            Head(g,"Farbe",40);
            for(int i=0;i<6;i++){
                var r=Place(i);bool on=(colours[i].ToArgb()&0xFFFFFF)==accent;using(var brush=new SolidBrush(colours[i]))g.FillEllipse(brush,r.X+13,r.Y+4,38,38);
                if(on||i==hover)using(var pen=new Pen(on?Look.Light:Color.FromArgb(94,94,101),1.8f))g.DrawEllipse(pen,r.X+8,r.Y-1,48,48);
                Look.Text(g,names[i],"Segoe UI",13,on?Look.Ink:Look.Quiet,new RectangleF(r.X-6,r.Y+50,r.Width+12,20),StringAlignment.Center,false);
            }
            Head(g,"Hintergrund",176);Switch(g,10,"Live-Hintergrund, Licht wandert",own&&animated);Switch(g,11,"Eigenes Bild wählen …",!own);
            Head(g,"Mauszeiger",300);
            for(int i=first;i<Math.Min(schemes.Count,first+Rows);i++)Switch(g,100+i,Pointers.Show(schemes[i]),schemes[i]==scheme);
            if(schemes.Count>Rows){float h=Rows*26,part=h*Rows/schemes.Count;using(var pen=new Pen(Color.FromArgb(80,80,87),3){StartCap=LineCap.Round,EndCap=LineCap.Round}){float y=338+(h-part)*first/(schemes.Count-Rows);g.DrawLine(pen,828,y,828,y+part-4);}}
        }
        void DrawLean(Graphics g){
            string state=busy?"Wird umgestellt …":leanError??(lean.Count==0?"Die Liste der Einstellungen fehlt.":active.Count+" von "+lean.Count+" Einstellungen sind an. Beim Ausschalten kommt der alte Wert zurück.");
            Look.Text(g,state,"Segoe UI",15,leanError!=null&&!busy?Look.Danger:Look.Quiet,new RectangleF(48,72,764,26),StringAlignment.Near,false);
            for(int i=0;i<lean.Count;i++)Row(g,60+i,lean[i].Title,lean[i].Note,active.Contains(lean[i].Id));
            string[] all={"Empfohlen","Alles sparen","Alles wie Windows"};
            for(int i=0;i<3;i++)Look.Text(g,all[i],"Segoe UI Semibold",15,busy?Look.Quiet:hover==50+i?Look.Spark:Look.Light,Place(50+i),StringAlignment.Near,false);
        }
        void Row(Graphics g,int id,string title,string note,bool on){
            var r=Place(id);bool lit=hover==id&&!busy;
            if(on)Look.Glow(g,r.X+7,r.Y+16,18,Look.Light,.45f);Look.Dot(g,r.X+7,r.Y+16,on?5:3,on?Look.Spark:Color.FromArgb(94,94,101));
            Look.Text(g,title,"Segoe UI",16,busy?Look.Quiet:lit?Look.Light:on?Look.Ink:Look.Soft,new RectangleF(r.X+24,r.Y+3,r.Width-24,26),StringAlignment.Near,false);
            Look.Text(g,note,"Segoe UI",13,Look.Quiet,new RectangleF(r.X+24,r.Y+26,r.Width-24,20),StringAlignment.Near,false);
        }
        void DrawMore(Graphics g){
            for(int i=0;i<2;i++)Look.Text(g,i==0?"Immer dabei":"Werkzeuge","Segoe UI Semibold",16,Look.Ink,new RectangleF(48+i*396,92,300,26),StringAlignment.Near,false);
            for(int i=0;i<12;i++){int id=i<6?30+i:78+i;Row(g,id,moreTitles[i],moreNotes[i],i<6&&(preview||Desk.Get(moreKeys[i],1)==1));if(i>5){var r=Place(id);Look.Dot(g,r.X+7,r.Y+16,3,Look.Light);}}
        }
        void DrawTiles(Graphics g){
            Look.Text(g,"Auf dem Desktop verschiebst du ein Widget durch Ziehen, an der Ecke unten rechts änderst du die Größe.","Segoe UI",15,Look.Quiet,new RectangleF(48,72,764,26),StringAlignment.Near,false);
            string[] title={"Uhr, CPU, GPU und Internet","Musik","Speicherplatz"},note={"Auslastung, Arbeitsspeicher, Temperaturen, Download und Upload in Echtzeit","Titel, Zurück, Pause und Weiter für Spotify, Browser und andere Player","Ein Ring für jede eingebaute Festplatte, rot ab 90 Prozent"};
            for(int i=0;i<3;i++)Row(g,80+i,title[i],note[i],preview||Desk.Get(tileKeys[i],1)==1);
            for(int i=0;i<3;i++){
                var r=Place(90+i);bool on=preview||Desk.Get(tileKeys[i],1)==1,below=preview?i==0:Desk.Get(tileKeys[i]+"Bar",0)==1;
                using(var path=Shape.Round(r,17))using(var pen=new Pen(hover==90+i?Look.Light:Look.Rest,1.2f))g.DrawPath(pen,path);
                var part=new RectangleF(below?r.X+r.Width/2-6:r.X+3,r.Y+3,r.Width/2+3,r.Height-6);using(var path=Shape.Round(part,14))using(var fill=new SolidBrush(Color.FromArgb(on?46:20,Look.Light)))g.FillPath(fill,path);
                Look.Text(g,"Desktop","Segoe UI",14,!below&&on?Look.Light:Look.Quiet,new RectangleF(r.X+3,r.Y+2,r.Width/2-6,r.Height-4),StringAlignment.Center,false);
                Look.Text(g,"Taskleiste","Segoe UI",14,below&&on?Look.Light:Look.Quiet,new RectangleF(r.X+r.Width/2-3,r.Y+2,r.Width/2,r.Height-4),StringAlignment.Center,false);
            }
            Look.Text(g,"Werte im ersten Widget, einzeln an und aus","Segoe UI",15,Look.Quiet,new RectangleF(48,292,700,26),StringAlignment.Near,false);
            for(int i=0;i<6;i++){
                var r=Place(93+i);bool on=preview?i!=2:Desk.Get(Parts.Keys[i],1)==1;
                using(var path=Shape.Round(r,17)){if(on)using(var fill=new SolidBrush(Color.FromArgb(46,Look.Light)))g.FillPath(fill,path);using(var pen=new Pen(hover==93+i?Look.Light:Look.Rest,1.2f))g.DrawPath(pen,path);}
                Look.Dot(g,r.X+18,r.Y+17,on?4:2.6f,on?Look.Light:Color.FromArgb(94,94,101));Look.Text(g,Parts.Names[i],"Segoe UI",14,on?Look.Light:Look.Quiet,new RectangleF(r.X+30,r.Y+1,r.Width-34,r.Height-2),StringAlignment.Near,false);
            }
            Look.Text(g,"Alle an den ursprünglichen Platz","Segoe UI Semibold",15,hover==83?Look.Spark:Look.Light,Place(83),StringAlignment.Near,false);
        }
        void DrawStarts(Graphics g){
            int on=starts.FindAll(delegate(StartItem i){return i.On;}).Count;
            string state=busy?"Wird umgestellt …":leanError??(starts.Count==0?"Kein Programm startet mit Windows.":on+" von "+starts.Count+" starten mit Windows. Ausgeschaltete Programme bleiben installiert."+(starts.Count>14?" Mausrad zeigt mehr.":""));
            Look.Text(g,state,"Segoe UI",15,leanError!=null&&!busy?Look.Danger:Look.Quiet,new RectangleF(48,72,764,26),StringAlignment.Near,false);
            for(int i=firstStart;i<Math.Min(starts.Count,firstStart+14);i++)Row(g,1000+i,starts[i].Title,starts[i].Note,starts[i].On);
            Look.Text(g,"Store-Apps in den Einstellungen","Segoe UI Semibold",15,hover==53?Look.Spark:Look.Light,Place(53),StringAlignment.Near,false);
        }
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [STAThread] static int Main(string[] args){
            SetProcessDPIAware();
            if(args.Length>1&&args[0]=="--capture"){Application.Run(new Panel(Path.GetFullPath(args[1]),args.Length>2?int.Parse(args[2]):0));return 0;}
            if(args.Length>2&&args[0]=="--probe")return Probe.Run(args[1],Path.GetFullPath(args[2]));
            if(args.Length>0&&args[0]=="--update")return Updates.Elevated();
            if(args.Length>0&&args[0]=="--autostart")return StartItem.Elevated(args);
            if(args.Length>0&&args[0]=="--shred"){var files=new string[args.Length-1];Array.Copy(args,1,files,0,files.Length);Application.Run(new ShredWindow(files));return 0;}
            if(args.Length>0&&args[0]=="--font")return Fonts.Elevated(args);
            if(args.Length>0&&args[0]=="--explorer")return ExplorerStyle.Elevated(args);
            if(args.Length>0&&args[0]=="--sounds"){Sounds.Set(Registry.CurrentUser,true);return 0;}
            if(args.Length>0&&args[0]=="--screenshots")return Shots.Move();
            if(Saver.Run(args))return 0;
            if(Array.IndexOf(args,"--background")>=0){
                if(Array.IndexOf(args,"--silent")<0&&Desk.Get("Sound",1)==1)try{Chime();}catch(InvalidOperationException){}
                bool first;using(var one=new Mutex(true,"Local\\CrystalGlow",out first)){if(!first)return 0;Application.Run(new Helper());}return 0;
            }
            Application.Run(new Panel(null,args.Length>0&&args[0].StartsWith("/c",StringComparison.OrdinalIgnoreCase)?1:0));return 0;
        }
    }
}
