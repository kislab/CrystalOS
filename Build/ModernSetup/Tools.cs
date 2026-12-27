using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DarkCrystal {
    // Keys for the whole system. The callback decides and returns true when Windows must not see the key.
    sealed class KeyHook : IDisposable {
        delegate IntPtr Hook(int code,IntPtr message,IntPtr data);
        [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int kind,Hook hook,IntPtr module,uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] public static extern void keybd_event(byte key,byte scan,uint flags,IntPtr extra);
        readonly Hook callback;IntPtr hook;
        public KeyHook(Func<int,bool,bool> key){
            callback=delegate(int code,IntPtr message,IntPtr data){if(code>=0){int m=message.ToInt32();if(key(Marshal.ReadInt32(data),m==0x100||m==0x104))return new IntPtr(1);}return CallNextHookEx(hook,code,message,data);};
            hook=SetWindowsHookEx(13,callback,GetModuleHandle(null),0);if(hook==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
        }
        public static bool Down(int key){return GetAsyncKeyState(key)<0;}
        public void Dispose(){if(hook!=IntPtr.Zero)UnhookWindowsHookEx(hook);hook=IntPtr.Zero;}
    }

    // Win + V. Everything stays in memory until logoff; only pinned texts are stored, encrypted for this account.
    sealed class Clip : Form {
        public sealed class Item{public string Text;public Bitmap Picture;public string[] Files;public bool Pin;public DateTime At=DateTime.Now;}
        [DllImport("user32.dll",SetLastError=true)] static extern bool AddClipboardFormatListener(IntPtr window);
        [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        const int Rows=7,Most=40,Pictures=10;readonly List<Item> items=new List<Item>();List<Item> shown=new List<Item>();readonly TextBox box=new TextBox();readonly KeyHook keys;readonly bool live;
        readonly System.Windows.Forms.Timer wait=new System.Windows.Forms.Timer{Interval=80},paste=new System.Windows.Forms.Timer{Interval=90};int at=0,first=0,tries=0;float zoom=1;bool swallowed=false,skip=false;IntPtr before;
        static string Store{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CrystalOS\\Angeheftet.dat");}}
        public Clip(bool live){
            this.live=live;Text="CrystalOS Zwischenablage";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;BackColor=Look.Back;TopMost=true;KeyPreview=true;
            box.BorderStyle=BorderStyle.None;box.BackColor=Look.Back;box.ForeColor=Look.Ink;box.MaxLength=80;Controls.Add(box);box.TextChanged+=delegate{at=first=0;Filter();};Deactivate+=delegate{Hide();};
            wait.Tick+=delegate{wait.Stop();ReadBoard();};paste.Tick+=delegate{if(KeyHook.Down(0x5B)||KeyHook.Down(0x5C)||KeyHook.Down(0x0D))return;paste.Stop();if(GetForegroundWindow()!=before)return;KeyHook.keybd_event(0x11,0,0,IntPtr.Zero);KeyHook.keybd_event(0x56,0,0,IntPtr.Zero);KeyHook.keybd_event(0x56,0,2,IntPtr.Zero);KeyHook.keybd_event(0x11,0,2,IntPtr.Zero);};
            IntPtr force=Handle;if(!live)return;LoadPins();if(!AddClipboardFormatListener(Handle))throw new System.ComponentModel.Win32Exception();keys=new KeyHook(Key);
        }
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x80;p.ClassStyle|=0x20000;return p;}}
        protected override void Dispose(bool disposing){if(disposing){if(live)RemoveClipboardFormatListener(Handle);if(keys!=null)keys.Dispose();wait.Dispose();paste.Dispose();foreach(var i in items)if(i.Picture!=null)i.Picture.Dispose();}base.Dispose(disposing);}
        bool Key(int key,bool down){
            if(key!=0x56)return false;if(!down){bool mine=swallowed;swallowed=false;return mine;}
            if(!KeyHook.Down(0x5B)&&!KeyHook.Down(0x5C)||KeyHook.Down(0x10)||KeyHook.Down(0x11)||KeyHook.Down(0x12))return false;
            if(!swallowed){swallowed=true;StartKeys.Joined=true;BeginInvoke(new Action(delegate{KeyHook.keybd_event(0xE8,0,0,IntPtr.Zero);KeyHook.keybd_event(0xE8,0,2,IntPtr.Zero);if(Visible)Hide();else Open();}));}return true; // the unused key keeps the start menu closed
        }
        protected override void WndProc(ref Message m){if(m.Msg==0x31D){tries=0;wait.Stop();wait.Start();}base.WndProc(ref m);}
        // Password managers mark what must not be remembered.
        static bool Secret(IDataObject d){
            if(d.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing")||d.GetDataPresent("Clipboard Viewer Ignore"))return true;
            var s=d.GetDataPresent("CanIncludeInClipboardHistory")?d.GetData("CanIncludeInClipboardHistory") as Stream:null;return s!=null&&s.ReadByte()==0;
        }
        void ReadBoard(){
            if(skip){skip=false;return;}
            try{var d=Clipboard.GetDataObject();if(d!=null)Take(d);}
            catch(ExternalException){if(tries++<5)wait.Start();}catch(OutOfMemoryException){}
        }
        public void Take(IDataObject d){
            if(Secret(d))return;var item=new Item();
            if(d.GetDataPresent(DataFormats.FileDrop))item.Files=d.GetData(DataFormats.FileDrop) as string[];
            else if(d.GetDataPresent(DataFormats.UnicodeText)){item.Text=d.GetData(DataFormats.UnicodeText) as string;if(item.Text==null||item.Text.Trim().Length==0||item.Text.Length>500000)return;}
            else if(d.GetDataPresent(DataFormats.Bitmap)){var p=d.GetData(DataFormats.Bitmap) as Image;if(p==null)return;using(p){if((long)p.Width*p.Height>40000000)return;item.Picture=new Bitmap(p);}}
            if(item.Text==null&&item.Picture==null&&(item.Files==null||item.Files.Length==0))return;
            var same=items.Find(delegate(Item i){return item.Text!=null?i.Text==item.Text:item.Files!=null&&i.Files!=null&&string.Join("|",i.Files)==string.Join("|",item.Files);});if(same!=null){item.Pin=same.Pin;items.Remove(same);}
            items.Insert(0,item);Trim();if(Visible)Filter();
        }
        void Trim(){int n=0,p=0;for(int i=0;i<items.Count;i++){var x=items[i];if(x.Pin)continue;if(x.Picture!=null)p++;if(++n>Most||x.Picture!=null&&p>Pictures){if(x.Picture!=null)x.Picture.Dispose();items.RemoveAt(i--);}}}
        static string Title(Item i){if(i.Files!=null)return i.Files.Length==1?Path.GetFileName(i.Files[0]):i.Files.Length+" Dateien: "+Path.GetFileName(i.Files[0])+" …";if(i.Picture!=null)return "Bild, "+i.Picture.Width+" × "+i.Picture.Height;string t=i.Text.Length>300?i.Text.Substring(0,300):i.Text;return System.Text.RegularExpressions.Regex.Replace(t.Trim(),@"\s+"," ");}
        void Filter(){
            string f=box.Text.Trim();shown=items.FindAll(delegate(Item i){return f.Length==0||Title(i).IndexOf(f,StringComparison.CurrentCultureIgnoreCase)>=0||i.Text!=null&&i.Text.IndexOf(f,StringComparison.CurrentCultureIgnoreCase)>=0;});
            var pins=shown.FindAll(delegate(Item i){return i.Pin;});shown.RemoveAll(delegate(Item i){return i.Pin;});shown.InsertRange(0,pins);Move(0);Invalidate();
        }
        new void Move(int by){at=Math.Max(0,Math.Min(shown.Count-1,at+by));if(at<first)first=at;if(at>=first+Rows)first=at-Rows+1;first=Math.Max(0,Math.Min(first,Math.Max(0,shown.Count-Rows)));Invalidate();}
        void Open(){
            before=GetForegroundWindow();var s=Screen.FromPoint(Cursor.Position).WorkingArea;zoom=Screen.PrimaryScreen.Bounds.Height/900f;int w=(int)(460*zoom),h=(int)(530*zoom);
            Bounds=new Rectangle(Math.Max(s.X,Math.Min(s.Right-w-8,Cursor.Position.X-w/2)),Math.Max(s.Y,Math.Min(s.Bottom-h-8,Cursor.Position.Y+12)),w,h);using(var path=Shape.Round(new RectangleF(0,0,w,h),18*zoom))Region=new Region(path);
            box.Font=new Font("Segoe UI Light",19*zoom,GraphicsUnit.Pixel);box.SetBounds((int)(58*zoom),(int)(19*zoom),(int)(370*zoom),(int)(28*zoom));at=first=0;if(box.TextLength>0)box.Text="";else Filter();Show();SetForegroundWindow(Handle);Activate();box.Focus();
        }
        void Use(int i){
            if(i<0||i>=shown.Count)return;var item=shown[i];Hide();
            try{skip=true;if(item.Files!=null){var list=new System.Collections.Specialized.StringCollection();list.AddRange(item.Files);Clipboard.SetFileDropList(list);}else if(item.Picture!=null)Clipboard.SetImage(item.Picture);else Clipboard.SetText(item.Text);}
            catch(ExternalException ex){skip=false;Note.Log("Zwischenablage: "+ex.Message);return;}
            items.Remove(item);items.Insert(0,item);if(before!=IntPtr.Zero){SetForegroundWindow(before);paste.Stop();paste.Start();}
        }
        void Drop(int i){if(i<0||i>=shown.Count)return;var x=shown[i];items.Remove(x);if(x.Picture!=null)x.Picture.Dispose();if(x.Pin)SavePins();Filter();}
        void Pin(int i){if(i<0||i>=shown.Count)return;shown[i].Pin=!shown[i].Pin;SavePins();Filter();}
        void SavePins(){
            if(!live)return;var texts=new List<string>();foreach(var i in items)if(i.Pin&&i.Text!=null)texts.Add(i.Text);
            try{Directory.CreateDirectory(Path.GetDirectoryName(Store));File.WriteAllBytes(Store,Pack(texts));}catch(IOException ex){Note.Log("Anheften: "+ex.Message);}catch(UnauthorizedAccessException ex){Note.Log("Anheften: "+ex.Message);}
        }
        static byte[] Pack(List<string> texts){return System.Security.Cryptography.ProtectedData.Protect(Encoding.UTF8.GetBytes(new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=int.MaxValue}.Serialize(texts)),null,System.Security.Cryptography.DataProtectionScope.CurrentUser);}
        static List<string> Unpack(byte[] data){return new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=int.MaxValue}.Deserialize<List<string>>(Encoding.UTF8.GetString(System.Security.Cryptography.ProtectedData.Unprotect(data,null,System.Security.Cryptography.DataProtectionScope.CurrentUser)));}
        void LoadPins(){try{if(File.Exists(Store))foreach(string t in Unpack(File.ReadAllBytes(Store)))items.Add(new Item{Text=t,Pin=true});}catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.Cryptography.CryptographicException){}catch(ArgumentException){}}
        protected override bool ProcessCmdKey(ref Message m,Keys key){
            if(key==Keys.Escape){Hide();return true;}if(key==Keys.Enter){Use(at);return true;}if(key==Keys.Down||key==Keys.Up){Move(key==Keys.Down?1:-1);return true;}
            if(key==Keys.Delete&&box.SelectionLength==0&&box.SelectionStart==box.TextLength){Drop(at);return true;}return base.ProcessCmdKey(ref m,key);
        }
        int RowAt(Point p){float y=p.Y/zoom;int i=(int)Math.Floor((y-68)/60)+first;return y>=68&&y<68+Rows*60&&i<shown.Count?i:-1;}
        bool Foot(Point p){return p.Y>496*zoom&&p.X>320*zoom;}
        protected override void OnMouseMove(MouseEventArgs e){int i=RowAt(e.Location);Cursor=i>=0||Foot(e.Location)?Cursors.Hand:Cursors.Default;if(i>=0&&i!=at){at=i;Invalidate();}}
        protected override void OnMouseWheel(MouseEventArgs e){Move(-Math.Sign(e.Delta));}
        protected override void OnMouseClick(MouseEventArgs e){int i=RowAt(e.Location);if(i>=0){if(e.Button==MouseButtons.Right)Pin(i);else if(e.Button==MouseButtons.Left)Use(i);}else if(Foot(e.Location)){foreach(var x in items)if(!x.Pin&&x.Picture!=null)x.Picture.Dispose();items.RemoveAll(delegate(Item x){return !x.Pin;});Filter();}}
        protected override void OnPaint(PaintEventArgs e){e.Graphics.ScaleTransform(zoom,zoom);Draw(e.Graphics,shown,first,at);}
        public static void Draw(Graphics g,List<Item> shown,int first,int at){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;using(var back=new SolidBrush(Look.Back))g.FillRectangle(back,0,0,460,530);
            using(var path=Shape.Round(new RectangleF(.8f,.8f,458.4f,528.4f),17))using(var pen=new Pen(Color.FromArgb(110,92,66),1.6f))g.DrawPath(pen,path);
            using(var pen=new Pen(Look.Light,2.2f))g.DrawEllipse(pen,24,23,18,18);Look.Glow(g,39,26,13,Look.Light,.7f);Look.Dot(g,39,26,3.2f,Look.Spark);using(var pen=new Pen(Look.Rest,1))g.DrawLine(pen,20,62,440,62);
            if(shown.Count==0)Look.Text(g,"Hier erscheint, was du kopierst.","Segoe UI",15,Look.Quiet,new RectangleF(30,240,400,30),StringAlignment.Center,false);
            for(int i=first;i<Math.Min(shown.Count,first+Rows);i++){
                var x=shown[i];float y=68+(i-first)*60;bool on=i==at;if(on)using(var path=Shape.Round(new RectangleF(10,y+2,440,56),12))using(var fill=new SolidBrush(Color.FromArgb(28,27,27)))g.FillPath(fill,path);
                if(on||x.Pin)Look.Glow(g,30,y+30,18,Look.Light,.5f);Look.Dot(g,30,y+30,x.Pin?5:on?4.5f:3,x.Pin?Look.Light:on?Look.Spark:Color.FromArgb(94,94,101));float left=54;
                if(x.Picture!=null){float k=Math.Min(76f/x.Picture.Width,46f/x.Picture.Height),w=x.Picture.Width*k,h=x.Picture.Height*k;g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(x.Picture,54+(76-w)/2,y+30-h/2,w,h);left=144;}
                Look.Text(g,Title(x),"Segoe UI",15,on?Look.Ink:Look.Soft,new RectangleF(left,y+7,430-left,26),StringAlignment.Near,false);
                var age=DateTime.Now-x.At;Look.Text(g,(x.Pin?"Angeheftet":age.TotalMinutes<1?"Gerade eben":age.TotalMinutes<60?"Vor "+(int)age.TotalMinutes+" Min.":x.At.ToString("HH:mm")+" Uhr")+(x.Text!=null&&x.Text.Length>60?", "+x.Text.Length.ToString("#,0",CultureInfo.GetCultureInfo("de-DE"))+" Zeichen":""),"Segoe UI",12,Look.Quiet,new RectangleF(left,y+32,430-left,18),StringAlignment.Near,false);
            }
            Look.Text(g,"Enter fügt ein, Entf löscht, Rechtsklick heftet an","Segoe UI",12,Look.Quiet,new RectangleF(20,498,300,22),StringAlignment.Near,false);Look.Text(g,"Alles vergessen","Segoe UI Semibold",12,Look.Light,new RectangleF(320,498,120,22),StringAlignment.Far,false);
        }
        public static bool Test(){
            using(var c=new Clip(false)){
                Func<string,DataObject> text=delegate(string t){var d=new DataObject();d.SetData(DataFormats.UnicodeText,t);return d;};c.Take(text("eins"));c.Take(text("zwei"));c.Take(text("eins"));bool order=c.items.Count==2&&c.items[0].Text=="eins";
                var secret=text("geheim");secret.SetData("ExcludeClipboardContentFromMonitorProcessing",new MemoryStream(new byte[4]));c.Take(secret);var hidden=text("geheim");hidden.SetData("CanIncludeInClipboardHistory",new MemoryStream(new byte[4]));c.Take(hidden);bool safe=c.items.Count==2;
                c.Filter();c.Pin(1);for(int i=0;i<60;i++)c.Take(text("n"+i));bool kept=c.items.Count==Most+1&&c.items.Exists(delegate(Item i){return i.Pin&&i.Text=="zwei";});c.Filter();bool top=c.shown[0].Text=="zwei";
                var back=Unpack(Pack(new List<string>{"ä\r\n\"x\""}));return order&&safe&&kept&&top&&back.Count==1&&back[0]=="ä\r\n\"x\"";
            }
        }
    }

    // Volume of single programs. Several sessions of one program are shown and changed together.
    static class Mixer {
        [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IManager{int A();int B();[PreserveSig] int GetSessionEnumerator(out ISessions list);}
        [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISessions{[PreserveSig] int GetCount(out int count);[PreserveSig] int GetSession(int index,[MarshalAs(UnmanagedType.IUnknown)] out object session);}
        [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IControl{
            [PreserveSig] int GetState(out int state);int A();int B();int C();int D();int E();int F();int G();int H();int I();int J();[PreserveSig] int GetProcessId(out uint id);[PreserveSig] int IsSystemSounds();
        }
        [ComImport,Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ILevel{[PreserveSig] int SetLevel(float level,IntPtr context);[PreserveSig] int GetLevel(out float level);[PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute,IntPtr context);[PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);}
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access,bool inherit,uint id);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder name,ref uint size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        public sealed class App{
            public string Name,File;public float Level;public bool Mute,Active;readonly List<object> parts=new List<object>();internal void Add(object part){parts.Add(part);}
            public void Set(float level,bool mute){Level=level;Mute=mute;foreach(object p in parts){var v=(ILevel)p;v.SetLevel(level,IntPtr.Zero);v.SetMute(mute,IntPtr.Zero);}}
        }
        public static string FileOf(uint id){
            IntPtr p=OpenProcess(0x1000,false,id);if(p==IntPtr.Zero)return "";try{var name=new StringBuilder(1024);uint size=1024;return QueryFullProcessImageName(p,0,name,ref size)?name.ToString():"";}finally{CloseHandle(p);}
        }
        static readonly Dictionary<string,string> names=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        public static string NameOf(string file){string n;if(names.TryGetValue(file,out n))return n;n=Path.GetFileNameWithoutExtension(file);try{string d=FileVersionInfo.GetVersionInfo(file).FileDescription;if(!string.IsNullOrWhiteSpace(d)&&d.Length<40)n=d.Trim();}catch(IOException){}catch(ArgumentException){}return names[file]=n;}
        public static List<App> Read(){
            var list=new List<App>();
            try{
                var manager=Volume.Device(typeof(IManager).GUID) as IManager;ISessions all;int n;if(manager==null||manager.GetSessionEnumerator(out all)!=0||all.GetCount(out n)!=0)return list;
                for(int i=0;i<n;i++){
                    object o;if(all.GetSession(i,out o)!=0)continue;var c=o as IControl;var v=o as ILevel;int state;uint id;if(c==null||v==null||c.GetState(out state)!=0||state==2)continue;c.GetProcessId(out id);
                    bool system=c.IsSystemSounds()==0;string file=system?"system":FileOf(id);if(file.Length==0)continue;float level;bool mute;if(v.GetLevel(out level)!=0||v.GetMute(out mute)!=0)continue;
                    var app=list.Find(delegate(App a){return string.Equals(a.File,file,StringComparison.OrdinalIgnoreCase);});if(app==null)list.Add(app=new App{File=file,Name=system?"Windows-Klänge":NameOf(file),Level=level,Mute=mute});app.Active|=state==1;app.Add(o);
                }
            }catch(COMException){}catch(InvalidCastException){}
            list.Sort(delegate(App a,App b){return string.Compare(a.Name,b.Name,StringComparison.CurrentCultureIgnoreCase);});return list;
        }
        public static App Front(out string name){
            uint id;GetWindowThreadProcessId(GetForegroundWindow(),out id);string file=FileOf(id);name=file.Length>0?NameOf(file):"Dieses Programm";return file.Length==0?null:Read().Find(delegate(App a){return string.Equals(a.File,file,StringComparison.OrdinalIgnoreCase);});
        }
    }
    sealed class MixerWindow : Form {
        List<Mixer.App> apps=new List<Mixer.App>();float all=.5f,zoom;bool mute=false,sample=false;int hover=-1;readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=1000};const int Most=10;
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);int dark=1;DwmSetWindowAttribute(Handle,20,ref dark,4);}
        public MixerWindow(bool sample){
            this.sample=sample;Text="Lautstärke";BackColor=Look.Back;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;KeyPreview=true;StartPosition=FormStartPosition.CenterScreen;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))zoom=Math.Min(g.DpiX/96f*1.15f,Screen.PrimaryScreen.WorkingArea.Height/520f);ClientSize=new Size((int)(960*zoom),(int)(440*zoom));try{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch(ArgumentException){}
            if(sample){all=.64f;foreach(string s in "Browser|0,8|1,Discord|0,45|1,Musik|0,3|1,Spiel|1|0,Windows-Klänge|0,5|0".Replace("0,8","0.8").Replace("0,45","0.45").Replace("0,3","0.3").Replace("0,5","0.5").Split(',')){var p=s.Split('|');apps.Add(new Mixer.App{Name=p[0],Level=float.Parse(p[1],CultureInfo.InvariantCulture),Active=p[2]=="1",Mute=p[0]=="Discord"});}}else{Read();timer.Tick+=delegate{Read();};timer.Start();}
            FormClosed+=delegate{timer.Dispose();};KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Escape)Close();};
        }
        void Read(){if(sample)return;Volume.Read(out all,out mute);apps=Mixer.Read();if(apps.Count>Most)apps.RemoveRange(Most,apps.Count-Most);Invalidate();}
        RectangleF Place(int i){return i==0?new RectangleF(40,70,240,300):new RectangleF(310+(i-1)%5*126,(apps.Count>5?26:120)+(i-1)/5*200,120,190);}
        int At(Point p){for(int i=0;i<=apps.Count;i++)if(Place(i).Contains(p.X/zoom,p.Y/zoom))return i;return -1;}
        protected override void OnMouseMove(MouseEventArgs e){int i=At(e.Location);if(i!=hover){hover=i;Cursor=i>=0?Cursors.Hand:Cursors.Default;Invalidate();}}
        void Change(int i,float level,bool silent){if(sample)return;if(i==0){all=level;mute=silent;Volume.Write(level,silent);}else apps[i-1].Set(level,silent);Invalidate();}
        protected override void OnMouseWheel(MouseEventArgs e){int i=At(e.Location);if(i<0)return;float now=i==0?all:apps[i-1].Level;Change(i,Volume.Step(now,Math.Sign(e.Delta)),false);}
        // A click on the ring sets the level, a click inside switches the sound off and on.
        protected override void OnMouseClick(MouseEventArgs e){
            int i=At(e.Location);if(i<0)return;PointF c;float r;Ring(i,out c,out r);float x=e.X/zoom-c.X,y=e.Y/zoom-c.Y,d=(float)Math.Sqrt(x*x+y*y);bool silent=i==0?mute:apps[i-1].Mute;float now=i==0?all:apps[i-1].Level;
            if(d<r*.72f)Change(i,now,!silent);else if(d<r*1.3f){double a=Math.Atan2(x,-y)/(2*Math.PI);if(a<0)a+=1;Change(i,(float)Math.Round(a*50)/50,false);}
        }
        void Ring(int i,out PointF c,out float r){var p=Place(i);r=i==0?92:46;c=new PointF(p.X+p.Width/2,p.Y+(i==0?112:64));}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.ScaleTransform(zoom,zoom);
            for(int i=0;i<=apps.Count;i++){
                PointF c;float r;Ring(i,out c,out r);var p=Place(i);float level=i==0?all:apps[i-1].Level;bool silent=i==0?mute:apps[i-1].Mute,active=i==0||apps[i-1].Active;Color line=silent?Color.FromArgb(94,94,101):Look.Light;
                using(var rest=new Pen(hover==i?Color.FromArgb(80,80,87):Look.Rest,2))g.DrawEllipse(rest,c.X-r,c.Y-r,2*r,2*r);if(level>.004f)using(var pen=new Pen(line,i==0?5:3.5f){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawArc(pen,c.X-r,c.Y-r,2*r,2*r,-90,Math.Min(359.9f,level*360));
                double a=level*2*Math.PI;float x=c.X+r*(float)Math.Sin(a),y=c.Y-r*(float)Math.Cos(a);if(!silent)Look.Glow(g,x,y,i==0?26:16,Look.Light,active?.65f:.3f);Look.Dot(g,x,y,i==0?7:4.5f,silent?line:Look.Spark);
                Look.Text(g,silent?"Stumm":Math.Round(level*100).ToString(),"Segoe UI Light",silent?(i==0?30:17):i==0?52:27,silent?Look.Soft:Look.Ink,new RectangleF(c.X-r,c.Y-r,2*r,2*r),StringAlignment.Center,false);
                Look.Text(g,i==0?"Alles":apps[i-1].Name,"Segoe UI",i==0?17:13.5f,active?Look.Ink:Look.Quiet,new RectangleF(p.X,c.Y+r+14,p.Width,24),StringAlignment.Center,false);
            }
            if(apps.Count==0)Look.Text(g,"Gerade spielt kein Programm Ton ab.","Segoe UI",16,Look.Quiet,new RectangleF(310,170,620,30),StringAlignment.Center,false);
            Look.Text(g,"Mausrad ändert, Klick in die Mitte schaltet stumm. Strg + Lautstärke-Taste regelt das Programm im Vordergrund.","Segoe UI",13,Look.Quiet,new RectangleF(40,398,880,24),StringAlignment.Center,false);
        }
    }

    // What the disks report about themselves, and bad sectors that Windows has noted in the last 30 days.
    static class Health {
        public static List<string> Read(out int count){
            var bad=new List<string>();count=0;
            using(var s=new ManagementObjectSearcher("root\\Microsoft\\Windows\\Storage","SELECT FriendlyName,HealthStatus FROM MSFT_PhysicalDisk"))foreach(ManagementBaseObject o in s.Get())using(o){count++;int h=Convert.ToInt32(o["HealthStatus"]);if(h==1||h==2)bad.Add(Convert.ToString(o["FriendlyName"]).Trim()+(h==1?": meldet eine Warnung":": meldet einen Defekt"));}
            using(var s=new ManagementObjectSearcher("SELECT Model,Status FROM Win32_DiskDrive"))foreach(ManagementBaseObject o in s.Get())using(o){string name=Convert.ToString(o["Model"]).Trim();if(Convert.ToString(o["Status"])=="Pred Fail"&&!bad.Exists(delegate(string b){return b.StartsWith(name);}))bad.Add(name+": sagt seinen Ausfall voraus");}
            int sectors=0;try{using(var r=new System.Diagnostics.Eventing.Reader.EventLogReader(new System.Diagnostics.Eventing.Reader.EventLogQuery("System",System.Diagnostics.Eventing.Reader.PathType.LogName,"*[System[Provider[@Name='disk'] and (EventID=7 or EventID=52) and TimeCreated[timediff(@SystemTime)<=2592000000]]]")))for(var e=r.ReadEvent();e!=null&&sectors<1000;e=r.ReadEvent())using(e)sectors++;}catch(System.Diagnostics.Eventing.Reader.EventLogException){}
            if(sectors>0)bad.Add("Windows hat "+(sectors==1?"einen Lesefehler":sectors+" Lesefehler")+" in 30 Tagen notiert");return bad;
        }
        public static Note Window(List<string> bad,int count,string error){
            if(error!=null||count==0)return new Note("Unklar","Die Festplatten ließen sich nicht prüfen",new List<string>{error??"Sie geben keine Auskunft über ihren Zustand."},null,null,true);
            if(bad.Count==0)return new Note("Gesund",count==1?"Die Festplatte ist in Ordnung":"Alle "+count+" Festplatten sind in Ordnung",new List<string>{"Eine Sicherung deiner Dateien lohnt sich trotzdem.","Nicht jeder Ausfall kündigt sich an."},null,null,false);
            var lines=new List<string>(bad);lines.Add("Sichere jetzt deine wichtigen Dateien auf ein anderes Laufwerk.");return new Note("Achtung","Eine Festplatte könnte bald ausfallen",lines,"Dateien öffnen",delegate{Process.Start(new ProcessStartInfo("explorer.exe","\""+Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)+"\""){UseShellExecute=false});},true);
        }
        // On its own it speaks only when something is wrong, and the same message at most once a week.
        public static void Check(bool always){
            ThreadPool.QueueUserWorkItem(delegate{
                List<string> bad=null;int count=0;string error=null;try{bad=Read(out count);}catch(Exception ex){error=ex.Message;Note.Log("Festplatten: "+ex.Message);}
                if(!always){if(bad==null||bad.Count==0)return;int today=(int)(DateTime.Today-new DateTime(2020,1,1)).TotalDays;if(today-Desk.Get("DiskTold",0)<7)return;Desk.Set("DiskTold",today);}
                var thread=new Thread(delegate(){Application.Run(Window(bad,count,error));});thread.SetApartmentState(ApartmentState.STA);thread.Start();
            });
        }
    }

    // A small sign at the top of the screen while a program uses the camera or the microphone. Windows itself keeps this list.
    sealed class Eye : Overlay {
        const string Base="Software\\Microsoft\\Windows\\CurrentVersion\\CapabilityAccessManager\\ConsentStore\\";
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        string last="";readonly Stopwatch since=new Stopwatch();bool small=false;
        public Eye(){Text="CrystalOS Kamera und Mikrofon";IntPtr force=Handle;}
        public static List<string> Users(RegistryKey user,string what,DateTime boot,Func<string,bool> runs){
            var list=new List<string>();
            using(var k=user.OpenSubKey(Base+what))if(k!=null)foreach(string name in k.GetSubKeyNames())if(name!="NonPackaged")using(var s=k.OpenSubKey(name))if(Now(s,boot)){string n=name.Split('_')[0];list.Add(n.Substring(n.LastIndexOf('.')+1));}
            using(var k=user.OpenSubKey(Base+what+"\\NonPackaged"))if(k!=null)foreach(string name in k.GetSubKeyNames())using(var s=k.OpenSubKey(name))if(Now(s,boot)){string file=name.Replace('#','\\');if(runs(file))list.Add(Path.GetFileNameWithoutExtension(file));}
            return list;
        }
        // An end of 0 means "still in use". After a crash of the PC such entries stay, so the start must be newer than the start of Windows.
        static bool Now(RegistryKey k,DateTime boot){object a=k.GetValue("LastUsedTimeStart"),b=k.GetValue("LastUsedTimeStop");return a is long&&b is long&&(long)b==0&&(long)a>0&&DateTime.FromFileTimeUtc((long)a)>boot;}
        static bool Runs(string file){try{var all=Process.GetProcessesByName(Path.GetFileNameWithoutExtension(file));foreach(var p in all)p.Dispose();return all.Length>0;}catch(InvalidOperationException){return true;}}
        static DateTime Boot{get{return DateTime.UtcNow.AddMilliseconds(-(double)GetTickCount64());}}
        public static string Words(RegistryKey user){
            var c=Users(user,"webcam",Boot,Runs);var m=Users(user,"microphone",Boot,Runs);string a=c.Count==0?"":"Kamera: "+string.Join(", ",c.ToArray()),b=m.Count==0?"":"Mikrofon: "+string.Join(", ",m.ToArray());return a.Length>0&&b.Length>0?a+"   "+b:a+b;
        }
        public void Check(){
            string now=Words(Registry.CurrentUser);if(now.Length==0){last="";if(Visible)Hide();return;}
            if(now!=last){last=now;small=false;since.Restart();Paint(now,false);}else if(!small&&since.Elapsed.TotalSeconds>6){small=true;Paint(now,true);}else Raise();
        }
        new void Paint(string text,bool dot){var s=Screen.PrimaryScreen.Bounds;if(!Visible)Show();using(var b=Draw(text,dot,s.Height/900f))Put(b,s.X+(s.Width-b.Width)/2,s.Y+(int)(6*s.Height/900f),255);Raise();}
        public static Bitmap Draw(string text,bool dot,float zoom){return Draw(text,dot,zoom,Look.Light);}
        public static Bitmap Draw(string text,bool dot,float zoom,Color light){
            float w=26;if(!dot)using(var t=new Bitmap(1,1))using(var g=Graphics.FromImage(t))using(var f=new Font("Segoe UI",13,GraphicsUnit.Pixel))w=Math.Min(620,g.MeasureString(text,f).Width+50);
            var b=new Bitmap((int)(w*zoom),(int)(26*zoom),PixelFormat.Format32bppPArgb);using(var g=Graphics.FromImage(b)){
                g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.ScaleTransform(zoom,zoom);using(var p=Shape.Round(new RectangleF(.7f,.7f,w-1.4f,24.6f),12.2f))using(var fill=new SolidBrush(Color.FromArgb(240,Look.Back)))using(var pen=new Pen(Color.FromArgb(150,light))){g.FillPath(fill,p);g.DrawPath(pen,p);}
                Look.Glow(g,13,13,12,light,.8f);Look.Dot(g,13,13,4,light==Look.Light?Look.Spark:light);if(!dot)Look.Text(g,text,"Segoe UI",13,Look.Ink,new RectangleF(28,0,w-34,25),StringAlignment.Near,false);
            }
            return b;
        }
        public static bool Test(){
            string path="Software\\CrystalOS-Test-"+Guid.NewGuid().ToString("N");try{using(var user=Registry.CurrentUser.CreateSubKey(path)){
                long now=DateTime.UtcNow.ToFileTimeUtc(),old=DateTime.UtcNow.AddDays(-9).ToFileTimeUtc();DateTime boot=DateTime.UtcNow.AddHours(-1);Action<string,long,long> put=delegate(string n,long a,long b){using(var k=user.CreateSubKey(Base+"webcam\\"+n)){k.SetValue("LastUsedTimeStart",a,RegistryValueKind.QWord);k.SetValue("LastUsedTimeStop",b,RegistryValueKind.QWord);}};
                put("Firma.Videochat_abc",now,0);put("Firma.Fertig_abc",now-9,now);put("Firma.Alt_abc",old,0);put("NonPackaged\\C:#Programme#Besprechung.exe",now,0);put("NonPackaged\\C:#Programme#Beendet.exe",now,0);
                var list=Users(user,"webcam",boot,delegate(string f){return f=="C:\\Programme\\Besprechung.exe";});return list.Count==2&&list[0]=="Videochat"&&list[1]=="Besprechung"&&Users(user,"microphone",boot,Runs).Count==0;
            }}finally{Registry.CurrentUser.DeleteSubKeyTree(path,false);}
        }
    }

    // Ring on the left, a list on the right, up to two actions below: base of the windows for fonts and programs.
    abstract class ListForm : Form {
        protected float Zoom;protected int First=0,Hover=-1;protected const int Rows=12;protected const float High=36;readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=40};protected readonly Stopwatch Clock=Stopwatch.StartNew();
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);int dark=1;DwmSetWindowAttribute(Handle,20,ref dark,4);}
        protected abstract int Count{get;}protected abstract string Centre{get;}protected abstract string Info{get;}protected abstract string Heading{get;}protected virtual bool Busy{get{return false;}}
        protected abstract void DrawRow(Graphics g,int i,RectangleF r,bool lit);protected abstract void Pick(int i,MouseButtons button);protected abstract string Word(int i);protected abstract void Act(int i);
        protected ListForm(string title){
            Text=title;BackColor=Look.Back;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;KeyPreview=true;StartPosition=FormStartPosition.CenterScreen;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))Zoom=Math.Min(g.DpiX/96f*1.15f,Screen.PrimaryScreen.WorkingArea.Height/660f);ClientSize=new Size((int)(960*Zoom),(int)(580*Zoom));try{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch(ArgumentException){}
            timer.Tick+=delegate{Invalidate(new Rectangle(0,0,(int)(340*Zoom),(int)(350*Zoom)));};timer.Start();FormClosed+=delegate{timer.Dispose();};
        }
        RectangleF Place(int id){return id<2?new RectangleF(id==0?372:660,528,id==0?270:260,34):new RectangleF(360,66+(id-100-First)*High,572,High);}
        int At(Point p){float x=p.X/Zoom,y=p.Y/Zoom;for(int i=0;i<2;i++)if(Word(i).Length>0&&Place(i).Contains(x,y))return i;for(int i=First;i<Math.Min(Count,First+Rows);i++)if(Place(100+i).Contains(x,y))return 100+i;return -1;}
        protected override void OnMouseMove(MouseEventArgs e){int id=At(e.Location);if(id!=Hover){Hover=id;Cursor=id>=0?Cursors.Hand:Cursors.Default;Invalidate();}}
        protected override void OnMouseWheel(MouseEventArgs e){First=Math.Max(0,Math.Min(Count-Rows,First-Math.Sign(e.Delta)*3));Hover=-1;Invalidate();}
        protected override void OnMouseClick(MouseEventArgs e){int id=At(e.Location);if(id<0)return;if(id<2){if(e.Button==MouseButtons.Left)Act(id);}else Pick(id-100,e.Button);Hover=-1;Invalidate();}
        protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Escape)Close();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.Clear(Look.Back);g.ScaleTransform(Zoom,Zoom);
            float pulse=.5f+.5f*(float)Math.Sin(Clock.ElapsedMilliseconds%3600/3600.0*2*Math.PI);if(Busy)Look.SparkRing(g,170,200,112,Clock.ElapsedMilliseconds%4200/4200f,.34f,Look.Light,pulse);else Look.SparkRing(g,170,200,112,.12f,1,Look.Light,pulse);
            Look.Text(g,Centre,"Segoe UI Light",Centre.Length>9?27:Centre.Length>7?32:38,Look.Ink,new RectangleF(66,140,208,120),StringAlignment.Center,false);Look.Text(g,Info,"Segoe UI",14,Look.Quiet,new RectangleF(34,362,272,170),StringAlignment.Center,true);
            Look.Text(g,Heading,"Segoe UI Semibold",16,Look.Ink,new RectangleF(372,28,550,26),StringAlignment.Near,false);
            for(int i=First;i<Math.Min(Count,First+Rows);i++)DrawRow(g,i,Place(100+i),Hover==100+i);
            if(Count>Rows){float h=Rows*High,bar=Math.Max(20,h*Rows/Count),y=68+(h-bar)*First/(Count-Rows);using(var pen=new Pen(Color.FromArgb(80,80,87),3){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(pen,942,y,942,y+bar-4);}
            for(int i=0;i<2;i++)Look.Text(g,Word(i),"Segoe UI Semibold",15,Hover==i?Look.Spark:Look.Light,Place(i),StringAlignment.Near,false);
        }
        protected static void Mark(Graphics g,RectangleF r,bool on){if(on)Look.Glow(g,r.X+20,r.Y+r.Height/2,16,Look.Light,.45f);Look.Dot(g,r.X+20,r.Y+r.Height/2,on?4.5f:3,on?Look.Spark:Color.FromArgb(94,94,101));}
    }

    // Replaces the font "Segoe UI" for the whole PC. The four entries of Windows are remembered and come back unchanged.
    static class Fonts {
        const string Nt="SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\",Own="SOFTWARE\\CrystalOS\\Font";static readonly string[] faces={"Segoe UI (TrueType)","Segoe UI Bold (TrueType)","Segoe UI Italic (TrueType)","Segoe UI Bold Italic (TrueType)"};
        static RegistryKey Pc(){return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64);}
        public static string Current(RegistryKey pc){using(var k=pc.OpenSubKey(Own))return k==null?"":Convert.ToString(k.GetValue("Name"));}
        public static string Current(){using(var pc=Pc())return Current(pc);}
        // Only fonts that are installed for all users and have letters with umlauts; the login screen needs them too.
        public static List<string> List(){
            var list=new List<string>();var entries=new List<string>();using(var pc=Pc())using(var k=pc.OpenSubKey(Nt+"Fonts"))if(k!=null)entries.AddRange(k.GetValueNames());
            using(var all=new InstalledFontCollection())using(var b=new Bitmap(1,1))using(var g=Graphics.FromImage(b))foreach(var f in all.Families)using(f){
                string n=f.Name;if(n.StartsWith("Segoe")||!f.IsStyleAvailable(FontStyle.Regular)||!entries.Exists(delegate(string e){return e.StartsWith(n,StringComparison.OrdinalIgnoreCase);}))continue;
                using(var font=new Font(f,12))if(Letters(g,font))list.Add(n);
            }
            return list;
        }
        [DllImport("gdi32.dll",CharSet=CharSet.Unicode)] static extern uint GetGlyphIndices(IntPtr dc,string text,int count,[Out] ushort[] glyphs,uint flags);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr item);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr item);
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] sealed class LogFont{public int A,B,C,D,Weight;public byte Italic,Under,Strike,Set,Out,Clip,Quality,Pitch;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Face="";}
        static bool Letters(Graphics g,Font font){
            var log=new LogFont();font.ToLogFont(log,g);if(log.Set==2)return false; // symbols
            const string text="AZazÄÖÜäöüß0189€";var glyphs=new ushort[text.Length];IntPtr dc=g.GetHdc(),h=font.ToHfont(),old=SelectObject(dc,h);try{if(GetGlyphIndices(dc,text,text.Length,glyphs,1)!=text.Length)return false;}finally{SelectObject(dc,old);DeleteObject(h);g.ReleaseHdc(dc);}
            return Array.IndexOf(glyphs,(ushort)0xFFFF)<0;
        }
        public static void Set(RegistryKey pc,string name){
            using(var fonts=pc.OpenSubKey(Nt+"Fonts",true))using(var other=pc.CreateSubKey(Nt+"FontSubstitutes")){
                if(name.Length>0){
                    if(Current(pc).Length==0)using(var own=pc.CreateSubKey(Own)){foreach(string f in faces){object v=fonts.GetValue(f);if(!(v is string)||((string)v).Length==0)throw new InvalidOperationException("Die Schrift von Windows ist nicht vollständig, es wurde nichts geändert.");own.SetValue(f,v);}object s=other.GetValue("Segoe UI");if(s!=null)own.SetValue("Vorher",s);own.SetValue("Name",name);}
                    else using(var own=pc.CreateSubKey(Own))own.SetValue("Name",name);
                    other.SetValue("Segoe UI",name);foreach(string f in faces)fonts.SetValue(f,"");return;
                }
                using(var own=pc.OpenSubKey(Own)){if(own==null)return;foreach(string f in faces){string v=Convert.ToString(own.GetValue(f));if(v.Length>0)fonts.SetValue(f,v);}object s=own.GetValue("Vorher");if(s!=null)other.SetValue("Segoe UI",s);else other.DeleteValue("Segoe UI",false);}
                pc.DeleteSubKeyTree(Own,false);
            }
        }
        public static int Elevated(string[] args){
            if(args.Length!=2)return 2;string name=args[1]=="-"?"":args[1];if(name.Length>0&&!List().Contains(name))return 3;
            try{using(var pc=Pc())Set(pc,name);return 0;}catch(UnauthorizedAccessException){return 5;}catch(System.Security.SecurityException){return 5;}catch(InvalidOperationException){return 4;}
        }
        public static string Switch(string name){
            try{using(var p=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--font \""+(name.Length==0?"-":name)+"\""){UseShellExecute=true,Verb="runas"})){p.WaitForExit();return p.ExitCode==0?null:"Das ließ sich nicht umstellen (Code "+p.ExitCode+").";}}catch(System.ComponentModel.Win32Exception ex){return ex.Message;}
        }
        public static bool Test(){
            string path="Software\\CrystalOS-Test-"+Guid.NewGuid().ToString("N");try{using(var pc=Registry.CurrentUser.CreateSubKey(path)){
                using(var k=pc.CreateSubKey(Nt+"Fonts")){for(int i=0;i<4;i++)k.SetValue(faces[i],"datei"+i+".ttf");k.SetValue("Segoe UI Light (TrueType)","licht.ttf");}
                Set(pc,"Verdana");Set(pc,"Calibri");bool on;using(var k=pc.OpenSubKey(Nt+"Fonts"))using(var s=pc.OpenSubKey(Nt+"FontSubstitutes"))on=(string)k.GetValue(faces[1])==""&&(string)k.GetValue("Segoe UI Light (TrueType)")=="licht.ttf"&&(string)s.GetValue("Segoe UI")=="Calibri"&&Current(pc)=="Calibri";
                Set(pc,"");using(var k=pc.OpenSubKey(Nt+"Fonts"))using(var s=pc.OpenSubKey(Nt+"FontSubstitutes")){bool off=s.GetValue("Segoe UI")==null&&Current(pc)=="";for(int i=0;i<4;i++)off&=(string)k.GetValue(faces[i])=="datei"+i+".ttf";
                    using(var w=pc.OpenSubKey(Nt+"Fonts",true))w.DeleteValue(faces[2]);bool refused=false;try{Set(pc,"Verdana");}catch(InvalidOperationException){refused=true;}return on&&off&&refused&&(string)k.GetValue(faces[0])=="datei0.ttf";}
            }}finally{Registry.CurrentUser.DeleteSubKeyTree(path,false);}
        }
    }
    sealed class FontWindow : ListForm {
        readonly List<string> list=Fonts.List();string now=Fonts.Current(),pick,error=null;bool changed=false;
        public FontWindow(string sample):base("Schriftart"){pick=sample??(now.Length>0?now:"");list.Insert(0,"");First=Math.Max(0,Math.Min(list.IndexOf(pick)-3,list.Count-Rows));}
        protected override int Count{get{return list.Count;}}protected override string Centre{get{return changed?"Neustart":"Schrift";}}protected override string Heading{get{return "Schriftart für Windows";}}
        protected override string Info{get{return error??(changed?"Gespeichert. Die Schrift erscheint überall, wenn du den PC neu startest.":"Ersetzt „Segoe UI“ in Fenstern, Menüs und Programmen. Neue Windows-Teile wie das Startmenü können ihre Schrift behalten. Symbole ändern sich nicht.");}}
        protected override void DrawRow(Graphics g,int i,RectangleF r,bool lit){
            string n=list[i];bool on=n==pick;Mark(g,r,on);Look.Text(g,n.Length==0?"Segoe UI, wie Windows":n,n.Length==0?"Segoe UI Semilight":n,17,lit?Look.Light:on?Look.Ink:Look.Soft,new RectangleF(410,r.Y,300,r.Height),StringAlignment.Near,false);Look.Text(g,"Größe Übung 123",n.Length==0?"Segoe UI Semilight":n,15,Look.Quiet,new RectangleF(710,r.Y,212,r.Height),StringAlignment.Far,false);
        }
        protected override void Pick(int i,MouseButtons b){pick=list[i];}
        protected override string Word(int i){return i==0?pick!=now?"Übernehmen":"":now.Length>0?"Zurück zu Windows":"";}
        protected override void Act(int i){if(i==1)pick="";error=Fonts.Switch(pick);now=Fonts.Current();if(error==null)changed=true;}
    }
}
