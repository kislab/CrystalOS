using System;
using System.Collections.Generic;
using System.Data;
using System.Data.OleDb;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DarkCrystal {
    // Everything that runs quietly in the background of the desktop. Each part has its own switch in the window "Crystal OS"
    // and starts or stops within a second after it was switched.
    sealed class Helper : ApplicationContext {
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=1000};readonly Stopwatch age=Stopwatch.StartNew();
        Glow glow;IntPtr glowHandle;Strip strip;IntPtr stripHandle;readonly Dictionary<string,Tile> tiles=new Dictionary<string,Tile>();readonly Dictionary<string,IntPtr> handles=new Dictionary<string,IntPtr>();Volume volume;Search search;Shots shots;Clip clip;Eye eye;NetWatch net;CopyBar copy;StartMenu start;SettingsKey settings;SettingsGate gate;Quick quick;TasksKey tasks;UsbSign usb;DateTime disks=DateTime.MinValue;bool driversChecked=false;int failed=0;
        public Helper(){System.Threading.ThreadPool.QueueUserWorkItem(delegate{try{Symbols.Follow();}catch(Exception){}});timer.Tick+=delegate{Look();};timer.Start();Look();}
        static bool On(string name){return Desk.Get(name,1)==1;}
        // One broken part must not take the others with it, and must not be retried forever.
        void Try(Action part){try{part();}catch(Exception ex){if(failed++<20)Note.Log(ex.ToString());}}
        void Look(){
            // Explorer takes the windows on the desktop with it when it restarts.
            Try(delegate{if(glow!=null&&(glow.IsDisposed||!IsWindow(glowHandle))){glow.Dispose();glow=null;}if(glow==null&&Glow.Wanted){glow=new Glow();glow.Show();glowHandle=glow.Handle;}});
            Try(delegate{Parts.Now=Parts.Read();});
            foreach(string name in new[]{"Widget","Music","Drives"}){string key=name;Try(delegate{
                bool wanted=On(key)&&!Strip.Wants(key)&&(key!="Widget"||Parts.Any(false));
                Tile t;tiles.TryGetValue(key,out t);if(t!=null&&(!wanted||t.IsDisposed||!IsWindow(handles[key]))){tiles.Remove(key);t.Dispose();t=null;}
                if(t==null&&wanted){t=key=="Widget"?new Widget():key=="Music"?(Tile)new Music():new Drives();t.Show();handles[key]=t.Handle;tiles[key]=t;}
            });}
            Try(delegate{bool need=Strip.Needed;if(strip!=null&&(!need||strip.IsDisposed||!IsWindow(stripHandle))){strip.Dispose();strip=null;}if(strip==null&&need){strip=new Strip();stripHandle=strip.Handle;strip.Begin();}});
            Try(delegate{if(On("VolumeRing")!=(volume!=null)){if(volume!=null){volume.Dispose();volume=null;}else volume=new Volume();}if(volume!=null)volume.Check();});
            Try(delegate{if(On("Search")!=(search!=null)){if(search!=null){search.Dispose();search=null;}else search=new Search();}if(search!=null)search.Register();});
            Try(delegate{if(On("CopyBar")!=(copy!=null)){if(copy!=null){copy.Dispose();copy=null;}else copy=new CopyBar();}if(copy!=null)copy.Check();});
            Try(delegate{if(On("StartMenu")!=(start!=null)){if(start!=null){start.Dispose();start=null;}else start=new StartMenu(true);}if(start!=null)start.Check();});
            Try(delegate{if(On("Settings")!=(settings!=null)){if(settings!=null){settings.Dispose();settings=null;}else settings=new SettingsKey();}});
            Try(delegate{if(On("Settings")!=(gate!=null)){if(gate!=null){gate.Dispose();gate=null;}else gate=new SettingsGate();}});
            Try(delegate{if(On("Quick")!=(quick!=null)){if(quick!=null){quick.Dispose();quick=null;}else quick=new Quick(true);}if(quick!=null)quick.Check();});
            Try(delegate{if(On("Tasks")!=(tasks!=null)){if(tasks!=null){tasks.Dispose();tasks=null;}else tasks=new TasksKey();}});
            Try(delegate{if(On("ShotNames")!=(shots!=null)){if(shots!=null){shots.Dispose();shots=null;}else shots=new Shots();}if(shots!=null)shots.Check();});
            Try(delegate{if(On("Clip")!=(clip!=null)){if(clip!=null){clip.Dispose();clip=null;}else clip=new Clip(true);}});
            Try(delegate{if(On("CamSign")!=(eye!=null)){if(eye!=null){eye.Dispose();eye=null;}else eye=new Eye();}if(eye!=null)eye.Check();});
            Try(delegate{if(On("NetWatch")!=(net!=null)){if(net!=null){net.Dispose();net=null;}else net=new NetWatch();}if(net!=null)net.Check();});
            Try(delegate{if(On("UsbSign")!=(usb!=null)){if(usb!=null){usb.Dispose();usb=null;}else usb=new UsbSign();}if(usb!=null)usb.Check();});
            if(age.Elapsed.TotalMinutes>6&&(DateTime.Now-disks).TotalHours>12){disks=DateTime.Now;if(On("DiskWatch"))Health.Check(false);}
            // Once after the installation: Windows needs some minutes to fetch missing drivers itself.
            if(!driversChecked&&age.Elapsed.TotalMinutes>4){driversChecked=true;if(Desk.Get("DriversChecked",0)==0)Try(delegate{Desk.Set("DriversChecked",1);Drivers.CheckAndTell(false);});}
        }
    }

    // A window whose picture has its own transparency, never takes the focus and lets clicks through.
    class Overlay : Form {
        [StructLayout(LayoutKind.Sequential)] struct Pt{public int X,Y;}
        [StructLayout(LayoutKind.Sequential)] struct Sz{public int W,H;}
        [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend{public byte Op,Flags,Alpha,Format;}
        [DllImport("user32.dll",SetLastError=true)] static extern bool UpdateLayeredWindow(IntPtr window,IntPtr screen,ref Pt at,ref Sz size,IntPtr source,ref Pt from,int key,ref Blend blend,int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr item);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr item);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int w,int h,uint flags);
        public Overlay(){FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;}
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x80000|0x08000000|0x80|0x20|0x8;return p;}}
        protected override bool ShowWithoutActivation{get{return true;}}
        protected void Put(Bitmap picture,int x,int y,byte alpha){
            IntPtr screen=GetDC(IntPtr.Zero),memory=CreateCompatibleDC(screen),handle=picture.GetHbitmap(Color.FromArgb(0)),old=SelectObject(memory,handle);
            try{var at=new Pt{X=x,Y=y};var from=new Pt();var size=new Sz{W=picture.Width,H=picture.Height};var blend=new Blend{Alpha=alpha,Format=1};UpdateLayeredWindow(Handle,screen,ref at,ref size,memory,ref from,0,ref blend,2);}
            finally{SelectObject(memory,old);DeleteObject(handle);DeleteDC(memory);ReleaseDC(IntPtr.Zero,screen);}
        }
        protected void Raise(){SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x53);}
    }

    // Volume keys show a golden ring instead of the bar of Windows. If a program with administrator rights is in front,
    // or no sound device answers, the keys reach Windows unchanged.
    sealed class Volume : IDisposable {
        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator{}
        [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IEnumerator{int NotImpl();[PreserveSig] int GetDefaultAudioEndpoint(int flow,int role,out IDevice device);}
        [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevice{[PreserveSig] int Activate(ref Guid id,int context,IntPtr parameters,[MarshalAs(UnmanagedType.IUnknown)] out object result);int NotUsed();[PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);}
        [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IVolume{
            int A();int B();int C();int D();[PreserveSig] int SetScalar(float level,IntPtr context);int E();[PreserveSig] int GetScalar(out float level);
            int F();int G();int H();int I();[PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute,IntPtr context);[PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }
        delegate IntPtr Hook(int code,IntPtr message,IntPtr data);
        [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SetWindowsHookEx(int kind,Hook hook,IntPtr module,uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        readonly Hook callback;readonly VolumeRing ring;IntPtr hook;bool usable=false;
        public Volume(){
            ring=new VolumeRing();IntPtr force=ring.Handle;callback=Key;hook=SetWindowsHookEx(13,callback,GetModuleHandle(null),0);
            if(hook==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
        }
        public void Check(){float level;bool mute;usable=Read(out level,out mute);}
        static IVolume Open(){return Device(typeof(IVolume).GUID) as IVolume;}
        public static string DefaultId(bool input){IDevice device;string id;var list=(IEnumerator)new Enumerator();return list.GetDefaultAudioEndpoint(input?1:0,1,out device)==0&&device!=null&&device.GetId(out id)==0?id:"";}
        // One of the interfaces of the current output device, null when there is none.
        public static object Device(Guid id){
            object result;IDevice device;var list=(IEnumerator)new Enumerator();if(list.GetDefaultAudioEndpoint(0,1,out device)!=0||device==null)return null;
            return device.Activate(ref id,23,IntPtr.Zero,out result)==0?result:null;
        }
        public static bool Read(out float level,out bool mute){level=0;mute=false;try{var v=Open();return v!=null&&v.GetScalar(out level)==0&&v.GetMute(out mute)==0;}catch(COMException){return false;}catch(InvalidCastException){return false;}}
        public static void Write(float level,bool mute){try{var v=Open();if(v!=null){v.SetScalar(level,IntPtr.Zero);v.SetMute(mute,IntPtr.Zero);}}catch(COMException){}catch(InvalidCastException){}}
        IntPtr Key(int code,IntPtr message,IntPtr data){
            if(code>=0&&usable){
                int key=Marshal.ReadInt32(data);
                if(key>=0xAD&&key<=0xAF){int m=message.ToInt32();if(m==0x100||m==0x104)ring.BeginInvoke(new Action<int>(KeyHook.Down(0x11)&&Desk.Get("Mixer",1)==1?(Action<int>)ChangeFront:Change),key);return new IntPtr(1);}
            }
            return CallNextHookEx(hook,code,message,data);
        }
        public static float Step(float level,int way){return Math.Max(0,Math.Min(1,(float)Math.Round(level*50+way)/50));}
        void Change(int key){
            try{
                var v=Open();float level;bool mute;if(v==null||v.GetScalar(out level)!=0||v.GetMute(out mute)!=0){usable=false;return;}
                if(key==0xAD)v.SetMute(mute=!mute,IntPtr.Zero);
                else{level=Step(level,key==0xAF?1:-1);v.SetScalar(level,IntPtr.Zero);if(mute&&key==0xAF)v.SetMute(mute=false,IntPtr.Zero);}
                ring.Tell(level,mute);
            }catch(COMException){usable=false;}catch(InvalidCastException){usable=false;}
        }
        // Ctrl + volume key: only the program in front.
        void ChangeFront(int key){
            string name;var app=Mixer.Front(out name);if(app==null){ring.Tell(0,true,name+" ist still");return;}
            if(key==0xAD)app.Set(app.Level,!app.Mute);else app.Set(Step(app.Level,key==0xAF?1:-1),app.Mute&&key!=0xAF);ring.Tell(app.Level,app.Mute,app.Name);
        }
        public void Dispose(){if(hook!=IntPtr.Zero)UnhookWindowsHookEx(hook);hook=IntPtr.Zero;ring.Dispose();}
    }
    sealed class VolumeRing : Overlay {
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=30};readonly Stopwatch since=new Stopwatch();float level,shown;bool mute;string caption=null;const int Stay=1500,Fade=260;
        public VolumeRing(){Text="CrystalOS Lautstärke";timer.Tick+=delegate{Step();};}
        protected override void Dispose(bool disposing){if(disposing)timer.Dispose();base.Dispose(disposing);}
        public void Tell(float value,bool silent){Tell(value,silent,null);}
        public void Tell(float value,bool silent,string name){if(!Visible||name!=caption)shown=value;caption=name;level=value;mute=silent;since.Restart();if(!Visible)Show();Raise();Step();timer.Start();}
        void Step(){
            long t=since.ElapsedMilliseconds;if(t>Stay+Fade){timer.Stop();Hide();return;}
            shown+=(level-shown)*.45f;var s=Screen.PrimaryScreen;int size=(int)(230*s.Bounds.Height/1080f);
            using(var picture=Draw(size,shown,level,mute,caption))Put(picture,s.Bounds.X+(s.Bounds.Width-size)/2,s.WorkingArea.Bottom-size-(int)(36*s.Bounds.Height/1080f),(byte)(t<Stay?255:255*(Stay+Fade-t)/Fade));
        }
        public static Bitmap Draw(int size,float shown,float level,bool mute){return Draw(size,shown,level,mute,null);}
        public static Bitmap Draw(int size,float shown,float level,bool mute,string caption){
            var picture=new Bitmap(size,size,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(picture)){
                g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.ScaleTransform(size/230f,size/230f);
                const float c=115,r=84;using(var back=new SolidBrush(Color.FromArgb(236,Look.Back)))g.FillEllipse(back,c-108,c-108,216,216);
                using(var rest=new Pen(Look.Rest,2))g.DrawEllipse(rest,c-r,c-r,2*r,2*r);
                Color line=mute?Color.FromArgb(94,94,101):Look.Light;
                if(shown>.004f)using(var pen=new Pen(line,5){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawArc(pen,c-r,c-r,2*r,2*r,-90,Math.Min(359.9f,shown*360));
                double a=shown*2*Math.PI;float x=c+r*(float)Math.Sin(a),y=c-r*(float)Math.Cos(a);
                if(!mute)Look.Glow(g,x,y,24,Look.Light,.6f);Look.Dot(g,x,y,mute?5:7,mute?line:Look.Spark);
                Look.Text(g,mute?"Stumm":Math.Round(level*100).ToString(),"Segoe UI Light",mute?32:52,mute?Look.Soft:Look.Ink,new RectangleF(c-r,c-r-6,2*r,2*r),StringAlignment.Center,false);
                if(!mute||caption!=null)Look.Text(g,caption??"Lautstärke","Segoe UI",13,Look.Quiet,new RectangleF(c-r+14,c+30,2*r-28,20),StringAlignment.Center,false);
            }
            return picture;
        }
    }

    // Load and temperatures without additional drivers. What the PC does not report is simply not shown.
    static class Sensors {
        [StructLayout(LayoutKind.Sequential)] struct Memory{public uint Size,Load;public ulong A,B,C,D,E,F,G;}
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory memory);
        [DllImport("nvml.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlInit_v2();
        [DllImport("nvml.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out IntPtr device);
        [DllImport("nvml.dll"),DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int nvmlDeviceGetTemperature(IntPtr device,int sensor,out uint degrees);
        static long lastIdle,lastAll;static int busy=0,graphics=-1;static IntPtr card;
        public static volatile int Heat=-1,CardHeat=-1;
        public static float Cpu(){
            long idle,kernel,user;if(!GetSystemTimes(out idle,out kernel,out user))return 0;long all=kernel+user,i=idle-lastIdle,a=all-lastAll;lastIdle=idle;lastAll=all;
            return a<=0?0:Math.Max(0,Math.Min(1,1-i/(float)a));
        }
        public static int Ram(){var m=new Memory();m.Size=(uint)Marshal.SizeOf(m);return GlobalMemoryStatusEx(ref m)?(int)m.Load:0;}
        // The questions can take a second, so they never run in the thread of the window.
        public static void Refresh(){if(Interlocked.Exchange(ref busy,1)==1)return;ThreadPool.QueueUserWorkItem(delegate{try{Heat=ReadHeat();CardHeat=ReadCard();}finally{Interlocked.Exchange(ref busy,0);}});}
        static int ReadHeat(){
            int best=-1;
            try{using(var list=new ManagementObjectSearcher("root\\CIMV2","SELECT HighPrecisionTemperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation"))foreach(ManagementBaseObject o in list.Get())using(o){int c=(int)Math.Round(Convert.ToDouble(o["HighPrecisionTemperature"])/10-273.15);if(c>5&&c<125)best=Math.Max(best,c);}}
            catch(ManagementException){}catch(COMException){}catch(UnauthorizedAccessException){}
            return best;
        }
        static int ReadCard(){
            try{
                if(graphics<0)graphics=nvmlInit_v2()==0&&nvmlDeviceGetHandleByIndex_v2(0,out card)==0?1:0;
                uint degrees;return graphics==1&&nvmlDeviceGetTemperature(card,0,out degrees)==0?(int)degrees:-1;
            }catch(DllNotFoundException){graphics=0;}catch(EntryPointNotFoundException){graphics=0;}catch(BadImageFormatException){graphics=0;}
            return -1;
        }
    }

    // Every value of the first widget can be switched off on its own; it counts for the desktop and for the taskbar.
    static class Parts {
        public static readonly string[] Keys={"ShowClock","ShowCpu","ShowRam","ShowGpu","ShowDown","ShowUp"},Names={"Uhr","CPU","RAM","GPU","Download","Upload"};
        public static volatile bool[] Now=Read();
        public static bool[] Read(){var on=new bool[6];for(int i=0;i<6;i++)on[i]=Desk.Get(Keys[i],1)==1;return on;}
        public static bool Any(bool bar){var on=Now;return !bar&&on[0]||on[1]||on[2]||on[3]||on[4]||on[5];} // the taskbar has its own clock
        public static float Height(bool[] on){return Math.Max(60,(on[0]?220:0)+(on[1]||on[2]||on[3]?60:0)+(on[4]||on[5]?60:0));}
    }

    // Clock with the seconds as ring, load and temperature on the desktop.
    sealed class Widget : Tile {
        float load=0;int tick=0;
        public Widget():base("Widget"){Sensors.Cpu();Flow.Refresh();Begin();}
        protected override SizeF Design{get{return new SizeF(248,Parts.Height(Parts.Now));}}protected override float Top900{get{return 28;}}
        protected override void Update1(){if(tick++%5==0)Sensors.Refresh();Flow.Refresh();load+=(Sensors.Cpu()-load)*.6f;}
        // The ring is the second hand: empty at the full minute, half at 30.
        public static float Hand(DateTime now){return now.Second/60f;}
        // The same cut that Windows makes for "fill the screen".
        public static Bitmap Cut(string file,Rectangle area){
            try{
                if(!File.Exists(file))return null;var s=Screen.PrimaryScreen.Bounds;
                using(var image=Image.FromFile(file)){
                    float zoom=Math.Max(s.Width/(float)image.Width,s.Height/(float)image.Height);var result=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppPArgb);
                    using(var g=Graphics.FromImage(result)){g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(image,new RectangleF(0,0,area.Width,area.Height),new RectangleF(image.Width/2f+(area.X-s.Width/2f)/zoom,image.Height/2f+(area.Y-s.Height/2f)/zoom,area.Width/zoom,area.Height/zoom),GraphicsUnit.Pixel);}
                    return result;
                }
            }catch(OutOfMemoryException){return null;}catch(IOException){return null;}catch(ArgumentException){return null;}
        }
        protected override void Draw(Graphics g,Bitmap ground){Draw(g,Width,Height,ground,DateTime.Now,load,Sensors.Ram(),Sensors.Heat,Sensors.CardHeat,Flow.Gpu,Flow.Down,Flow.Up,Parts.Now);}
        public static void Draw(Graphics g,int width,int height,Bitmap ground,DateTime now,float load,int ram,int heat,int card,int gpu,double down,double up,bool[] show){
            if(ground!=null)g.DrawImageUnscaled(ground,0,0);else g.Clear(Look.Back);
            g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.ScaleTransform(width/248f,height/Parts.Height(show));float top=0;
            if(show[0]){top=220;const float c=124,cy=112,r=90;using(var back=new SolidBrush(Color.FromArgb(150,Look.Back)))g.FillEllipse(back,c-r,cy-r,2*r,2*r);
            using(var rest=new Pen(Color.FromArgb(70,70,76),1.5f))g.DrawEllipse(rest,c-r,cy-r,2*r,2*r);
            float hand=Hand(now);if(hand>0)using(var pen=new Pen(Look.Light,3.5f){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawArc(pen,c-r,cy-r,2*r,2*r,-90,hand*360);
            double a=hand*2*Math.PI;float x=c+r*(float)Math.Sin(a),y=cy-r*(float)Math.Cos(a);Look.Glow(g,x,y,20,Look.Light,.6f);Look.Dot(g,x,y,5,Look.Spark);
            var german=CultureInfo.GetCultureInfo("de-DE");
            Look.Text(g,now.ToString("HH:mm"),"Segoe UI Light",48,Look.Ink,new RectangleF(c-r,cy-44,2*r,64),StringAlignment.Center,false);
            Look.Text(g,now.ToString("ddd, d. MMM",german),"Segoe UI",14,Look.Soft,new RectangleF(c-r,cy+22,2*r,22),StringAlignment.Center,false);}
            var parts=new List<string[]>();if(show[1])parts.Add(new[]{heat>=0?"CPU · "+heat+"°":"CPU",Math.Round(load*100)+" %"});if(show[2])parts.Add(new[]{"RAM",ram+" %"});if(show[3]&&(gpu>=0||card>=0))parts.Add(new[]{gpu>=0&&card>=0?"GPU · "+card+"°":"GPU",gpu>=0?gpu+" %":card+"°"});
            if(show[1]||show[2]||show[3]){
                using(var back=new SolidBrush(Color.FromArgb(120,Look.Back)))using(var path=Shape.Round(new RectangleF(4,top,240,54),16))g.FillPath(back,path);
                if(parts.Count==0)parts.Add(new[]{"GPU","–"});float w=232f/parts.Count;for(int i=0;i<parts.Count;i++){Look.Text(g,parts[i][1],"Segoe UI Semibold",16,Look.Ink,new RectangleF(8+i*w,top+5,w,24),StringAlignment.Center,false);Look.Text(g,parts[i][0],"Segoe UI",11,Look.Quiet,new RectangleF(8+i*w,top+28,w,18),StringAlignment.Center,false);}
                top+=60;
            }
            if(!show[4]&&!show[5])return;
            // What the internet connection transfers at this moment.
            using(var back=new SolidBrush(Color.FromArgb(120,Look.Back)))using(var path=Shape.Round(new RectangleF(4,top,240,54),16))g.FillPath(back,path);
            string[] name={"Download","Upload"};double[] value={down,up};
            float cell=show[4]&&show[5]?116:232,x0=8;
            for(int i=0;i<2;i++){
                if(!show[4+i])continue;
                Look.Text(g,Flow.Text(value[i]),"Segoe UI Semibold",16,value[i]<0?Look.Quiet:Look.Ink,new RectangleF(x0,top+5,cell,24),StringAlignment.Center,false);
                Look.Text(g,name[i],"Segoe UI",11,Look.Quiet,new RectangleF(x0+8,top+28,cell-16,18),StringAlignment.Center,false);
                float ax=x0+cell/2-(i==0?36:29),ay=top+37,s=i==0?1:-1;using(var pen=new Pen(value[i]>=1024?Look.Light:Look.Quiet,1.6f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){g.DrawLine(pen,ax,ay-4*s,ax,ay+4*s);g.DrawLines(pen,new[]{new PointF(ax-3,ay+1*s),new PointF(ax,ay+4*s),new PointF(ax+3,ay+1*s)});}
                x0+=cell;
            }
        }
    }
    static class Shape {
        public static GraphicsPath Round(RectangleF r,float radius){float d=radius*2;var p=new GraphicsPath();p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;}
    }

    // Alt + space bar: programs, settings, own files, small sums and, as the last entry, the internet.
    sealed class Search : Form {
        public sealed class Hit{public string Name,Kind,Target;public int Score;}
        [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr window,int id,uint modifier,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window,int id);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        readonly TextBox box=new TextBox();List<Hit> hits=new List<Hit>();volatile List<Hit> apps=new List<Hit>();List<Hit> files=new List<Hit>();volatile List<Hit> recent=new List<Hit>();string sure="";DateTime asked;int fetching=0;
        int at=0,round=0;bool registered=false;float zoom;readonly System.Windows.Forms.Timer wait=new System.Windows.Forms.Timer{Interval=220};DateTime read=DateTime.MinValue;int reading=0;const int Rows=8;
        static readonly string[] pages=("Bildschirm|ms-settings:display|Sound und Lautstärke|ms-settings:sound|Benachrichtigungen|ms-settings:notifications|Energie und Akku|ms-settings:powersleep|Speicher|ms-settings:storagesense|Bluetooth und Geräte|ms-settings:bluetooth|Drucker|ms-settings:printers|Maus|ms-settings:mousetouchpad|WLAN|ms-settings:network-wifi|Netzwerk und Internet|ms-settings:network|VPN|ms-settings:network-vpn|Hintergrund|ms-settings:personalization-background|Farben|ms-settings:colors|Sperrbildschirm|ms-settings:lockscreen|Installierte Apps deinstallieren|ms-settings:appsfeatures|Standard-Apps|ms-settings:defaultapps|Autostart|ms-settings:startupapps|Konto|ms-settings:yourinfo|Anmeldung und Passwort|ms-settings:signinoptions|Datum und Uhrzeit|ms-settings:dateandtime|Sprache und Tastatur|ms-settings:regionlanguage|Spielmodus|ms-settings:gaming-gamemode|Datenschutz|ms-settings:privacy|Windows Update|ms-settings:windowsupdate|Info über diesen PC|ms-settings:about|Geräte-Manager|devmgmt.msc|Task-Manager|taskmgr.exe").Split('|');
        public Search(){
            Text="CrystalOS Suche";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;BackColor=Look.Back;TopMost=true;KeyPreview=true;
            zoom=Screen.PrimaryScreen.Bounds.Height/900f;box.BorderStyle=BorderStyle.None;box.BackColor=Look.Back;box.ForeColor=Look.Ink;box.Font=new Font("Segoe UI Light",25*zoom,GraphicsUnit.Pixel);box.MaxLength=120;Controls.Add(box);
            box.TextChanged+=delegate{files=new List<Hit>();Find();wait.Stop();wait.Start();};wait.Tick+=delegate{wait.Stop();FindFiles();};
            Deactivate+=delegate{Hide();};IntPtr force=Handle;ReadApps();
            Rates.Loaded=delegate{try{BeginInvoke(new Action(delegate{if(Visible)Find();}));}catch(InvalidOperationException){}};
        }
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x80;p.ClassStyle|=0x20000;return p;}}
        protected override void Dispose(bool disposing){if(disposing){Rates.Loaded=null;if(registered)UnregisterHotKey(Handle,1);wait.Dispose();}base.Dispose(disposing);}
        public void Register(){if(registered)return;registered=RegisterHotKey(Handle,1,0x4001,0x20);int blocked=registered?0:1;if(Desk.Get("SearchBlocked",0)!=blocked)Desk.Set("SearchBlocked",blocked);}
        protected override void WndProc(ref Message m){if(m.Msg==0x312){if(Visible)Hide();else Open();}base.WndProc(ref m);}
        void Open(){
            if((DateTime.Now-read).TotalMinutes>5)ReadApps();
            ReadRecent();zoom=Screen.PrimaryScreen.Bounds.Height/900f;box.Text="";Find();Arrange();Show();SetForegroundWindow(Handle);Activate();box.Focus();
        }
        void Arrange(){
            var s=Screen.PrimaryScreen.Bounds;int w=(int)(640*zoom),h=(int)((hits.Count>0?84+hits.Count*46:72)*zoom);Bounds=new Rectangle(s.X+(s.Width-w)/2,s.Y+(int)(s.Height*.22f),w,h);
            box.SetBounds((int)(64*zoom),(int)(19*zoom),w-(int)(90*zoom),(int)(36*zoom));using(var path=Shape.Round(new RectangleF(0,0,w,h),18*zoom))Region=new Region(path);
        }
        // All programs of the start menu, from the shell folder that lists them for Windows itself.
        void ReadApps(){
            if(Interlocked.Exchange(ref reading,1)==1)return;read=DateTime.Now;
            var thread=new Thread(delegate(){try{var list=ListApps();if(list.Count>0)apps=list;}catch(Exception ex){Note.Log("Suche: "+ex.Message);}finally{Interlocked.Exchange(ref reading,0);}});
            thread.SetApartmentState(ApartmentState.STA);thread.IsBackground=true;thread.Start();
        }
        // Before anything is typed, the search shows what was opened last.
        void ReadRecent(){
            if(Interlocked.Exchange(ref fetching,1)==1)return;
            var thread=new Thread(delegate(){try{recent=Recent.Read(Environment.GetFolderPath(Environment.SpecialFolder.Recent),6);BeginInvoke(new Action(delegate{if(Visible&&box.TextLength==0)Find();}));}catch(InvalidOperationException){}catch(Exception ex){Note.Log("Letzte Dateien: "+ex.Message);}finally{Interlocked.Exchange(ref fetching,0);}});
            thread.SetApartmentState(ApartmentState.STA);thread.IsBackground=true;thread.Start();
        }
        static object Do(object o,string name,BindingFlags kind,params object[] values){return o.GetType().InvokeMember(name,kind,null,o,values);}
        public static List<Hit> ListApps(){
            var list=new List<Hit>();object shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            object folder=Do(shell,"NameSpace",BindingFlags.InvokeMethod,"shell:AppsFolder");object items=Do(folder,"Items",BindingFlags.InvokeMethod);int n=(int)Do(items,"Count",BindingFlags.GetProperty);
            for(int i=0;i<n;i++){object item=Do(items,"Item",BindingFlags.InvokeMethod,i);string name=(string)Do(item,"Name",BindingFlags.GetProperty),path=(string)Do(item,"Path",BindingFlags.GetProperty);if(name.Length>0&&path.Length>0)list.Add(new Hit{Name=name,Kind="Programm",Target=path});}
            return list;
        }
        public static int Rate(string name,string text){
            int i=name.IndexOf(text,StringComparison.CurrentCultureIgnoreCase);if(i<0)return 0;if(name.Length==text.Length)return 100;if(i==0)return 80;return char.IsLetterOrDigit(name[i-1])?30:60;
        }
        // Only digits and signs get this far, so nothing else can be evaluated.
        public static string Sum(string text){
            if(!Regex.IsMatch(text,@"^[\d\s.,+\-*/x:()]+$")||!Regex.IsMatch(text,@"\d\s*[+\-*/x:]\s*[\d(\-]"))return null;
            string t=text.Replace(" ","").Replace('x','*').Replace(':','/');if(t.IndexOf(',')>=0)t=t.Replace(".","").Replace(',','.');t=Regex.Replace(t,@"(?<![\d.])(\d+)(?![\d.])","$1.0");
            try{using(var table=new DataTable{Locale=CultureInfo.InvariantCulture}){double v=Convert.ToDouble(table.Compute(t,null),CultureInfo.InvariantCulture);return double.IsNaN(v)||double.IsInfinity(v)?null:Math.Round(v,10).ToString("#,0.##########",CultureInfo.GetCultureInfo("de-DE"));}}
            catch(Exception){return null;}
        }
        public static List<Hit> Collect(string text,List<Hit> apps,List<Hit> files){
            var list=new List<Hit>();text=text.Trim();if(text.Length==0)return list;
            string sum=Sum(text);if(sum!=null)list.Add(new Hit{Name="= "+sum,Kind="Eingabe kopiert es",Target="copy:"+sum,Score=200});Hit unit=sum==null?Units.Answer(text):null;if(unit!=null)list.Add(unit);list.AddRange(DarkCrystal.Ask.All(text,DateTime.Now));
            foreach(Hit app in apps){int s=Rate(app.Name,text);if(s>0)list.Add(new Hit{Name=app.Name,Kind=app.Kind,Target=app.Target,Score=s+5});}
            for(int i=0;i<pages.Length;i+=2){int s=Rate(pages[i],text);if(s>0)list.Add(new Hit{Name=pages[i],Kind="Einstellung",Target=pages[i+1],Score=s});}
            foreach(Hit file in files)list.Add(new Hit{Name=file.Name,Kind=file.Kind,Target=file.Target,Score=Math.Max(1,Rate(file.Name,text)-25)});
            list.Sort(delegate(Hit a,Hit b){int c=b.Score.CompareTo(a.Score);if(c==0)c=a.Name.Length.CompareTo(b.Name.Length);return c!=0?c:string.Compare(a.Name,b.Name,StringComparison.CurrentCulture);});
            if(list.Count>Rows-1)list.RemoveRange(Rows-1,list.Count-Rows+1);
            if(sum==null)list.Add(new Hit{Name="Im Internet suchen: "+text,Kind="Browser",Target="https://www.google.com/search?q="+Uri.EscapeDataString(text)});
            return list;
        }
        // Without a text nothing is marked, so a stray Enter opens nothing.
        void Find(){bool none=box.Text.Trim().Length==0;hits=none?new List<Hit>(recent):Collect(box.Text,apps,files);at=none?-1:0;sure="";Arrange();Invalidate();}
        // Uses the index of Windows; nothing is searched on the disk itself.
        void FindFiles(){
            string text=box.Text.Trim();int mine=++round;if(text.Length<2)return;
            ThreadPool.QueueUserWorkItem(delegate{
                var found=ReadIndex(text);
                try{BeginInvoke(new Action(delegate{if(mine!=round||!Visible||found.Count==0)return;files=found;string keep=at>=0&&at<hits.Count?hits[at].Target:"",was=sure;Find();at=Math.Max(0,hits.FindIndex(delegate(Hit h){return h.Target==keep;}));if(was.Length>0&&keep==was&&hits[at].Target==was){sure=was;hits[at].Name=Commands.Question(was);}Invalidate();}));}catch(InvalidOperationException){}
            });
        }
        public static List<Hit> ReadIndex(string text){
            var list=new List<Hit>();string safe=Regex.Replace(text,@"[%_\[\]""*?]","").Replace("'","''").Trim();if(safe.Length<2)return list;
            try{
                using(var c=new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';")){
                    c.Open();string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).Replace('\\','/').Replace("'","''");
                    using(var q=new OleDbCommand("SELECT TOP 6 System.ItemNameDisplay, System.ItemPathDisplay, System.ItemType FROM SYSTEMINDEX WHERE SCOPE='file:"+home+"' AND System.FileName LIKE '%"+safe+"%' ORDER BY System.DateModified DESC",c)){q.CommandTimeout=4;using(var r=q.ExecuteReader())while(r.Read())list.Add(new Hit{Name=Convert.ToString(r[0]),Target=Convert.ToString(r[1]),Kind=Convert.ToString(r[2])=="Directory"?"Ordner":"Datei"});}
                }
            }catch(OleDbException){}catch(InvalidOperationException){}
            return list;
        }
        void Run(int index){
            if(index<0||index>=hits.Count||hits[index].Target.Length==0)return;Hit hit=hits[index];
            if(hit.Target.StartsWith("say:")){Talk.Start(hit.Target.Substring(4),delegate{try{BeginInvoke(new Action(delegate{if(Visible)Find();}));}catch(InvalidOperationException){}});Find();return;}
            string question=hit.Target.StartsWith("cmd:")?Commands.Question(hit.Target):null;if(question!=null&&sure!=hit.Target){sure=hit.Target;asked=DateTime.Now;hit.Name=question;Invalidate();return;}if(question!=null&&(DateTime.Now-asked).TotalMilliseconds<600)return; // a double click is not a second answer
            Hide();
            try{
                if((hit.Kind=="Programm"||hit.Kind=="Einstellung")&&Settings.Take(hit.Target))return;if(hit.Target.StartsWith("cmd:"))Commands.Run(hit.Target,Handle);
                else if(hit.Target.StartsWith("copy:"))Clipboard.SetText(hit.Target.Substring(5));
                else if(hit.Kind=="Programm")Process.Start(new ProcessStartInfo("explorer.exe","\"shell:AppsFolder\\"+hit.Target+"\""){UseShellExecute=false});
                else Process.Start(new ProcessStartInfo(hit.Target){UseShellExecute=true});
            }catch(Exception ex){Note.Log("Suche öffnet nicht: "+ex.Message);}
        }
        protected override bool ProcessCmdKey(ref Message m,Keys key){
            if(key==Keys.Escape){Hide();return true;}if(key==Keys.Enter){if((m.LParam.ToInt64()>>30&1)==0)Run(at);return true;} // a key held down counts once
            if(key==Keys.Down||key==Keys.Up){if(hits.Count>0)at=at<0?(key==Keys.Down?0:hits.Count-1):(at+(key==Keys.Down?1:hits.Count-1))%hits.Count;Invalidate();return true;}
            return base.ProcessCmdKey(ref m,key);
        }
        int RowAt(int y){int i=(int)Math.Floor((y/zoom-74)/46);return i>=0&&i<hits.Count?i:-1;}
        protected override void OnMouseMove(MouseEventArgs e){int i=RowAt(e.Y);Cursor=i>=0?Cursors.Hand:Cursors.Default;if(i>=0&&i!=at){at=i;Invalidate();}}
        protected override void OnMouseClick(MouseEventArgs e){if(e.Button==MouseButtons.Left)Run(RowAt(e.Y));}
        protected override void OnPaint(PaintEventArgs e){Draw(e.Graphics,Width/zoom,Height/zoom,zoom,hits,at,box.TextLength==0&&!box.Focused?"":null);}
        public static void Draw(Graphics g,float w,float h,float zoom,List<Hit> hits,int at,string typed){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.Clear(Look.Back);g.ScaleTransform(zoom,zoom);
            using(var path=Shape.Round(new RectangleF(.8f,.8f,w-1.6f,h-1.6f),17))using(var pen=new Pen(Color.FromArgb(110,92,66),1.6f))g.DrawPath(pen,path);
            using(var pen=new Pen(Look.Light,2.4f))g.DrawEllipse(pen,26,26,20,20);Look.Glow(g,42.5f,29,14,Look.Light,.7f);Look.Dot(g,42.5f,29,3.4f,Look.Spark);
            if(!string.IsNullOrEmpty(typed))Look.Text(g,typed,"Segoe UI Light",25,Look.Ink,new RectangleF(66,17,w-90,38),StringAlignment.Near,false);
            if(hits.Count>0)using(var pen=new Pen(Look.Rest,1))g.DrawLine(pen,24,70,w-24,70);
            for(int i=0;i<hits.Count;i++){
                float y=74+i*46;bool on=i==at;if(on)using(var path=Shape.Round(new RectangleF(12,y+2,w-24,42),12))using(var fill=new SolidBrush(Color.FromArgb(28,27,27)))g.FillPath(fill,path);
                if(on)Look.Glow(g,36,y+23,20,Look.Light,.6f);Look.Dot(g,36,y+23,on?4.5f:3,on?Look.Spark:Color.FromArgb(94,94,101));
                Look.Text(g,hits[i].Name,on?"Segoe UI Semibold":"Segoe UI",17,on?Look.Ink:Look.Soft,new RectangleF(66,y,w-220,46),StringAlignment.Near,false);
                Look.Text(g,hits[i].Kind,"Segoe UI",13,Look.Quiet,new RectangleF(w-150,y,122,46),StringAlignment.Far,false);
            }
        }
    }

    // Win + Print saves "Screenshot (7).png". The date says more: "Screenshot 2026-12-26 154210.png".
    sealed class Shots : IDisposable {
        static readonly Guid id=new Guid("B7BEDE81-DF94-4682-A7D8-57A52620B86F");
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr path);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SHSetKnownFolderPath(ref Guid id,uint flags,IntPtr token,string path);
        static readonly Regex plain=new Regex(@"^(Screenshot|Bildschirmfoto) ?\(\d+\)\.(png|jpg)$",RegexOptions.IgnoreCase);FileSystemWatcher watcher;string folder="";
        public static string Folder{get{IntPtr p;Guid g=id;if(SHGetKnownFolderPath(ref g,0x4000,IntPtr.Zero,out p)!=0)return "";try{return Marshal.PtrToStringUni(p);}finally{Marshal.FreeCoTaskMem(p);}}}
        // Used once by Set-Extras.ps1. An own folder that the user has chosen before is kept.
        public static int Move(){
            string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),target=Path.Combine(home,"Screenshots"),normal=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"Screenshots");
            string now=Folder;if(now.Length>0&&!string.Equals(now,normal,StringComparison.OrdinalIgnoreCase))return 0;Directory.CreateDirectory(target);Guid g=id;return SHSetKnownFolderPath(ref g,0,IntPtr.Zero,target);
        }
        public void Check(){
            string now=Folder;if(now==folder&&watcher!=null||now.Length==0||!Directory.Exists(now))return;folder=now;Start(now);
        }
        public void Start(string path){
            if(watcher!=null)watcher.Dispose();watcher=new FileSystemWatcher(path){NotifyFilter=NotifyFilters.FileName};
            watcher.Created+=delegate(object s,FileSystemEventArgs e){Handle(e.FullPath);};watcher.Renamed+=delegate(object s,RenamedEventArgs e){Handle(e.FullPath);};watcher.EnableRaisingEvents=true;
        }
        static void Handle(string file){if(plain.IsMatch(Path.GetFileName(file)))ThreadPool.QueueUserWorkItem(delegate{Name(file);});}
        public static void Name(string file){
            for(int i=0;i<40;i++){
                try{
                    using(File.Open(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){} // Windows has finished writing
                    string stem="Screenshot "+File.GetCreationTime(file).ToString("yyyy-MM-dd HHmmss"),end=Path.GetExtension(file),target=Path.Combine(Path.GetDirectoryName(file),stem+end);
                    for(int n=2;File.Exists(target);n++)target=Path.Combine(Path.GetDirectoryName(file),stem+" "+n+end);
                    File.Move(file,target);return;
                }catch(FileNotFoundException){return;}catch(IOException){Thread.Sleep(150);}catch(UnauthorizedAccessException){Thread.Sleep(150);}
            }
        }
        public void Dispose(){if(watcher!=null)watcher.Dispose();}
    }

    // Devices that Windows reports as not working.
    static class Drivers {
        public static List<string> Read(){
            var list=new List<string>();
            using(var search=new ManagementObjectSearcher("SELECT Name,PNPClass,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode<>0"))foreach(ManagementBaseObject o in search.Get())using(o){
                int code=Convert.ToInt32(o["ConfigManagerErrorCode"]);if(code==22||code==24||code==45)continue; // switched off or unplugged on purpose
                string name=Convert.ToString(o["Name"]);if(name.Length==0)name="Unbekanntes Gerät";list.Add(name+": "+Word(code));
            }
            list.Sort(StringComparer.CurrentCulture);return list;
        }
        static string Word(int code){return code==28||code==1?"kein Treiber":code==14?"braucht einen Neustart":code==10?"startet nicht":code==43?"meldet einen Fehler":"Treiberfehler "+code;}
        public static void CheckAndTell(bool always){
            ThreadPool.QueueUserWorkItem(delegate{
                List<string> list=null;string error=null;try{list=Read();}catch(Exception ex){error=ex.Message;Note.Log("Treiber: "+ex.Message);}
                if(list==null&&!always||list!=null&&list.Count==0&&!always)return;
                var thread=new Thread(delegate(){Application.Run(Window(list,error));});thread.SetApartmentState(ApartmentState.STA);thread.Start();
            });
        }
        public static Note Window(List<string> list,string error){
            if(list==null)return new Note("Unklar","Die Treiber ließen sich nicht prüfen",new List<string>{error},null,null,true);
            if(list.Count==0)return new Note("Alles gut","Alle Geräte haben einen Treiber",new List<string>{"Windows meldet kein Gerät mit Problemen."},null,null,false);
            return new Note(list.Count.ToString(),list.Count==1?"Ein Gerät braucht einen Treiber":"Diese Geräte brauchen einen Treiber",list,"Treiber suchen",delegate{Settings.Open("ms-settings:windowsupdate-optionalupdates");},true);
        }
    }

    // "PC auffrischen": temporary files older than a day, crash dumps and the recycle bin. Nothing else.
    static class Freshen {
        [StructLayout(LayoutKind.Sequential)] struct Bin{public int Size;public long Bytes,Items;}
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SHQueryRecycleBin(string root,ref Bin bin);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr window,string root,uint flags);
        public static List<string> Folders(){
            var list=new List<string>();string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),temp=Path.Combine(local,"Temp"),dumps=Path.Combine(local,"CrashDumps");
            if(local.Length>3){if(Directory.Exists(temp))list.Add(temp);if(Directory.Exists(dumps))list.Add(dumps);}return list;
        }
        // Counts or deletes files that nobody has touched for a day. Links are never followed, files in use stay.
        public static void Sweep(string folder,DateTime before,bool delete,ref long bytes,ref int count){
            FileSystemInfo[] entries;try{entries=new DirectoryInfo(folder).GetFileSystemInfos();}catch(IOException){return;}catch(UnauthorizedAccessException){return;}
            foreach(var entry in entries){
                if((entry.Attributes&FileAttributes.ReparsePoint)!=0)continue;var dir=entry as DirectoryInfo;
                try{
                    if(dir!=null){Sweep(dir.FullName,before,delete,ref bytes,ref count);if(delete&&dir.CreationTime<before&&dir.GetFileSystemInfos().Length==0)dir.Delete();}
                    else if(entry.LastWriteTime<before&&entry.CreationTime<before){long size=((FileInfo)entry).Length;if(delete){if((entry.Attributes&FileAttributes.ReadOnly)!=0)entry.Attributes=FileAttributes.Normal;entry.Delete();}bytes+=size;count++;}
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
        static string Size(long b){var c=CultureInfo.GetCultureInfo("de-DE");return b>=1L<<30?(b/1073741824.0).ToString("0.0",c)+" GB":b>=1<<20?(b/1048576.0).ToString("0",c)+" MB":(b/1024.0).ToString("0",c)+" KB";}
        public static string Plain(long b){return Size(b);}
        public static void EmptyBin(){SHEmptyRecycleBin(IntPtr.Zero,null,7);}
        public static void Ask(Form owner){
            long bytes=0;int count=0;DateTime day=DateTime.Now.AddDays(-1);foreach(string f in Folders())Sweep(f,day,false,ref bytes,ref count);
            var bin=new Bin();bin.Size=Marshal.SizeOf(bin);SHQueryRecycleBin(null,ref bin);
            if(count==0&&bin.Items==0){new Note("Sauber","Hier gibt es nichts aufzuräumen",new List<string>{"Der Zwischenspeicher und der Papierkorb sind leer."},null,null,false).ShowDialog(owner);return;}
            var note=new Note(Size(bytes+bin.Bytes),"So viel Platz kann frei werden",new List<string>{"Zwischenspeicher: "+Size(bytes)+", älter als ein Tag","Papierkorb: "+(bin.Items==1?"1 Eintrag, ":bin.Items+" Einträge, ")+Size(bin.Bytes),"Das wird endgültig gelöscht."},"Aufräumen",null,false);
            if(note.ShowDialog(owner)!=DialogResult.OK)return;
            owner.Cursor=Cursors.WaitCursor;long freed=0;int gone=0;foreach(string f in Folders())Sweep(f,day,true,ref freed,ref gone);
            int code=bin.Items>0?SHEmptyRecycleBin(owner.Handle,null,7):0;if(code==0)freed+=bin.Bytes;owner.Cursor=Cursors.Default;
            new Note("Fertig",Size(freed)+" sind wieder frei",new List<string>{code==0?"Dateien, die gerade benutzt werden, sind geblieben.":"Der Papierkorb ließ sich nicht leeren."},null,null,code!=0).ShowDialog(owner);
        }
    }

    // Small message window: ring, heading, a few lines and at most one action.
    sealed class Note : Form {
        readonly string centre,heading;readonly List<string> lines;readonly bool warn;float zoom;readonly Action action;readonly Button go=new Button(),close=new Button();
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);int dark=1;DwmSetWindowAttribute(Handle,20,ref dark,4);}
        public static void Log(string text){try{string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CrystalOS");Directory.CreateDirectory(folder);File.AppendAllText(Path.Combine(folder,"Hinweise.log"),DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ")+text+Environment.NewLine,Encoding.UTF8);}catch(IOException){}catch(UnauthorizedAccessException){}}
        public Note(string centre,string heading,List<string> lines,string actionText,Action action,bool warn){
            this.centre=centre;this.heading=heading;this.lines=lines;this.warn=warn;this.action=action;Text="Crystal OS";BackColor=Look.Back;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=MinimizeBox=false;StartPosition=FormStartPosition.CenterScreen;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))zoom=g.DpiX/96f*1.15f;ClientSize=new Size((int)(560*zoom),(int)((228+Shown*24+80)*zoom));try{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch(ArgumentException){}
            Set(close,actionText==null?"Schließen":"Später",actionText==null,DialogResult.Cancel,actionText==null?410:286);CancelButton=close;
            if(actionText!=null){Set(go,actionText,true,DialogResult.OK,410);AcceptButton=go;go.Click+=delegate{if(this.action!=null)this.action();Close();};}
            close.Click+=delegate{Close();};
        }
        new int Shown{get{return Math.Min(8,lines.Count);}}
        void Set(Button b,string text,bool main,DialogResult result,int x){b.Text=text;b.DialogResult=result;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=main?0:1;b.FlatAppearance.BorderColor=Color.FromArgb(70,70,76);b.BackColor=main?Look.Light:Look.Back;b.ForeColor=main?Look.Back:Look.Soft;b.Font=new Font("Segoe UI Semibold",14*zoom,GraphicsUnit.Pixel);b.Cursor=Cursors.Hand;b.SetBounds((int)(x*zoom),ClientSize.Height-(int)(58*zoom),(int)((x==286?112:126)*zoom),(int)(36*zoom));Controls.Add(b);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.ScaleTransform(zoom,zoom);
            Look.SparkRing(g,280,92,62,.12f,1,warn?Look.Danger:Look.Light,0);Look.Text(g,centre,"Segoe UI Light",centre.Length>7?21:centre.Length>3?25:44,Look.Ink,new RectangleF(218,28,124,124),StringAlignment.Center,false);
            Look.Text(g,heading,"Segoe UI Semibold",19,Look.Ink,new RectangleF(20,176,520,30),StringAlignment.Center,false);
            for(int i=0;i<Shown;i++)Look.Text(g,i==7&&lines.Count>8?"und "+(lines.Count-7)+" weitere":lines[i],"Segoe UI",15,Look.Quiet,new RectangleF(30,212+i*24,500,24),StringAlignment.Center,false);
        }
    }

    // CrystalOS.scr is this program under another name: the ring wanders slowly, so nothing burns in.
    sealed class Saver : Form {
        public new const string Name="CrystalOS.scr";
        [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child,IntPtr parent);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window,out Box box);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetLong(IntPtr window,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] static extern IntPtr SetLong(IntPtr window,int index,IntPtr value);
        [StructLayout(LayoutKind.Sequential)] struct Box{public int L,T,R,B;}
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=50};static readonly Stopwatch clock=Stopwatch.StartNew();Point start=new Point(int.MinValue,0);readonly IntPtr small;Rectangle last;
        public static bool On{get{using(var k=Registry.CurrentUser.OpenSubKey("Control Panel\\Desktop"))return k!=null&&Convert.ToString(k.GetValue("SCRNSAVE.EXE")).EndsWith(Name,StringComparison.OrdinalIgnoreCase)&&Convert.ToString(k.GetValue("ScreenSaveActive"))=="1";}}
        public static void Set(bool on){
            using(var k=Registry.CurrentUser.CreateSubKey("Control Panel\\Desktop")){if(on){k.SetValue("SCRNSAVE.EXE",Path.Combine(Desk.Folder,Name));k.SetValue("ScreenSaveTimeOut","600");}else k.DeleteValue("SCRNSAVE.EXE",false);k.SetValue("ScreenSaveActive",on?"1":"0");}
            if(on)Desk.SystemParametersInfo(0xF,600,null,2);Desk.SystemParametersInfo(0x11,on?1u:0u,null,2);
        }
        Saver(Screen screen,IntPtr parent){
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;BackColor=Look.Back;Text="CrystalOS Bildschirmschoner";small=parent;
            if(parent!=IntPtr.Zero){Box b;GetClientRect(parent,out b);SetLong(Handle,-16,new IntPtr((GetLong(Handle,-16).ToInt64()&~0x80000000L)|0x40000000L));SetParent(Handle,parent);Bounds=new Rectangle(0,0,b.R,b.B);}
            else{Bounds=screen.Bounds;TopMost=true;}
            timer.Tick+=delegate{if(small!=IntPtr.Zero&&!IsWindow(small)){Application.Exit();return;}var now=Place(Width,Height,clock.ElapsedMilliseconds);now.Inflate(4,4);Invalidate(Rectangle.Union(now,last.IsEmpty?now:last));last=now;};timer.Start();
        }
        // Everything that is drawn stays inside this square.
        static Rectangle Place(int w,int h,long t){float r=h*.2f,half=r*2.45f,x=w/2f+(float)Math.Sin(t/47000.0)*Math.Max(0,w/2f-r*1.5f),y=h/2f+(float)Math.Sin(t/61000.0+1)*Math.Max(0,h/2f-r*1.5f);return Rectangle.Round(new RectangleF(x-half,y-half,2*half,2*half));}
        public static void Draw(Graphics g,int w,int h,long t,DateTime now){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.Clear(Look.Back);
            var p=Place(w,h,t);float r=h*.2f,x=p.X+p.Width/2f,y=p.Y+p.Height/2f,zoom=r/156f;g.TranslateTransform(x,y);g.ScaleTransform(zoom,zoom);
            Look.SparkRing(g,0,0,156,t%9000/9000f,.34f,Look.Light,.5f+.5f*(float)Math.Sin(t%3600/3600.0*2*Math.PI));
            Look.Text(g,now.ToString("HH:mm"),"Segoe UI Light",74,Look.Ink,new RectangleF(-150,-66,300,100),StringAlignment.Center,false);
            Look.Text(g,now.ToString("dddd, d. MMMM",CultureInfo.GetCultureInfo("de-DE")),"Segoe UI",17,Look.Quiet,new RectangleF(-150,38,300,30),StringAlignment.Center,false);
        }
        protected override void OnPaint(PaintEventArgs e){Draw(e.Graphics,Width,Height,clock.ElapsedMilliseconds,DateTime.Now);}
        void End(){if(small==IntPtr.Zero)Application.Exit();}
        protected override void OnKeyDown(KeyEventArgs e){End();}
        protected override void OnMouseDown(MouseEventArgs e){End();}
        protected override void OnMouseWheel(MouseEventArgs e){End();}
        protected override void OnMouseMove(MouseEventArgs e){var p=Cursor.Position;if(start.X==int.MinValue)start=p;else if(Math.Abs(p.X-start.X)+Math.Abs(p.Y-start.Y)>14)End();}
        // Arguments of Windows: /s full screen, /p <window> small picture in the settings, /c or nothing settings.
        public static bool Run(string[] args){
            string a=args.Length>0?args[0].ToLowerInvariant():"";
            if(a.StartsWith("/s")){Cursor.Hide();Form main=null;foreach(Screen s in Screen.AllScreens){var f=new Saver(s,IntPtr.Zero);if(main==null)main=f;f.Show();}main.Activate();Application.Run();return true;}
            if(a.StartsWith("/p")){string n=a.Length>3?a.Substring(3):args.Length>1?args[1]:"";long h;if(long.TryParse(n,out h)&&IsWindow(new IntPtr(h))){var f=new Saver(null,new IntPtr(h));f.Show();Application.Run();}return true;}
            return false;
        }
    }

    // Pictures and checks for the tests; nothing on the PC is changed.
    static class Probe {
        public static int Run(string what,string file){
            Bitmap b;
            if(what=="live"){ // three moments, the last with the widget on top
                b=new Bitmap(1600,1800);using(var g=Graphics.FromImage(b))using(var live=new Live(new Size(1600,900))){g.InterpolationMode=InterpolationMode.HighQualityBicubic;int i=0;foreach(double at in new[]{.40,.62,.90,.22})using(var p=new Bitmap(1600,900)){
                    live.At=at;using(var k=Graphics.FromImage(p)){live.Paint(k,new Rectangle(0,0,1600,900));if(i>1)using(var part=new Bitmap(248,340)){using(var h=Graphics.FromImage(part))live.Paint(h,new Rectangle(1160,90,248,340));using(var w=new Bitmap(248,340)){using(var h=Graphics.FromImage(w))Widget.Draw(h,248,340,part,new DateTime(2026,12,26,15,42,20),.27f,38,46,51,34,13.4e6,820e3,new[]{true,true,true,true,true,true});k.DrawImageUnscaled(w,1160,90);}}}
                    g.DrawImage(p,i%2*800,i/2*450,800,450);if(i==1)g.DrawImage(p,0,900,1600,900);i++;}}
            }
            else if(what=="livetime"){
                using(var p=new Bitmap(1920,1080,PixelFormat.Format32bppPArgb))using(var g=Graphics.FromImage(p)){var w=Stopwatch.StartNew();using(var live=new Live(new Size(1920,1080))){long made=w.ElapsedMilliseconds;w.Restart();for(int i=0;i<200;i++){var a=live.Go(.066);g.ResetTransform();g.TranslateTransform(a.X,a.Y);live.Paint(g,a);}File.WriteAllText(file,"Aufbau "+made+" ms, je Bild "+(w.ElapsedMilliseconds/200.0).ToString("0.0")+" ms");}}return 0;
            }
            else if(what=="volume"){b=new Bitmap(760,260);using(var g=Graphics.FromImage(b)){g.Clear(Color.FromArgb(70,84,96));int i=0;foreach(var p in new[]{VolumeRing.Draw(230,.64f,.64f,false),VolumeRing.Draw(230,.3f,.3f,true),VolumeRing.Draw(230,.45f,.45f,false,"Musikspieler")}){g.DrawImageUnscaled(p,15+250*i++,15);p.Dispose();}}}
            else if(what=="strip"){
                    var disks=new List<Drives.Disk>{new Drives.Disk{Name="C:",Free=93L<<30,Size=128L<<30},new Drives.Disk{Name="D:",Free=1900L<<30,Size=2000L<<30}};var song=new Media.State{Title="Beispieltitel, der etwas länger ist",Artist="Beispielband",Playing=true,Position=80,Length=200};
                    b=new Bitmap(1300,190);using(var g=Graphics.FromImage(b)){g.Clear(Color.FromArgb(16,16,18));int y=10;foreach(var keys in new[]{new List<string>{"Drives","Music","Widget"},new List<string>{"Widget"}})using(var p=Strip.Draw(80,keys,.27f,38,34,13.4e6,820e3,song,DateTime.UtcNow,disks,false,keys.Count>1?new[]{true,true,true,true,true,true}:new[]{true,true,false,true,false,true})){g.DrawImageUnscaled(p,10,y);y+=90;}}
                }
                else if(what=="widget"){
                    b=new Bitmap(1100,680);int at=10;using(var g=Graphics.FromImage(b)){g.Clear(Look.Back);foreach(var on in new[]{new[]{true,true,true,true,true,true},new[]{true,false,true,false,true,false},new[]{false,true,true,true,true,true},new[]{false,false,false,true,false,false}}){int high=(int)Parts.Height(on);using(var p=new Bitmap(248,high)){using(var h=Graphics.FromImage(p))Widget.Draw(h,248,high,null,new DateTime(2026,12,26,15,42,20),.27f,38,46,51,34,13.4e6,820e3,on);g.DrawImageUnscaled(p,at,10);at+=270;}}}
                }
            else if(what=="clip"){var list=new List<Clip.Item>{new Clip.Item{Text="Meine Lieferadresse, die ich oft brauche",Pin=true},new Clip.Item{Text="https://www.beispiel.de/eine/lange/seite"},new Clip.Item{Picture=VolumeRing.Draw(300,.64f,.64f,false)},new Clip.Item{Files=new[]{"C:\\a\\Urlaub 2026.mp4","b","c"}},new Clip.Item{Text="Ein längerer Absatz, der hier nur mit seinem Anfang erscheint, weil er sonst nicht in die Zeile passt."}};b=new Bitmap(690,795);using(var g=Graphics.FromImage(b)){g.ScaleTransform(1.5f,1.5f);Clip.Draw(g,list,0,1);}}
            else if(what=="eye"){b=new Bitmap(900,120);using(var g=Graphics.FromImage(b)){g.Clear(Color.FromArgb(70,84,96));using(var p=Eye.Draw("Kamera: Videochat   Mikrofon: Videochat",false,1.5f))g.DrawImageUnscaled(p,30,40);using(var p=Eye.Draw("",true,1.5f))g.DrawImageUnscaled(p,780,40);}}
            else if(what=="units"){
                b=new Bitmap(960,900);using(var g=Graphics.FromImage(b)){int y=0;foreach(string s in new[]{"5 km in meilen","100 dollar","30 °c in f"}){var h=Units.Answer(s,Units.Sample(),false);var two=new List<Search.Hit>{h,new Search.Hit{Name="Im Internet suchen: "+s,Kind="Browser",Target="x"}};using(var p=new Bitmap(960,264)){using(var k=Graphics.FromImage(p))Search.Draw(k,640,176,1.5f,two,0,s);g.DrawImageUnscaled(p,0,y);}y+=300;}}
            }
            else if(what=="ask"){
                var at=new DateTime(2026,12,26,15,42,0);b=new Bitmap(1960,1260);using(var g=Graphics.FromImage(b)){g.Clear(Color.FromArgb(40,40,46));int n=0;Action<string,List<Search.Hit>,int> put=delegate(string s,List<Search.Hit> two,int mark){int h=(int)((84+two.Count*46)*1.5f);using(var p=new Bitmap(960,h)){using(var k=Graphics.FromImage(p))Search.Draw(k,640,h/1.5f,1.5f,two,mark,s);g.DrawImageUnscaled(p,n/4*1000,n%4*300);}n++;};
                foreach(string s in new[]{"uhrzeit tokio","tage bis 1. august","in 3 wochen","Haus auf englisch"}){var two=DarkCrystal.Ask.All(s,at);two.Add(new Search.Hit{Name="Im Internet suchen: "+s,Kind="Browser",Target="x"});put(s,two,0);}
                var off=Commands.Find("neust");put("neust",off,0);off[0].Name=Commands.Question(off[0].Target);put("neust",off,0);
                put("",new List<Search.Hit>{new Search.Hit{Name="Steuer 2026.pdf",Kind="15:20 Uhr",Target="x"},new Search.Hit{Name="Urlaub",Kind="Ordner, gestern",Target="x"},new Search.Hit{Name="Einkaufsliste.txt",Kind="gestern",Target="x"},new Search.Hit{Name="Präsentation.pptx",Kind="vor 3 Tagen",Target="x"}},-1);}
            }
            else if(what.StartsWith("start")&&what.Length==6)b=StartMenu.Sample(what[5]-'0');
            else if(what=="quick"){b=new Bitmap(1200,564);using(var g=Graphics.FromImage(b))for(int i=0;i<2;i++)using(var p=new Bitmap(600,564)){using(var h=Graphics.FromImage(p)){var s=i==0?Quick.Sample():Quick.Look1();Quick.Draw(h,1.5f,s,i==0?-1:8,"");}g.DrawImageUnscaled(p,i*600,0);}}
            else if(what=="tasks"){Form w=new TaskWindow(true);b=new Bitmap(w.Width,w.Height);IntPtr force=w.Handle;w.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));}
            else if(what=="copy"){var two=new List<CopyBar.Card>{new CopyBar.Card{Title="2.502 Elemente werden von Urlaub nach Sicherung kopiert",Part=.64f,Line="noch 1,22 GB · 212 MB/s · etwa 5 Sekunden"},new CopyBar.Card{Title="Film.mkv wird verschoben",Part=.31f,Paused=true,Line="Angehalten · noch 4,1 GB"},new CopyBar.Card{Title="12 Elemente werden kopiert",Part=1,Line="Fertig"}};b=new Bitmap(705,534);using(var g=Graphics.FromImage(b)){g.ScaleTransform(1.5f,1.5f);CopyBar.Draw(g,two,0,900);}}
            else if(what=="shred"){Form w=new ShredWindow(null,true);b=new Bitmap(w.Width,w.Height);IntPtr force=w.Handle;w.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));}
            else if(what=="talk"){File.WriteAllText(file,Talk.Fetch("de|en|Guten Morgen")+" / "+Talk.Fetch("Autodetect|de|butterfly"));return 0;}
            else if(what=="usb"){b=new Bitmap(900,200);using(var g=Graphics.FromImage(b)){g.Clear(Color.FromArgb(70,84,96));int y=20;foreach(string s in new[]{"URLAUB (E:) ist fertig beschrieben. Klick wirft aus","URLAUB (E:) kann jetzt abgezogen werden","URLAUB (E:) wird noch benutzt. Schließe geöffnete Dateien"}){using(var p=Eye.Draw(s,false,1.5f,y>100?Look.Danger:Look.Light))g.DrawImageUnscaled(p,30,y);y+=58;}}}
            else if(what=="rates"){var r=Rates.Read(Rates.Fetch());File.WriteAllText(file,r==null?"unlesbar":r.PerEuro.Count+" Währungen vom "+r.Day.ToString("d.M.yyyy")+", "+Units.Answer("100 dollar",r,false).Name);return 0;}
            else if(what=="net"){b=new Bitmap(900,200);using(var g=Graphics.FromImage(b)){g.Clear(Color.FromArgb(70,84,96));int y=20;foreach(string s in new[]{"WLAN ist getrennt","Kein Internet, das WLAN ist aber verbunden","Internet ist wieder da, es war 4 Min. weg"}){using(var p=Eye.Draw(s,false,1.5f,y>100?Look.Light:Look.Danger))g.DrawImageUnscaled(p,30,y);y+=58;}using(var p=Eye.Draw("",true,1.5f,Look.Danger))g.DrawImageUnscaled(p,780,40);}}
            else if(what=="speed0"||what=="speed1"||what=="speed2"){var w=new SpeedWindow(what[5]-'0');b=new Bitmap(w.Width,w.Height);IntPtr force=w.Handle;w.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));}
            else if(what=="speedtest"){var s=new Speed();s.Run();File.WriteAllText(file,"Phase "+s.Phase+", Antwort "+s.Ping+" ms, laden "+Speed.Plain(s.Down)+", senden "+Speed.Plain(s.Up)+", Fehler: "+s.Error);return 0;}
            else if(what=="mixer"||what=="font"||what=="programs"||what=="rests"){Form w=what=="mixer"?new MixerWindow(true):what=="font"?(Form)new FontWindow("Bahnschrift"):new UninstallWindow(what=="programs"?0:1);b=new Bitmap(w.Width,w.Height);IntPtr force=w.Handle;w.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));}
            else if(what=="disk"||what=="disk0"){var n=what=="disk"?Health.Window(new List<string>{"Beispiel SSD 1 TB: meldet eine Warnung","Windows hat 14 Lesefehler in 30 Tagen notiert"},2,null):Health.Window(new List<string>(),4,null);b=new Bitmap(n.Width,n.Height);IntPtr force=n.Handle;n.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));}
            else if(what=="twins"){var w=new TwinWindow();w.Sample();b=new Bitmap(w.Width,w.Height);IntPtr force=w.Handle;w.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));}
            else if(what=="twins0"){var w=new TwinWindow();b=new Bitmap(w.Width,w.Height);IntPtr force=w.Handle;w.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));}
            else if(what=="tiles"){
                b=new Bitmap(1040,430);using(var g=Graphics.FromImage(b)){
                    var at=new DateTime(2026,12,26,12,0,0,DateTimeKind.Utc);var disk=new List<Drives.Disk>{new Drives.Disk{Name="C:",Size=1000L<<30,Free=412L<<30},new Drives.Disk{Name="D:",Size=2000L<<30,Free=96L<<30}};var many=new List<Drives.Disk>(disk);foreach(string n in "E: F:".Split(' '))many.Add(new Drives.Disk{Name=n,Size=4000L<<30,Free=2150L<<30});
                    var parts=new List<Bitmap>();foreach(int k in new[]{0,1,2,3}){var p=new Bitmap(500,k==3?419:k==2?213:185);using(var h=Graphics.FromImage(p)){if(k<2)Music.Draw(h,500,185,null,k==0?new Media.State{Title="Ein ziemlich langer Titel zum Kürzen",Artist="Beispielband",Playing=true,Position=80,Length=240,At=at}:null,at,k==0?3:-1);else Drives.Draw(h,p.Width,p.Height,null,k==2?disk:many);}parts.Add(p);}
                    g.Clear(Color.FromArgb(40,40,46));g.DrawImageUnscaled(parts[0],5,5);g.DrawImageUnscaled(parts[1],5,200);g.DrawImageUnscaled(parts[2],5,395-180+0);g.DrawImageUnscaled(parts[3],520,5);foreach(var p in parts)p.Dispose();
                }
            }
            else if(what.StartsWith("settings")){string w=what.Substring(8);if(w=="werte"){File.WriteAllText(file,Settings.Values(),new UTF8Encoding(false));return 0;}if(w=="gleich"||w=="gleichton"){File.WriteAllText(file,Settings.Again(w=="gleichton"),new UTF8Encoding(false));return 0;}bool live=w.StartsWith("echt");if(live)w=w.Substring(4);int p;b=int.TryParse(w,out p)?Settings.Picture(p,"",live):Settings.Picture(0,w,live);}
            else if(what=="saver"){b=new Bitmap(1600,900);using(var g=Graphics.FromImage(b))Saver.Draw(g,1600,900,31000,new DateTime(2026,12,26,15,42,0));}
            else if(what=="search"){
                var apps=new List<Search.Hit>();foreach(string n in "Steam|StreamFab|Einstellungen|StartAllBack|Discord".Split('|'))apps.Add(new Search.Hit{Name=n,Kind="Programm",Target=n});
                var hits=Search.Collect("st",apps,new List<Search.Hit>{new Search.Hit{Name="Steuer 2026.pdf",Kind="Datei",Target="x"}});b=new Bitmap(960,(int)((84+hits.Count*46)*1.5f));using(var g=Graphics.FromImage(b))Search.Draw(g,640,84+hits.Count*46,1.5f,hits,0,"st");
            }
            else if(what=="drivers"||what=="fresh"){
                var note=what=="fresh"?new Note("1,4 GB","So viel Platz kann frei werden",new List<string>{"Zwischenspeicher: 1,1 GB, älter als ein Tag","Papierkorb: 12 Einträge, 310 MB","Das wird endgültig gelöscht."},"Aufräumen",null,false):Drivers.Window(new List<string>{"Netzwerkcontroller: kein Treiber","PCI-Verschlüsselungscontroller: kein Treiber"},null);
                b=new Bitmap(note.Width,note.Height);IntPtr force=note.Handle;note.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
            }
            else if(what=="check"){File.WriteAllText(file,Check(Path.GetDirectoryName(file)),new UTF8Encoding(false));return 0;}
            else return 2;
            b.Save(file,ImageFormat.Png);b.Dispose();return 0;
        }
        static string Check(string folder){
            var t=new StringBuilder();Action<string,bool> say=delegate(string name,bool ok){t.AppendLine((ok?"PASS ":"FAIL ")+name);};
            say("Rechnen",Search.Sum("12+3*4")=="24"&&Search.Sum("1,5 x 2")=="3"&&Search.Sum("100000*100000")=="10.000.000.000"&&Search.Sum("7/2")=="3,5"&&Search.Sum("(2+3)*4")=="20"&&Search.Sum("5/0")==null&&Search.Sum("2026")==null&&Search.Sum("steam")==null);
            var none=new List<Search.Hit>();var web=Search.Collect("a&b c",none,none);say("Internet zuletzt",web.Count==1&&web[0].Target.EndsWith("q=a%26b%20c"));say("Einstellung",Search.Collect("blue",none,none)[0].Target=="ms-settings:bluetooth");
            var apps=Search.ListApps();say("Programme aus dem Startmenü: "+apps.Count,apps.Count>5);var index=Search.ReadIndex("a'b%");say("Dateisuche verträgt Sonderzeichen",index!=null);t.AppendLine("     Treffer für 'do': "+Search.ReadIndex("do").Count);
            float level;bool mute;say("Lautstärke lesen: "+(Volume.Read(out level,out mute)?Math.Round(level*100)+" %":"kein Gerät"),true);say("Schritte",Math.Abs(Volume.Step(.64f,1)-.66f)<.001f&&Volume.Step(1,1)==1&&Volume.Step(0,-1)==0);
            Sensors.Cpu();Thread.Sleep(400);float cpu=Sensors.Cpu();Sensors.Refresh();Thread.Sleep(3500);Flow.Read();Thread.Sleep(1200);Flow.Read();say("GPU "+Flow.Gpu+" %, Download "+Flow.Text(Flow.Down)+", Upload "+Flow.Text(Flow.Up),Flow.Gpu>=-1&&Flow.Gpu<=100);
                say("Werte richtig geschrieben",Flow.Text(-1)=="–"&&Flow.Text(0)=="0 KB/s"&&Flow.Text(1536)=="2 KB/s"&&Flow.Text(13.4*1024*1024)=="13,4 MB/s"&&Flow.Text(999.9*1024)=="1,0 MB/s"&&Flow.Text(120.4*1024*1024)=="120 MB/s"&&Flow.Busiest(new[]{new KeyValuePair<string,double>("pid_1_luid_0x0_0x1_phys_0_eng_0_engtype_3D",20),new KeyValuePair<string,double>("pid_2_luid_0x0_0x1_phys_0_eng_0_engtype_3D",15),new KeyValuePair<string,double>("pid_1_luid_0x0_0x1_phys_0_eng_1_engtype_Copy",30)})==35&&Flow.Busiest(new KeyValuePair<string,double>[0])==-1);
                say("CPU "+Math.Round(cpu*100)+" %, RAM "+Sensors.Ram()+" %, Temperatur "+Sensors.Heat+", Grafik "+Sensors.CardHeat,Sensors.Ram()>0);
            try{say("Treiber: "+Drivers.Read().Count+" Meldungen",true);}catch(Exception ex){say("Treiber "+ex.Message,false);}
            {
                var all=new List<string>{"Drives","Music","Widget"};var yes=new[]{true,true,true,true,true,true};bool[] on;bool fits=true;int before=999;
                for(int room=700;room>=-50;room--){var now=Strip.Fit(all,yes,2,room,out on);if(now.Count>0&&Strip.All(now,2,on)>room||now.Count>before)fits=false;before=now.Count;}
                say("Taskleiste: Widgets passen immer in den freien Platz",fits&&before==0&&all.Count==3&&yes[5]);
                var full=Strip.Fit(all,yes,2,700,out on);say("Taskleiste: bei viel Platz ist alles da",full.Count==3&&full[1]=="Music"&&on[4]);
                var tight=Strip.Fit(all,yes,2,140,out on);say("Taskleiste: zuletzt bleiben CPU, RAM und GPU",tight.Count==1&&on[1]&&on[2]&&on[3]&&!on[4]);
                int edge=Buttons.Read();say("Taskleiste: Programmsymbole reichen bis "+edge,edge<=SystemInformation.VirtualScreen.Right);
            }
            // Every background part is created once, without showing it and without the hot key.
            foreach(var part in new Dictionary<string,Func<IDisposable>>{{"Lautstärke-Ring",delegate{var v=new Volume();v.Check();return v;}},{"Suche",delegate{return new Search();}},{"Startmenü",delegate{return new StartMenu(false);}},{"Zwischenablage",delegate{return new Clip(false);}},{"Einstellungen",delegate{return new Settings(0,true,"");}},{"Kamera-Anzeige",delegate{return new Eye();}},{"USB-Meldung",delegate{return new UsbSign();}},{"Sicher-löschen-Fenster",delegate{return new ShredWindow(null);}},{"Internet-Meldung",delegate{return new NetWatch();}},{"Tempo-Fenster",delegate{return new SpeedWindow(-1);}},{"Mischer",delegate{return new MixerWindow(false);}},{"Schnelleinstellungen",delegate{return new Quick(false);}},{"Task-Manager",delegate{return new TaskWindow(false);}},{"Schrift-Fenster",delegate{return new FontWindow(null);}},{"Deinstallieren-Fenster",delegate{return new UninstallWindow(-1);}},{"Uhr-Widget",delegate{return new Widget();}},{"Musik-Widget",delegate{return new Music();}},{"Speicher-Widget",delegate{return new Drives();}}}){try{using(part.Value()){}say(part.Key+" startet",true);}catch(Exception ex){say(part.Key+": "+ex,false);}}
            string copied=CopyBar.Test(),menu=StartMenu.Test(),keyed=StartKeys.Test();say("Kopier-Leiste liest Windows richtig "+copied,copied.Length==0);say("Startmenü: Plätze, Anheften, Symbole "+menu,menu.Length==0);say("Startmenü: Windows-Taste und Startknopf "+keyed,keyed.Length==0);
            string fast=Quick.Test(),work=Work.Test(),ended=Work.TestEnd();say("Schnelleinstellungen: Werte, Plätze, Symbole "+fast.Replace('\n',' '),fast.Length==0);say("Task-Manager: Zusammenfassen, Sortieren, Schutz "+work,work.Length==0);say("Task-Manager: beendet nur das Gewählte "+ended,ended.Length==0);
            using(var me=Process.GetCurrentProcess())t.AppendLine("     Speicher: "+me.PrivateMemorySize64/1048576+" MB");
            string set1=Settings.Test(),set2=Pc.Test();say("Einstellungen: Seiten, Suche, Plätze "+set1,set1.Length==0);say("Einstellungen: Bildschirm-Daten "+set2,set2.Length==0);string media=Media.Test();say("Musik: "+(media??"keine Antwort"),media!=null);say("Laufwerke: "+Drives.Read().Count,Drives.Read().Count>0);
            bool places=true;var design=new SizeF(248,92);foreach(var screen in new[]{new Rectangle(0,0,1920,1080),new Rectangle(0,0,1366,768),new Rectangle(0,0,3440,1440)})foreach(int size in new[]{60,100,175,220})foreach(int px in new[]{0,3333,10000}){
                var r=Tile.Place(screen,design,340,px,7000,size);var v=Tile.Store(screen,r,design);var again=Tile.Place(screen,design,340,v[0],v[1],v[2]);if(!screen.Contains(r)||Math.Abs(again.X-r.X)>1||Math.Abs(again.Y-r.Y)>1||Math.Abs(again.Width-r.Width)>design.Width*screen.Height/90000f+1)places=false;}
            var home=Tile.Place(new Rectangle(0,0,1600,900),design,340,-1,-1,100);say("Widget-Plätze auf allen Bildschirmgrößen",places&&home==new Rectangle(1324,340,248,92)&&new Rectangle(0,0,800,600).Contains(Tile.Place(new Rectangle(0,0,800,600),new SizeF(248,300),28,99999,99999,999)));
            string swap=Updates.Test(Path.Combine(Path.GetTempPath(),"CrystalUpdate-"+Guid.NewGuid().ToString("N")));say("Update austauschen "+swap,swap==null);
            var day=new DateTime(2026,12,26,16,11,0);say("Sekundenring",Widget.Hand(day)==0&&Widget.Hand(day.AddSeconds(30))==.5f&&Widget.Hand(day.AddMilliseconds(59999))==59/60f);
            say("Sekundentakt",Tile.Wait(day)==1015&&Tile.Wait(day.AddMilliseconds(400))==615&&Tile.Wait(day.AddMilliseconds(999))==16);
            say("Spielzeit",Math.Abs(Media.Part(new Media.State{Playing=true,Position=60,Length=240,At=DateTime.UtcNow.AddSeconds(-60)},DateTime.UtcNow)-.5f)<.01f&&Media.Part(null,DateTime.UtcNow)==0);
            say("Zwischenablage: Reihenfolge, Passwörter, Anheften",Clip.Test());say("Kamera und Mikrofon",Eye.Test());string odd=DarkCrystal.Ask.Test();say("Uhrzeit, Datum, Übersetzen, Befehle "+odd,odd.Length==0);say("Letzte Dateien des PCs lesbar",Recent.Read(Environment.GetFolderPath(Environment.SpecialFolder.Recent),6)!=null);string wrong=Units.Test();say("Umrechnen "+wrong,wrong.Length==0);say("USB: meldet erst nach dem Schreiben",UsbSign.Test());say("Laufwerke: "+UsbSign.Found(),true);say("Internet weg und wieder da",NetWatch.Test());say("Tempomessung gegen eigenen Server",Speed.Test());var line=NetWatch.Read();say("Verbindung: Internet "+line.Net+", Netzwerk "+line.Linked+", WLAN "+line.Wifi,!line.Net||line.Linked);say("Schriftart an und zurück",Fonts.Test());int families=Fonts.List().Count;say("Schriften zur Auswahl: "+families,families>5);say("Programme mit Ton: "+Mixer.Read().Count,true);
            int disks;try{var bad=Health.Read(out disks);say("Festplatten: "+disks+", Meldungen: "+bad.Count,disks>0);}catch(Exception ex){say("Festplatten "+ex.Message,false);}
            var programs=Installed.Read();int broken=programs.FindAll(delegate(Installed i){return Installed.Split(i.Command)==null;}).Count;say("Installierte Programme: "+programs.Count+", unlesbarer Befehl: "+broken,programs.Count>0);
            // Cleaning and naming only inside a folder of their own.
            string own=Path.Combine(folder,"probe-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(own+"\\alt\\leer");Directory.CreateDirectory(own+"\\bilder");DateTime old=DateTime.Now.AddDays(-3);
            foreach(string f in new[]{own+"\\alt\\a.tmp",own+"\\neu.tmp",own+"\\benutzt.tmp"})File.WriteAllText(f,"12345");foreach(string f in new[]{own+"\\alt\\a.tmp",own+"\\benutzt.tmp"}){File.SetCreationTime(f,old);File.SetLastWriteTime(f,old);}
            using(File.Open(own+"\\benutzt.tmp",FileMode.Open,FileAccess.Read,FileShare.None)){long bytes=0;int n=0;Freshen.Sweep(own,DateTime.Now.AddDays(-1),false,ref bytes,ref n);bool counted=n==2&&File.Exists(own+"\\alt\\a.tmp");bytes=0;n=0;Freshen.Sweep(own,DateTime.Now.AddDays(-1),true,ref bytes,ref n);
                say("Aufräumen löscht nur Altes",counted&&n==1&&bytes==5&&!File.Exists(own+"\\alt\\a.tmp")&&File.Exists(own+"\\neu.tmp")&&File.Exists(own+"\\benutzt.tmp"));}
            using(var shots=new Shots()){shots.Start(own+"\\bilder");File.WriteAllText(own+"\\bilder\\Screenshot (7).png","x");File.WriteAllText(own+"\\bilder\\Urlaub (7).png","x");Thread.Sleep(1500);var names=Directory.GetFiles(own+"\\bilder");
                say("Screenshot mit Datum",names.Length==2&&File.Exists(own+"\\bilder\\Urlaub (7).png")&&Array.Exists(names,delegate(string n){return Regex.IsMatch(Path.GetFileName(n),@"^Screenshot \d{4}-\d\d-\d\d \d{6}\.png$");}));}
            say("Autostart schaltet ohne zu löschen",StartItem.Test(own+"\\start"));
            say("Letzte Dateien",Recent.Test(own+"\\zuletzt"));say("Symbole an und zurück",Symbols.Test(own+"\\symbole"));string shred=Shredder.Test(own+"\\weg");say("Sicher löschen: nur das Gewählte, Windows geschützt "+shred,shred.Length==0);say("Deinstallieren: laufende Deinstallation erkannt",Installed.Uninstaller("_unins.tmp")&&Installed.Uninstaller("unins000")&&Installed.Uninstaller("Un_A")&&Installed.Uninstaller("Un")&&!Installed.Uninstaller("Unity")&&Installed.Own(new[]{@"C:\x\EAappInstaller.exe","/uninstall"})=="EAappInstaller"&&Installed.Own(new[]{@"C:\x\steam.exe","steam://uninstall/1"})==""&&Installed.Uninstaller("_iu14D2N.tmp")&&Installed.Uninstaller("lghub_uninstaller")&&!Installed.Uninstaller("msedge")&&!Installed.Uninstaller("steam")&&!Installed.Uninstaller("explorer"));var quiet=new Installed();quiet.Remember();say("Deinstallieren: wartet nicht ohne Grund",!quiet.Working);say("Deinstallieren: nur eigene Reste",Installed.Test(own+"\\reste"));say("Explorer-Stil an und aus",ExplorerStyle.Test());say("Systemklänge an und zurück",Sounds.Test());say("Doppelte Dateien: findet nur gleiche, eine bleibt immer",TwinWindow.Test(own+"\\doppelt"));
            Directory.Delete(own,true);return t.ToString();
        }
    }
}
