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
    //   --settings     own window for the settings of Windows (Settings.cs), a number opens that page; --page does the same here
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
        readonly bool preview;readonly string capture;readonly List<string> schemes;string updateShown="";int first=0,hover=-1,frame=0;string scheme;int accent;bool animated,sound,own,saver,klang,symbols;int explorer=0;int page=0;List<Lean> lean=new List<Lean>();readonly HashSet<string> active=new HashSet<string>();bool busy=false;string leanError=null;List<StartItem> starts=new List<StartItem>();int firstStart=0;
        float zoom,normal=0,shift=0;readonly Stopwatch clock=Stopwatch.StartNew();readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();const int Rows=8,Starts=18;readonly Dictionary<string,Bitmap> packs=new Dictionary<string,Bitmap>(); // pointers and programs that fit on a page
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);int dark=1;DwmSetWindowAttribute(Handle,20,ref dark,4);}
        static readonly string[] pages={"Aussehen","Funktionen","Werkzeuge","Widgets","Autostart","Schlank"},heads={"Aussehen","Funktionen","Werkzeuge","Widgets","Autostart","Schlankes Windows"};
        static readonly string[] hints={"Farbe, Hintergrund und Mauszeiger","Läuft im Hintergrund und ist immer bereit","Ein Klick öffnet das Werkzeug","Auf dem Desktop ziehen zum Verschieben, Ecke unten rechts für die Größe","Diese Programme starten mit Windows","Spart Arbeitsspeicher und Strom, jederzeit umkehrbar"};
        static readonly string[] tileKeys={"Widget","Music","Drives"};
        // Name in the registry, title, explanation while the mouse is on it. "*" marks the ones that are kept elsewhere.
        static readonly string[] functions={
            "StartMenu|Crystal-OS-Startmenü|Mit Kacheln und Suche. Aus: Es öffnet sich wieder das bisherige Startmenü","CopyBar|Kopier-Leiste|Schmale goldene Leiste beim Kopieren und Verschieben. Aus: Fenster von Windows",
            "Settings|Eigene Einstellungen|Jeder Weg zu den Einstellungen öffnet zuerst das goldene Fenster. Aus: das von Windows","Quick|Schnelleinstellungen|Windows + A oder Klick auf Ton, Netzwerk und Akku neben der Uhr. Aus: das Fenster von Windows","Tasks|Task-Manager|Strg + Umschalt + Esc zeigt die Programme nach Verbrauch. Aus: der von Windows","Menu|Rechtsklick-Menü|Auf dem Desktop und in Ordnern, gehört zum Explorer-Stil. Aus: das Menü von Windows","Search|Schnellsuche|Alt + Leertaste: Programme, letzte Dateien, Rechnen, Uhrzeiten, Befehle","Clip|Zwischenablage|Windows + V: Texte, Bilder und Dateien im Crystal-OS-Stil",
            "VolumeRing|Lautstärke-Ring|Ersetzt die Leiste von Windows bei den Lautstärke-Tasten","Mixer|Lautstärke je Programm|Strg + Lautstärke-Taste regelt nur das Programm im Vordergrund",
            "ShotNames|Screenshots mit Datum|Windows + Druck speichert in deinen Ordner „Screenshots“","*Saver|Bildschirmschoner|Nach 10 Minuten: der Ring mit Uhrzeit",
            "CamSign|Kamera- und Mikrofon-Hinweis|Oben am Bildschirm steht, wer gerade zugreift","NetWatch|Internet-Hinweis|Meldet, wenn das Internet ausfällt und wieder geht",
            "UsbSign|USB-Hinweis|Sagt, wenn alles geschrieben ist, ein Klick wirft den Stick aus","DiskWatch|Festplatten-Wächter|Prüft zweimal am Tag und meldet sich nur bei Problemen",
            "*Sound|Startton|Der Klang beim Anmelden","*Klang|Eigene Systemklänge|Meldungen und Fehler klingen nach Crystal OS"};
        static readonly string[] tools={
            "Lautstärke-Mischer|Ein Ring für jedes Programm mit Ton","Internet-Tempo messen|Herunterladen, Hochladen und Antwortzeit",
            "Festplatten prüfen|Zeigt, was sie über ihren Zustand melden","Treiber prüfen|Zeigt Geräte, die nicht richtig laufen","Task-Manager|Programme nach Verbrauch sortiert, mit einem Klick beendet",
            "PC auffrischen|Leert Zwischenspeicher und Papierkorb, fragt vorher","Doppelte Dateien finden|Gleicher Inhalt, Kopien kommen in den Papierkorb",
            "Einstellungen|Bildschirm, Ton, Netzwerk und mehr im Crystal-OS-Stil","Programme deinstallieren|Sucht danach nach Überbleibseln","Dateien sicher löschen|Überschreibt den Inhalt, dann ist er endgültig weg",
            "Schriftart für Windows|Eine andere Schrift in Fenstern und Menüs","Screenshots öffnen|Zeigt den Ordner mit deinen Bildern"};
        public Panel(string capture):this(capture,0){}
        public Panel(string capture,int start){page=start;lean=Lean.Read();
            this.capture=capture;preview=capture!=null;Text="Crystal OS";BackColor=Look.Back;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedSingle;KeyPreview=true;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))normal=zoom=preview?1.3f:Math.Min(g.DpiX/96f*1.15f,Screen.PrimaryScreen.WorkingArea.Height/660f);
            ClientSize=new Size((int)(860*zoom),(int)(580*zoom));StartPosition=FormStartPosition.CenterScreen;
            try{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch(ArgumentException){}
            schemes=Desk.Schemes();if(schemes.Count==0&&preview)schemes.AddRange("Aero Dark|DarkCrystal|DarkElegant|Glass|Material|Neon|Onyx|Volta".Split('|'));Load();
            timer.Interval=50;timer.Tick+=delegate{frame++;if(this.capture!=null&&frame==12){using(var b=new Bitmap(ClientSize.Width,ClientSize.Height)){DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));b.Save(this.capture,ImageFormat.Png);}Close();return;}if(frame%10==0&&(Updates.Now!=Updates.State.Current||updateShown!=Updates.Text))Invalidate();Invalidate(Rectangle.Round(new RectangleF(30*zoom,14*zoom,120*zoom,110*zoom)));};timer.Start();if(!preview)Updates.Look1();
        }
        new void Load(){scheme=Desk.Scheme;accent=Desk.Accent;own=Desk.OwnPicture;animated=Desk.Get("Animated",1)==1;sound=Desk.Get("Sound",1)==1;saver=preview||Saver.On;klang=preview||Sounds.On(Registry.CurrentUser);explorer=preview?1:ExplorerStyle.State();symbols=preview||Symbols.On();ReadLean();if(page==4)starts=preview?SampleStarts():StartItem.Read();firstStart=Math.Max(0,Math.Min(firstStart,starts.Count-Starts));if(preview){scheme="DarkCrystal";accent=colours[0].ToArgb()&0xFFFFFF;own=true;}first=Fit(schemes.IndexOf(scheme)-4);Invalidate();}
        // Pictures of the pointers in a pack. They are drawn on the colour of the row, because old pointers have no soft edges of their own.
        Bitmap Pack(string name,Color ground){string key=ground.ToArgb()+name;Bitmap b;if(!packs.TryGetValue(key,out b))packs[key]=b=Pointers.Row(Pointers.Sample(name),(int)(24*zoom),(int)(8*zoom),ground);return b;}
        protected override void Dispose(bool disposing){if(disposing){timer.Dispose();foreach(var b in packs.Values)b.Dispose();packs.Clear();}base.Dispose(disposing);}
        // Maximized: the content grows by up to two fifths and stands in the middle of the space next to the list.
        protected override void OnResize(EventArgs e){base.OnResize(e);if(normal==0||WindowState==FormWindowState.Minimized)return;bool full=WindowState==FormWindowState.Maximized;float to=full?Math.Min(normal*1.4f,Math.Min(ClientSize.Width/860f,ClientSize.Height/580f)):normal;shift=full?Math.Max(0,(ClientSize.Width/to-860)/2):0;if(to!=zoom){zoom=to;foreach(var b in packs.Values)b.Dispose();packs.Clear();}Invalidate();}
        int Fit(int from){return Math.Max(0,Math.Min((from+1)/2*2,(schemes.Count-Rows+1)/2*2));}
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
        // Every clickable place: 0-5 colours, 10-12 background, 13 back to gold, 15 Explorer, 40-45 pages, 46 update, 50-52 all savings, 53 Windows settings,
        // 60-79 savings, 80-83 widgets, 90-92 their place, 93-98 values of the first one, 100+ pointers, 200+ functions, 300+ tools, 1000+ autostart
        const float X0=212,Half=300;
        static RectangleF Cell(int i,float top,float height,float step){return new RectangleF(X0+i%2*(Half+16),top+i/2*step,Half,height);}
        RectangleF Place(int id){
            if(id<6)return new RectangleF(X0+id*60,112,50,50);
            if(id>=10&&id<13)return new RectangleF(X0+(id-10)*208,206,200,40);
            if(id==15||id==16)return Cell(id-15,446,42,0);if(id==13)return new RectangleF(X0,498,616,34);
            if(id>=40&&id<46)return new RectangleF(12,150+(id-40)*46,156,40);if(id==46)return new RectangleF(12,532,156,34);
            if(id>=50&&id<53)return new RectangleF(X0+(id-50)*208,484,200,40);if(id==53)return new RectangleF(X0,532,300,28);
            if(id>=60&&id<80)return Cell(id-60,96,44,52);
            if(id>=80&&id<83)return new RectangleF(X0,96+(id-80)*60,400,52);if(id==83)return new RectangleF(X0,416,300,40);
            if(id>=90&&id<93)return new RectangleF(X0+416,96+(id-90)*60+7,200,38);if(id>=93&&id<99)return new RectangleF(X0+(id-93)%3*208,314+(id-93)/3*46,200,38);
            if(id>=1000)return Cell(id-1000-firstStart,96,40,47);
            if(id>=300)return Cell(id-300,96,60,70);if(id>=200)return Cell(id-200,88,43,49);
            return Cell(id-100-first,292,36,36);
        }
        IEnumerable<int> Ids(){
            for(int id=40;id<46;id++)yield return id;if(Updates.Now==Updates.State.Ready||Updates.Now==Updates.State.Failed)yield return 46;
            if(page==0){for(int id=0;id<6;id++)yield return id;for(int id=10;id<14;id++)yield return id;yield return 15;yield return 16;for(int i=first;i<Math.Min(schemes.Count,first+Rows);i++)yield return 100+i;}
            if(page==1)for(int i=0;i<functions.Length;i++)yield return 200+i;
            if(page==2)for(int i=0;i<tools.Length;i++)yield return 300+i;
            if(page==3){for(int id=80;id<84;id++)yield return id;for(int id=90;id<99;id++)yield return id;}
            if(page==4){for(int i=firstStart;i<Math.Min(starts.Count,firstStart+Starts);i++)yield return 1000+i;yield return 53;}
            if(page==5){for(int i=0;i<lean.Count;i++)yield return 60+i;for(int id=50;id<53;id++)yield return id;}
        }
        int At(Point p){foreach(int id in Ids())if(Place(id).Contains(p.X/zoom-(id>=40&&id<47?0:shift),p.Y/zoom))return id;return -1;}
        bool On(int id){
            if(preview&&id>=200&&id<300)return id!=210;
            if(id>=200&&id<300){string key=functions[id-200].Split('|')[0];return key=="*Saver"?saver:key=="*Sound"?sound:key=="*Klang"?klang:Desk.Get(key,1)==1;}
            return false;
        }
        // One line at the bottom instead of a small text under every entry.
        string Hint(){
            if(busy)return "Wird umgestellt …";if(leanError!=null)return leanError;int h=hover;
            if(h>=200&&h<300)return functions[h-200].StartsWith("Search|")&&Desk.Get("SearchBlocked",0)==1&&!preview?"Alt + Leertaste gehört gerade einem anderen Programm":functions[h-200].Split('|')[2];
            if(h>=300&&h<400)return tools[h-300].Split('|')[1];if(h>=1000&&h-1000<starts.Count)return starts[h-1000].Note;if(h>=60&&h-60<lean.Count)return lean[h-60].Note;
            if(h>=100&&h-100<schemes.Count)return "Mauszeiger „"+Pointers.Show(schemes[h-100])+"“ verwenden";if(h>=0&&h<6)return "Akzentfarbe "+names[h];
            switch(h){case 10:return "Der Ring leuchtet, das Licht wandert";case 11:return "Dasselbe Bild ohne Bewegung";case 12:return "Ein Bild von deinem PC";case 13:return "Farbe, Hintergrund, Zeiger und Klänge wie am Anfang";case 15:return explorer<0?"Dafür fehlt Windhawk":"Fenster des Explorers in Schwarz und Gold";case 16:return "Laufwerke, Ordner und Papierkorb. Der Explorer startet dabei kurz neu";
                case 50:return "Nur das, was niemand vermisst";case 51:return "Auch Drucker, Suchindex und Animationen";case 52:return "Alle alten Werte zurück";case 53:return "Öffnet die Einstellungen von Windows";
                case 80:return "Auslastung, Temperaturen, Download und Upload";case 81:return "Für Spotify, Browser und andere Player";case 82:return "Rot ab 90 Prozent";case 83:return "Falls eines nicht mehr zu finden ist";}
            if(page==4&&starts.Count>Starts)return "Mausrad zeigt mehr. Ausgeschaltete Programme bleiben installiert.";if(page==4)return "Ausgeschaltete Programme bleiben installiert.";
            if(page==5&&lean.Count==0)return "Die Liste der Einstellungen fehlt.";return page==0||page==3?"":"Mit der Maus auf einen Eintrag zeigen, dann steht hier die Erklärung.";
        }
        protected override void OnMouseMove(MouseEventArgs e){int id=At(e.Location);if(id!=hover){hover=id;Cursor=id>=0?Cursors.Hand:Cursors.Default;Invalidate();}}
        protected override void OnMouseWheel(MouseEventArgs e){if(page==4){firstStart=Math.Max(0,Math.Min((starts.Count-Starts+1)/2*2,firstStart-Math.Sign(e.Delta)*2));Invalidate();return;}if(page==0){first=Fit(first-Math.Sign(e.Delta)*4);Invalidate();}}
        protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Escape)Close();if(e.KeyCode==Keys.Down||e.KeyCode==Keys.Up){page=(page+(e.KeyCode==Keys.Down?1:5))%6;leanError=null;hover=-1;Load();}}
        protected override void OnMouseClick(MouseEventArgs e){
            int id=At(e.Location);if(id<0||e.Button!=MouseButtons.Left||preview)return;
            try{
                if(id>=40&&id<46){page=id-40;leanError=null;}
                else if(id==46){if(Updates.Now==Updates.State.Failed){MessageBox.Show(this,Updates.Error,"Crystal OS");Updates.Now=Updates.State.Unknown;Updates.Look1();}else Updates.Start(delegate{try{BeginInvoke(new Action(Close));}catch(InvalidOperationException){}});return;}
                else if(id>=80&&id<83){Desk.Set(tileKeys[id-80],Desk.Get(tileKeys[id-80],1)==1?0:1);StartGlow();}
                else if(id==83)Tile.Reset();
                else if(id>=93&&id<99){Desk.Set(Parts.Keys[id-93],Desk.Get(Parts.Keys[id-93],1)==1?0:1);StartGlow();}
                else if(id>=90&&id<93){string key=tileKeys[id-90]+"Bar";Desk.Set(key,Desk.Get(key,0)==1?0:1);Desk.Set(tileKeys[id-90],1);StartGlow();}
                else if(id>=200&&id<300){
                    string key=functions[id-200].Split('|')[0];bool now=On(id);
                    if(key=="*Saver")Saver.Set(!now);else if(key=="*Sound"){Desk.Set("Sound",now?0:1);if(!now)Chime();}else if(key=="*Klang"){Sounds.Set(Registry.CurrentUser,!now);if(!now)Sounds.Play("Meldung");}else{Desk.Set(key,now?0:1);StartGlow();}
                }
                else if(id>=300&&id<400){Open(id-300);return;}
                else if(id==53)Settings.Windows("ms-settings:startupapps");
                else if(id>=1000){var start=starts[id-1000];Work(delegate{return start.Switch(!start.On);});return;}
                else if(id>=50&&id<53){SwitchLean(lean.FindAll(delegate(Lean i){return id==50?i.Default&&!active.Contains(i.Id):id==51?!active.Contains(i.Id):active.Contains(i.Id);}),id!=52);return;}
                else if(id>=60&&id<80){var item=lean[id-60];SwitchLean(new List<Lean>{item},!active.Contains(item.Id));return;}
                else if(id==15){Work(ExplorerStyle.Switch);return;}
                else if(id==16){Work(Symbols.Switch);return;}
                else if(id<6)Desk.SetAccent(colours[id]);
                else if(id>=100)Desk.SetScheme(schemes[id-100]);
                else if(id==10||id==11){if(!own)Desk.SetWallpaper(Desk.Picture);Desk.Set("Animated",id==10?1:0);StartGlow();}
                else if(id==12)using(var pick=new OpenFileDialog{Title="Eigenes Hintergrundbild",Filter="Bilder|*.jpg;*.jpeg;*.png;*.bmp"}){if(pick.ShowDialog(this)==DialogResult.OK)Desk.SetWallpaper(pick.FileName);}
                else if(id==13){Desk.SetAccent(colours[0]);if(schemes.Contains("DarkCrystal"))Desk.SetScheme("DarkCrystal");Desk.SetWallpaper(Desk.Picture);Desk.Set("Animated",1);Desk.Set("Sound",1);Sounds.Set(Registry.CurrentUser,true);StartGlow();}
            }catch(Exception ex){MessageBox.Show(this,ex.Message,"Crystal OS");}
            int keep=first;Load();if(id>=100)first=keep;
        }
        void Open(int tool){
            switch(tool){
                case 0:new MixerWindow(false).Show();break;case 1:new SpeedWindow(-1).Show();break;case 2:Health.Check(true);break;case 3:Drivers.CheckAndTell(true);break;case 4:TasksKey.Open();break;case 5:Freshen.Ask(this);break;
                case 6:new TwinWindow().Show();break;case 7:Settings.Show(-1);break;case 8:new UninstallWindow(-1).Show();break;case 9:new ShredWindow(null).Show();break;case 10:new FontWindow(null).Show();break;
                case 11:string folder=Shots.Folder;if(folder.Length>0){Directory.CreateDirectory(folder);Process.Start(new ProcessStartInfo("explorer.exe","\""+folder+"\""){UseShellExecute=false});}break;
            }
        }
        static void StartGlow(){Process.Start(new ProcessStartInfo(Path.Combine(Desk.Folder,"CrystalPanel.exe"),"--background --silent"){UseShellExecute=false});}
        public static void Chime(){string file=Path.Combine(Desk.Folder,"Extras\\Startton.wav");if(File.Exists(file))using(var player=new System.Media.SoundPlayer(file))player.PlaySync();}
        static readonly Color Side=Color.FromArgb(17,17,20),Card=Color.FromArgb(21,21,24),Over=Color.FromArgb(29,29,33),Lit=Color.FromArgb(38,34,29),Dim=Color.FromArgb(94,94,101);
        static void Box(Graphics g,RectangleF r,float radius,Color fill,Color edge){using(var path=Shape.Round(r,radius)){using(var b=new SolidBrush(fill))g.FillPath(b,path);if(edge.A>0)using(var pen=new Pen(edge,1.2f))g.DrawPath(pen,path);}}
        void Label(Graphics g,string text,float y){Look.Text(g,text,"Segoe UI Semibold",14,Look.Soft,new RectangleF(X0,y,620,22),StringAlignment.Near,false);}
        static void Knob(Graphics g,float x,float y,bool on){Box(g,new RectangleF(x,y,38,20),10,on?Look.Light:Color.FromArgb(44,44,49),Color.Transparent);Look.Dot(g,on?x+28:x+10,y+10,7,on?Look.Back:Color.FromArgb(150,150,156));}
        void Row(Graphics g,int id,string title,bool on){
            var r=Place(id);Box(g,r,10,hover==id&&!busy?Over:Card,Color.Transparent);
            Look.Text(g,title,"Segoe UI",15,busy?Look.Quiet:on?Look.Ink:Look.Soft,new RectangleF(r.X+16,r.Y-1,r.Width-76,r.Height),StringAlignment.Near,false);Knob(g,r.Right-52,r.Y+r.Height/2-10,on);
        }
        void Choice(Graphics g,int id,string text,bool on){var r=Place(id);Box(g,r,10,on?Lit:hover==id?Over:Card,on?Look.Blend(Lit,Look.Light,.6f):Color.Transparent);Look.Text(g,text,on?"Segoe UI Semibold":"Segoe UI",14,on?Look.Light:Look.Soft,new RectangleF(r.X+4,r.Y-1,r.Width-8,r.Height),StringAlignment.Center,false);}
        protected override void OnPaint(PaintEventArgs e){
            Graphics g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.Clear(Look.Back);g.ScaleTransform(zoom,zoom);
            using(var b=new SolidBrush(Side))g.FillRectangle(b,0,0,180,Math.Max(580,ClientSize.Height/zoom+1));
            float turn=clock.ElapsedMilliseconds%4200/4200f;Small(g,90,56,27,turn);Look.Text(g,"Crystal OS","Segoe UI Semibold",16,Look.Ink,new RectangleF(10,96,160,26),StringAlignment.Center,false);
            for(int i=0;i<6;i++){
                var r=Place(40+i);bool on=page==i;if(on||hover==40+i)Box(g,r,10,on?Lit:Over,Color.Transparent);if(on)Box(g,new RectangleF(r.X,r.Y+11,3,r.Height-22),1.5f,Look.Light,Color.Transparent);
                Look.Text(g,pages[i],on?"Segoe UI Semibold":"Segoe UI",15,on?Look.Ink:hover==40+i?Look.Light:Look.Soft,new RectangleF(r.X+20,r.Y-1,r.Width-24,r.Height),StringAlignment.Near,false);
            }
            string fresh=preview?"Update laden":Updates.Text;updateShown=fresh;
            if(fresh.Length>0){var r=Place(46);bool ready=preview||Updates.Now==Updates.State.Ready;if(ready)Box(g,r,17,hover==46?Look.Spark:Look.Light,Color.Transparent);Look.Text(g,fresh,ready?"Segoe UI Semibold":"Segoe UI",13,ready?Look.Back:Updates.Now==Updates.State.Failed?Look.Danger:Look.Quiet,new RectangleF(r.X,r.Y-1,r.Width,r.Height),StringAlignment.Center,false);}
            g.TranslateTransform(shift,0);Look.Text(g,heads[page],"Segoe UI Light",27,Look.Ink,new RectangleF(X0-1,20,620,38),StringAlignment.Near,false);Look.Text(g,hints[page],"Segoe UI",14,Look.Quiet,new RectangleF(X0,56,620,24),StringAlignment.Near,false);
            if(page==0)DrawLook(g);
            else if(page==1)for(int i=0;i<functions.Length;i++)Row(g,200+i,functions[i].Split('|')[1],On(200+i));
            else if(page==2)for(int i=0;i<tools.Length;i++){var r=Place(300+i);bool lit=hover==300+i;Box(g,r,10,lit?Over:Card,Color.Transparent);Look.Text(g,tools[i].Split('|')[0],"Segoe UI",15,lit?Look.Light:Look.Ink,new RectangleF(r.X+16,r.Y-1,r.Width-56,r.Height),StringAlignment.Near,false);
                using(var pen=new Pen(lit?Look.Light:Dim,1.8f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})g.DrawLines(pen,new[]{new PointF(r.Right-26,r.Y+24),new PointF(r.Right-20,r.Y+30),new PointF(r.Right-26,r.Y+36)});}
            else if(page==3)DrawTiles(g);
            else if(page==4){for(int i=firstStart;i<Math.Min(starts.Count,firstStart+Starts);i++)Row(g,1000+i,starts[i].Title,starts[i].On);if(starts.Count==0)Label(g,"Kein Programm startet mit Windows.",100);}
            else{for(int i=0;i<lean.Count;i++)Row(g,60+i,lean[i].Title,active.Contains(lean[i].Id));string[] all={"Empfohlen","Alles sparen","Wie Windows"};for(int i=0;i<3;i++)Choice(g,50+i,all[i],false);}
            if(page==4)Look.Text(g,hover==53?"Öffnet die Einstellungen von Windows":Hint(),"Segoe UI",13,leanError!=null&&!busy?Look.Danger:Look.Quiet,new RectangleF(X0,520,620,20),StringAlignment.Near,false);
            else Look.Text(g,Hint(),"Segoe UI",13,leanError!=null&&!busy?Look.Danger:Look.Quiet,new RectangleF(X0,542,620,22),StringAlignment.Near,false);
            if(page==4)Look.Text(g,"Store-Apps in den Einstellungen","Segoe UI Semibold",14,hover==53?Look.Spark:Look.Light,new RectangleF(X0,542,300,22),StringAlignment.Near,false);
        }
        static void Small(Graphics g,float x,float y,float r,float turn){
            double a=turn*2*Math.PI;float sx=x+r*(float)Math.Sin(a),sy=y-r*(float)Math.Cos(a);using(var pen=new Pen(Look.Rest,1.5f))g.DrawEllipse(pen,x-r,y-r,r*2,r*2);
            for(int i=0;i<36;i++){float p=(i+1)/36f;using(var pen=new Pen(Look.Blend(Look.Rest,Look.Light,p*p),1.5f+1.6f*p*p))g.DrawArc(pen,x-r,y-r,r*2,r*2,(turn-.4f+.4f*i/36)*360-90,.4f*10+.6f);}
            Look.Glow(g,sx,sy,15,Look.Light,.55f);Look.Dot(g,sx,sy,3.6f,Look.Spark);
        }
        void DrawLook(Graphics g){
            int now=Array.FindIndex(colours,delegate(Color c){return (c.ToArgb()&0xFFFFFF)==accent;});Label(g,"Farbe"+(now<0?"":"  ·  "+names[now]),86);
            for(int i=0;i<6;i++){var r=Place(i);using(var brush=new SolidBrush(colours[i]))g.FillEllipse(brush,r.X+8,r.Y+8,34,34);if(i==now||i==hover)using(var pen=new Pen(i==now?Look.Light:Dim,2))g.DrawEllipse(pen,r.X+3,r.Y+3,44,44);}
            Label(g,"Hintergrund",176);Choice(g,10,"Leuchtender Ring",own&&animated);Choice(g,11,"Stiller Ring",own&&!animated);Choice(g,12,"Eigenes Bild …",!own);
            Label(g,"Mauszeiger",264);Box(g,new RectangleF(X0,288,616,152),10,Card,Color.Transparent);
            for(int i=first;i<Math.Min(schemes.Count,first+Rows);i++){
                var r=Place(100+i);bool on=schemes[i]==scheme;if(on||hover==100+i)Box(g,new RectangleF(r.X+6,r.Y+1,r.Width-12,r.Height-2),7,on?Lit:Over,Color.Transparent);Look.Dot(g,r.X+22,r.Y+18,on?4:2.6f,on?Look.Light:Dim);var pack=Pack(schemes[i],on?Lit:hover==100+i?Over:Card);var keep=g.Save();g.ResetTransform();g.DrawImageUnscaled(pack,(int)((r.Right-142+shift)*zoom),(int)((r.Y+6)*zoom));g.Restore(keep);
                Look.Text(g,Pointers.Show(schemes[i]),on?"Segoe UI Semibold":"Segoe UI",14,on?Look.Ink:hover==100+i?Look.Light:Look.Soft,new RectangleF(r.X+36,r.Y-1,r.Width-182,r.Height),StringAlignment.Near,false);
            }
            if(schemes.Count>Rows){float part=Math.Max(18,136f*Rows/schemes.Count),y=296+(136-part)*first/Math.Max(1,Fit(9999));Box(g,new RectangleF(X0+606,y,4,part),2,Color.FromArgb(80,80,87),Color.Transparent);}
            Row(g,15,"Explorer im Crystal-OS-Stil",explorer==1);Row(g,16,"Symbole im Crystal-OS-Stil",symbols);var b=Place(13);Box(g,b,10,hover==13?Over:Card,Color.Transparent);Look.Text(g,"Alles zurück auf Schwarz-Gold","Segoe UI",15,hover==13?Look.Light:Look.Soft,new RectangleF(b.X+16,b.Y-1,b.Width-20,b.Height),StringAlignment.Near,false);
        }
        void DrawTiles(Graphics g){
            string[] title={"Uhr, CPU, GPU und Internet","Musik","Speicherplatz"};
            for(int i=0;i<3;i++){
                bool on=preview||Desk.Get(tileKeys[i],1)==1,below=preview?i==0:Desk.Get(tileKeys[i]+"Bar",0)==1;Row(g,80+i,title[i],on);
                var r=Place(90+i);Box(g,r,10,Card,hover==90+i?Look.Blend(Card,Look.Light,.4f):Color.Transparent);if(on)Box(g,new RectangleF(below?r.X+100:r.X+3,r.Y+3,97,r.Height-6),8,Lit,Look.Blend(Lit,Look.Light,.5f));
                Look.Text(g,"Desktop","Segoe UI",13,!below&&on?Look.Light:Look.Quiet,new RectangleF(r.X,r.Y-1,100,r.Height),StringAlignment.Center,false);Look.Text(g,"Taskleiste","Segoe UI",13,below&&on?Look.Light:Look.Quiet,new RectangleF(r.X+100,r.Y-1,100,r.Height),StringAlignment.Center,false);
            }
            Label(g,"Das zeigt das erste Widget",284);for(int i=0;i<6;i++)Choice(g,93+i,Parts.Names[i],preview?i!=2:Desk.Get(Parts.Keys[i],1)==1);
            var b=Place(83);Look.Text(g,"Widgets an den ursprünglichen Platz","Segoe UI Semibold",14,hover==83?Look.Spark:Look.Light,b,StringAlignment.Near,false);
        }
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [STAThread] static int Main(string[] args){
            SetProcessDPIAware();
            if(args.Length>1&&args[0]=="--capture"){Application.Run(new Panel(Path.GetFullPath(args[1]),args.Length>2?int.Parse(args[2]):0));return 0;}
            if(args.Length>2&&args[0]=="--probe")return Probe.Run(args[1],Path.GetFullPath(args[2]));
            if(args.Length>0&&args[0]=="--settings")return Settings.Run(args);
            if(args.Length>0&&args[0]=="--tasks")return TaskWindow.Run();
            if(args.Length>0&&args[0]=="--update")return Updates.Elevated();
            if(args.Length>0&&args[0]=="--autostart")return StartItem.Elevated(args);
            if(args.Length>0&&args[0]=="--shred"){var files=new string[args.Length-1];Array.Copy(args,1,files,0,files.Length);Application.Run(new ShredWindow(files));return 0;}
            if(args.Length>0&&args[0]=="--font")return Fonts.Elevated(args);
            if(args.Length>0&&args[0]=="--explorer")return ExplorerStyle.Elevated(args);
            if(args.Length>0&&args[0]=="--icons")return Symbols.Elevated(args);
            if(args.Length>0&&args[0]=="--sounds"){Sounds.Set(Registry.CurrentUser,true);return 0;}
            if(args.Length>0&&args[0]=="--screenshots")return Shots.Move();
            if(Saver.Run(args))return 0;
            if(Array.IndexOf(args,"--background")>=0){
                if(Array.IndexOf(args,"--silent")<0&&Desk.Get("Sound",1)==1)try{Chime();}catch(InvalidOperationException){}
                bool first;using(var one=new Mutex(true,"Local\\CrystalGlow",out first)){if(!first)return 0;Application.Run(new Helper());}return 0;
            }
            int page;if(args.Length>1&&args[0]=="--page"&&int.TryParse(args[1],out page)){Application.Run(new Panel(null,Math.Max(0,Math.Min(5,page))));return 0;}
            Application.Run(new Panel(null,args.Length>0&&args[0].StartsWith("/c",StringComparison.OrdinalIgnoreCase)?1:0));return 0;
        }
    }
}
