using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DarkCrystal {
    // Running programs. All processes of one program are one line; Windows itself is a single line that cannot be ended.
    static class Work {
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int kind,IntPtr buffer,int size,out int needed);
        [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr OpenProcess(uint access,bool inherit,int id);
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool TerminateProcess(IntPtr process,uint code);
        [DllImport("kernel32.dll")] static extern bool IsProcessCritical(IntPtr process,out bool critical);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr process,out long made,out long ended,out long kernel,out long user);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        delegate bool Each(IntPtr window,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(Each call,IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window,uint what);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window,out int process);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,uint message,IntPtr w,IntPtr l);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window,int what,out int value,int size);

        // Made: the time a process was started. A number can be given again to another process; both together cannot.
        public sealed class One{public int Id,Session;public long Made,Used,Memory;public string Image="",File="";}
        public sealed class App{public string Key="",Name="",File="";public bool Fixed,Shell;public double Cpu,Gpu;public long Memory;public readonly List<One> Parts=new List<One>();}

        public static List<One> Processes(){
            int size=1<<20;
            for(int i=0;i<6;i++){
                IntPtr memory=Marshal.AllocHGlobal(size);
                try{
                    int needed,r=NtQuerySystemInformation(5,memory,size,out needed);if(r==unchecked((int)0xC0000004)){size=Math.Max(size*2,needed+65536);continue;}if(r!=0)break;
                    var list=new List<One>();long at=memory.ToInt64();
                    while(true){
                        var p=new IntPtr(at);int next=Marshal.ReadInt32(p),id=(int)Marshal.ReadInt64(p,80);int length=(ushort)Marshal.ReadInt16(p,56);IntPtr name=Marshal.ReadIntPtr(p,64);
                        if(id!=0)list.Add(new One{Id=id,Memory=Marshal.ReadInt64(p,8),Made=Marshal.ReadInt64(p,32),Used=Marshal.ReadInt64(p,40)+Marshal.ReadInt64(p,48),Image=name==IntPtr.Zero?"System":Marshal.PtrToStringUni(name,length/2),Session=Marshal.ReadInt32(p,100)});
                        if(next==0)return list;at+=next;
                    }
                }finally{Marshal.FreeHGlobal(memory);}
            }
            throw new InvalidOperationException("Windows nennt die laufenden Programme nicht");
        }

        static readonly string windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\')+"\\";
        // Small tools of Windows that a person opens. Everything else in the folder of Windows belongs to Windows.
        static readonly HashSet<string> tools=new HashSet<string>("notepad.exe|mspaint.exe|calc.exe|cmd.exe|powershell.exe|powershell_ise.exe|regedit.exe|mmc.exe|taskmgr.exe|charmap.exe|write.exe|mstsc.exe|msinfo32.exe|perfmon.exe|resmon.exe|cleanmgr.exe|dfrgui.exe|snippingtool.exe|magnify.exe|osk.exe|control.exe|wscript.exe|cscript.exe|mshta.exe".Split('|'),StringComparer.OrdinalIgnoreCase);
        // 0 a program, 1 Windows, 2 the Explorer (it is started again), 3 this program
        public static int Kind(string file,int session){
            if(session==0||file.Length==0)return 1;string name=Path.GetFileName(file);if(name.Equals("CrystalPanel.exe",StringComparison.OrdinalIgnoreCase))return 3;
            if(file.IndexOf("\\Windows Defender\\",StringComparison.OrdinalIgnoreCase)>0||name.Equals("SecurityHealthSystray.exe",StringComparison.OrdinalIgnoreCase))return 1;if(!file.StartsWith(windows,StringComparison.OrdinalIgnoreCase))return 0;if(file.Equals(windows+"explorer.exe",StringComparison.OrdinalIgnoreCase))return 2;return tools.Contains(name)?0:1;
        }

        // The helper of the terminal belongs to the terminal.
        static string Owner(string file){return file.EndsWith("\\OpenConsole.exe",StringComparison.OrdinalIgnoreCase)?file.Substring(0,file.Length-15)+"WindowsTerminal.exe":file;}
        static string Named(string file){string n=Path.GetFileName(file);if(n.Equals("notepad.exe",StringComparison.OrdinalIgnoreCase))return "Editor";if(n.Equals("WindowsTerminal.exe",StringComparison.OrdinalIgnoreCase))return "Windows-Terminal";n=Mixer.NameOf(file);return n.Length>4&&n.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?n.Substring(0,n.Length-4):n;}
        // Two looks make a value; the first one only remembers.
        public sealed class Meter {
            readonly Dictionary<int,One> before=new Dictionary<int,One>();readonly Dictionary<int,string> files=new Dictionary<int,string>();readonly Stopwatch clock=new Stopwatch();
            public List<App> Read(){
                var now=Processes();double time=clock.IsRunning?clock.Elapsed.TotalSeconds:0;clock.Restart();
                foreach(var p in now){One old;bool same=before.TryGetValue(p.Id,out old)&&old.Made==p.Made;string f;if(!same||!files.TryGetValue(p.Id,out f)){f=Mixer.FileOf((uint)p.Id);files[p.Id]=f;}p.File=f;}
                var list=Group(now,before,time,Environment.ProcessorCount,Flow.Engines);
                before.Clear();foreach(var p in now)before[p.Id]=p;foreach(int id in new List<int>(files.Keys))if(!before.ContainsKey(id))files.Remove(id);return list;
            }
        }
        public static List<App> Group(List<One> now,Dictionary<int,One> before,double time,int cores,List<KeyValuePair<string,double>> engines){
            var all=new Dictionary<string,App>(StringComparer.OrdinalIgnoreCase);var owner=new Dictionary<int,App>();
            foreach(var p in now){
                int kind=Kind(p.File,p.Session);string file=Owner(p.File),key=kind==1?"*":file;App a;
                if(!all.TryGetValue(key,out a))all[key]=a=new App{Key=key,File=file,Fixed=kind==1||kind==3,Shell=kind==2,Name=kind==1?"Windows und Dienste":kind==2?"Explorer und Taskleiste":kind==3?"Crystal OS":Named(file)};
                a.Parts.Add(p);a.Memory+=p.Memory;owner[p.Id]=a;One old;if(time>.05&&before.TryGetValue(p.Id,out old)&&old.Made==p.Made)a.Cpu+=Math.Max(0,p.Used-old.Used)/1e7/time/cores*100;
            }
            // Different programs of one maker can carry the same description. Then the file tells them apart.
            var names=new Dictionary<string,int>(StringComparer.CurrentCultureIgnoreCase);foreach(var a in all.Values){int n;names.TryGetValue(a.Name,out n);names[a.Name]=n+1;}
            foreach(var a in all.Values)if(names[a.Name]>1&&!a.Fixed)a.Name+=" ("+Path.GetFileNameWithoutExtension(a.File)+")";
            if(engines!=null){
                var parts=new Dictionary<App,List<KeyValuePair<string,double>>>();
                foreach(var e in engines){int id=Flow.Process(e.Key);App a;if(id<=0||!owner.TryGetValue(id,out a))continue;List<KeyValuePair<string,double>> l;if(!parts.TryGetValue(a,out l))parts[a]=l=new List<KeyValuePair<string,double>>();l.Add(e);}
                foreach(var p in parts)p.Key.Gpu=Math.Max(0,Flow.Busiest(p.Value));
            }
            var list=new List<App>(all.Values);foreach(var a in list)a.Cpu=Math.Min(100,a.Cpu);return list;
        }
        // 0 processor, 1 memory, 2 graphics, 3 name. Equal values keep a fixed order, so lines do not jump.
        public static void Sort(List<App> list,int by){
            list.Sort(delegate(App a,App b){
                int c=0;if(by==0)c=Math.Round(b.Cpu,1).CompareTo(Math.Round(a.Cpu,1));else if(by==1)c=(b.Memory>>20).CompareTo(a.Memory>>20);else if(by==2)c=Math.Round(b.Gpu).CompareTo(Math.Round(a.Gpu));
                if(c==0&&by!=3&&by!=1)c=(b.Memory>>24).CompareTo(a.Memory>>24);return c!=0?c:string.Compare(a.Name,b.Name,StringComparison.CurrentCultureIgnoreCase);
            });
        }
        public static string Size(long bytes){double m=bytes/1048576.0;return m<1000?Math.Round(m).ToString("0")+" MB":(m/1024).ToString("0.0",CultureInfo.GetCultureInfo("de-DE"))+" GB";}

        static List<IntPtr> Windows(App app){
            var ids=new HashSet<int>();foreach(var p in app.Parts)ids.Add(p.Id);var list=new List<IntPtr>();
            EnumWindows(delegate(IntPtr w,IntPtr d){int id,hidden;GetWindowThreadProcessId(w,out id);if(ids.Contains(id)&&IsWindowVisible(w)&&GetWindow(w,4)==IntPtr.Zero&&!(DwmGetWindowAttribute(w,14,out hidden,4)==0&&hidden!=0))list.Add(w);return true;},IntPtr.Zero);return list;
        }
        static bool Alive(One p){IntPtr h=OpenProcess(0x1000,false,p.Id);if(h==IntPtr.Zero)return Marshal.GetLastWin32Error()==5;try{long made,ended,k,u;return GetProcessTimes(h,out made,out ended,out k,out u)&&made==p.Made&&ended==0;}finally{CloseHandle(h);}}
        static bool Living(App a){foreach(var p in a.Parts)if(Alive(p))return true;return false;}
        // null: ended. "?": its window is still open, perhaps with a question about saving. Everything else is a reason.
        public static string End(App app,bool force){
            if(app.Fixed)return "Das gehört zu Windows und bleibt an";
            if(!force&&!app.Shell){
                var open=Windows(app);foreach(var w in open)PostMessage(w,0x10,IntPtr.Zero,IntPtr.Zero);
                if(open.Count>0){for(int i=0;i<25&&Living(app);i++){Thread.Sleep(100);if(i>7&&Windows(app).Count==0)break;}if(!Living(app))return null;if(Windows(app).Count>0)return "?";}
            }
            bool denied=false;
            foreach(var p in app.Parts){
                IntPtr h=OpenProcess(0x1001,false,p.Id);if(h==IntPtr.Zero){if(Marshal.GetLastWin32Error()==5)denied=true;continue;}
                try{long made,ended,k,u;bool critical;if(!GetProcessTimes(h,out made,out ended,out k,out u)||made!=p.Made||ended!=0)continue;if(IsProcessCritical(h,out critical)&&critical)return "Ohne dieses Programm stürzt Windows ab";TerminateProcess(h,app.Shell?0xFFFFFFFF:1);}finally{CloseHandle(h);}
            }
            for(int i=0;i<30&&Living(app);i++)Thread.Sleep(100);
            if(app.Shell){
                // Windows brings it back by itself, except after the code 1. The old process can still be listed for a moment, so it does not count.
                for(int i=0;i<40;i++){if(Processes().Exists(delegate(One n){return n.Session==app.Parts[0].Session&&n.Image.Equals("explorer.exe",StringComparison.OrdinalIgnoreCase)&&!app.Parts.Exists(delegate(One o){return o.Id==n.Id&&o.Made==n.Made;});}))return null;Thread.Sleep(100);}
                Process.Start(new ProcessStartInfo(windows+"explorer.exe"){UseShellExecute=true});return null;
            }
            return !Living(app)?null:denied?"Es läuft mit Administratorrechten. Das geht nur im Task-Manager von Windows":"Es lässt sich nicht beenden";
        }

        public static string Test(){
            var bad=new List<string>();int me=Process.GetCurrentProcess().Id;var all=Processes();var own=all.Find(delegate(One p){return p.Id==me;});
            if(own==null||!own.Image.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||own.Memory<1<<20)bad.Add("eigener Prozess");
            if(own!=null)using(var p=Process.GetCurrentProcess())if(Math.Abs(p.StartTime.ToFileTimeUtc()-own.Made)>10000000||p.SessionId!=own.Session)bad.Add("Startzeit oder Sitzung");
            string w=windows;if(Kind(w+"System32\\svchost.exe",0)!=1||Kind(w+"System32\\dwm.exe",1)!=1||Kind("",1)!=1||Kind(w+"explorer.exe",1)!=2||Kind(w+"SysWOW64\\explorer.exe",1)!=1||Kind(w+"System32\\notepad.exe",1)!=0||Kind("C:\\Program Files\\VLC\\vlc.exe",1)!=0||Kind("C:\\CustomSetup\\CrystalPanel.exe",1)!=3||Kind("C:\\Program Files\\x\\dienst.exe",0)!=1||Kind("C:\\ProgramData\\Microsoft\\Windows Defender\\Platform\\4\\MpDefenderCoreService.exe",1)!=1||Owner("C:\\t\\OpenConsole.exe")!="C:\\t\\WindowsTerminal.exe"||Named("C:\\t\\Notepad.exe")!="Editor")bad.Add("Schutz von Windows");
            var before=new Dictionary<int,One>{{10,new One{Id=10,Made=1,Used=0}},{11,new One{Id=11,Made=1,Used=0}},{12,new One{Id=12,Made=1,Used=0}}};
            var now=new List<One>{new One{Id=10,Made=1,Used=20000000,Memory=100L<<20,Session=1,File="C:\\a\\eins.exe"},new One{Id=11,Made=1,Used=20000000,Memory=50L<<20,Session=1,File="C:\\a\\eins.exe"},new One{Id=12,Made=2,Used=90000000,Memory=900L<<20,Session=1,File="C:\\a\\zwei.exe"},new One{Id=13,Made=1,Memory=10,Session=0,File="C:\\x.exe"}};
            var g=Group(now,before,2,4,new List<KeyValuePair<string,double>>{new KeyValuePair<string,double>("pid_12_luid_0x0_0x1_phys_0_eng_0_engtype_3D",30),new KeyValuePair<string,double>("pid_99_luid_0x0_0x1_phys_0_eng_0_engtype_3D",30)});
            Sort(g,0);if(g.Count!=3||g[0].Name!="eins"||Math.Abs(g[0].Cpu-50)>.01||g[0].Memory!=150L<<20)bad.Add("Zusammenfassen");Sort(g,1);if(g[0].Name!="zwei"||g[0].Cpu!=0||g[0].Gpu!=30)bad.Add("Sortieren");
            if(Size(420L<<20)!="420 MB"||Size(4300L<<20)!="4,2 GB")bad.Add("Größen");if(End(new App{Fixed=true},true)==null)bad.Add("Windows geschützt");return string.Join("; ",bad.ToArray());
        }
        // Ends a small program that was started for this, nothing else.
        public static string TestEnd(){
            using(var p=Process.Start(new ProcessStartInfo(windows+"System32\\ping.exe","-n 60 127.0.0.1"){CreateNoWindow=true,UseShellExecute=false})){
                try{Thread.Sleep(300);var one=Processes().Find(delegate(One x){return x.Id==p.Id;});if(one==null)return "nicht gefunden";var wrong=new App();wrong.Parts.Add(new One{Id=one.Id,Made=one.Made+1});End(wrong,true);if(p.HasExited)return "falscher Prozess beendet";
                    var app=new App();app.Parts.Add(one);string r=End(app,false);return r==null&&p.WaitForExit(2000)?"":"nicht beendet "+r;}finally{if(!p.HasExited)p.Kill();}
            }
        }
    }

    // Draft 3: four values on top, below the programs with the largest use first.   CrystalPanel.exe --tasks
    sealed class TaskWindow : Form {
        public const string Name1="Crystal OS Task-Manager";
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string kind,string title);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window,int how);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        readonly bool sample;readonly Work.Meter meter=new Work.Meter();readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=1500};
        List<Work.App> apps=new List<Work.App>();float zoom,normal=0,wide=1060;int by=0,first=0,hover=-1,busy=0,reads=0;double cpu=0;int gpu=-1;double net=-1;string word="";DateTime told,moved;
        readonly Dictionary<string,int> state=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase); // 1 is being ended, 2 asks for a second click
        readonly Dictionary<string,Bitmap> icons=new Dictionary<string,Bitmap>(StringComparer.OrdinalIgnoreCase);
        const float Left0=24,Head=128,Top0=158,High=50;
        static readonly string[] columns={"Prozessor","Speicher","Grafik","Programm"};

        public static int Run(){
            bool one;using(var m=new Mutex(true,"Local\\CrystalTasks",out one)){
                if(!one){for(int i=0;i<30;i++){IntPtr w=FindWindow(null,Name1);if(w!=IntPtr.Zero){if(IsIconic(w))ShowWindow(w,9);SetForegroundWindow(w);return 0;}Thread.Sleep(100);}return 0;}
                Application.Run(new TaskWindow(false));return 0;
            }
        }
        public TaskWindow(bool sample){
            this.sample=sample;Text=Name1;BackColor=Look.Back;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.Sizable;MaximizeBox=true;KeyPreview=true;StartPosition=FormStartPosition.CenterScreen;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))normal=zoom=sample?1:Math.Min(g.DpiX/96f*1.05f,Screen.PrimaryScreen.WorkingArea.Height/760f);ClientSize=new Size((int)(1060*zoom),(int)(690*zoom));MinimumSize=new Size((int)(820*zoom),(int)(420*zoom));
            try{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch(ArgumentException){}
            if(sample){cpu=56;gpu=83;net=3.1*1048576;foreach(string s in "Spiel (Beispiel)|38|4300|71,Google Chrome|9|1840|6,Discord|4|420|2,Windows und Dienste|3|2100|1,Steam|2|310|1,VLC media player|1|140|3,Explorer und Taskleiste|1|180|0,Epic Games Launcher|0|260|0".Split(',')){var p=s.Split('|');apps.Add(new Work.App{Key=p[0],Name=p[0],Cpu=double.Parse(p[1]),Memory=long.Parse(p[2])<<20,Gpu=double.Parse(p[3]),Fixed=p[0].StartsWith("Windows"),Shell=p[0].StartsWith("Explorer")});}hover=101;return;}
            Sensors.Cpu();timer.Tick+=delegate{Fetch();};Shown+=delegate{Activate();SetForegroundWindow(Handle);Fetch();var again=new System.Windows.Forms.Timer{Interval=600};again.Tick+=delegate{again.Dispose();Fetch();};again.Start();timer.Start();};
        }
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);int dark=1;DwmSetWindowAttribute(Handle,20,ref dark,4);}
        protected override void Dispose(bool disposing){if(disposing){timer.Dispose();foreach(var b in icons.Values)if(b!=null)b.Dispose();icons.Clear();}base.Dispose(disposing);}
        // Maximized everything grows a little; a wider window gives the space to the names, a higher one shows more programs.
        protected override void OnResize(EventArgs e){base.OnResize(e);if(normal==0||WindowState==FormWindowState.Minimized)return;zoom=WindowState==FormWindowState.Maximized?normal*1.2f:normal;wide=ClientSize.Width/zoom;first=Math.Max(0,Math.Min(first,apps.Count-Rows));Invalidate();}
        int Rows{get{return Math.Max(1,(int)((ClientSize.Height/zoom-Top0-46)/High));}}

        void Fetch(){
            if(WindowState==FormWindowState.Minimized||Interlocked.Exchange(ref busy,1)==1)return;
            ThreadPool.QueueUserWorkItem(delegate{
                List<Work.App> list=null;string error=null;double load=0;try{Flow.Read();}catch(Exception){}try{list=meter.Read();load=Sensors.Cpu()*100;}catch(Exception ex){error=ex.Message;}
                finally{Interlocked.Exchange(ref busy,0);}
                try{BeginInvoke(new Action(delegate{if(error!=null){Say(error);return;}cpu=load;gpu=Flow.Gpu;net=Flow.Down<0?-1:Flow.Down+Math.Max(0,Flow.Up);Take(list);}));}catch(InvalidOperationException){}
            });
        }
        // While the mouse is on the list the order stands still: a line must not move away under a click. The first look has no processor values yet.
        void Take(List<Work.App> list){
            Work.Sort(list,by);
            if(++reads>2&&hover>=100){var order=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);for(int i=0;i<apps.Count;i++)order[apps[i].Key]=i;var kept=new List<Work.App>();var fresh=new List<Work.App>();foreach(var a in list)(order.ContainsKey(a.Key)?kept:fresh).Add(a);kept.Sort(delegate(Work.App a,Work.App b){return order[a.Key].CompareTo(order[b.Key]);});kept.AddRange(fresh);list=kept;}
            apps=list;foreach(string key in new List<string>(state.Keys))if(!list.Exists(delegate(Work.App a){return string.Equals(a.Key,key,StringComparison.OrdinalIgnoreCase);}))state.Remove(key);
            first=Math.Max(0,Math.Min(first,apps.Count-Rows));if(word.Length>0&&(DateTime.Now-told).TotalSeconds>8)word="";Hover(PointToClient(MousePosition));Invalidate();
        }
        void Say(string text){word=text;told=DateTime.Now;Invalidate();}

        // Columns from the right edge: button, graphics, memory, processor.
        float Right0{get{return wide-Left0-18;}}
        RectangleF Column(int i,float y,float h){float r=Right0;return i==2?new RectangleF(r-200,y,70,h):i==1?new RectangleF(r-310,y,90,h):i==0?new RectangleF(r-550,y,210,h):new RectangleF(Left0+62,y,r-550-Left0-80,h);}
        RectangleF Line(int i){return new RectangleF(Left0,Top0+(i-first)*High,wide-2*Left0,High);}
        RectangleF Button(int i){var r=Line(i);return new RectangleF(Right0-110,r.Y+8,110,High-16);}
        RectangleF Other{get{return new RectangleF(wide-Left0-270,ClientSize.Height/zoom-38,270,28);}}
        int At(Point p){float x=p.X/zoom,y=p.Y/zoom;if(Other.Contains(x,y))return 50;for(int i=0;i<4;i++)if(Column(i,Head-4,30).Contains(x,y))return i;for(int i=first;i<Math.Min(apps.Count,first+Rows);i++)if(Line(i).Contains(x,y))return (Button(i).Contains(x,y)?1000:100)+i;return -1;}
        void Hover(Point p){int id=ClientRectangle.Contains(p)?At(p):-1;if(id==hover)return;hover=id;bool hand=id>=0&&id<100||id>=1000&&!apps[id-1000].Fixed;Cursor=hand?Cursors.Hand:Cursors.Default;Invalidate();}
        protected override void OnMouseMove(MouseEventArgs e){Hover(e.Location);}protected override void OnMouseLeave(EventArgs e){hover=-1;Invalidate();}
        protected override void OnMouseWheel(MouseEventArgs e){first=Math.Max(0,Math.Min(apps.Count-Rows,first-Math.Sign(e.Delta)*3));hover=-1;Hover(e.Location);Invalidate();}
        protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.Escape)Close();int step=e.KeyCode==Keys.Down?1:e.KeyCode==Keys.Up?-1:e.KeyCode==Keys.PageDown?Rows:e.KeyCode==Keys.PageUp?-Rows:0;if(step!=0){first=Math.Max(0,Math.Min(apps.Count-Rows,first+step));Invalidate();}}
        protected override void OnMouseClick(MouseEventArgs e){
            int id=At(e.Location);if(id<0||e.Button!=MouseButtons.Left||sample)return;
            if(id==50){try{Process.Start(new ProcessStartInfo("taskmgr.exe"){UseShellExecute=true});}catch(System.ComponentModel.Win32Exception){}return;}
            if(id<4){by=id;first=0;Work.Sort(apps,by);Invalidate();return;}if(id>=1000&&(DateTime.Now-moved).TotalMilliseconds>900)End(apps[id-1000]); // the next line has just moved under the mouse
        }
        void End(Work.App app){
            int now;state.TryGetValue(app.Key,out now);if(app.Fixed||now==1)return;state[app.Key]=1;Invalidate();
            ThreadPool.QueueUserWorkItem(delegate{
                string r;try{r=Work.End(app,now==2);}catch(Exception ex){r=ex.Message;}
                try{BeginInvoke(new Action(delegate{
                    if(r=="?"){state[app.Key]=2;Say(app.Name+" ist noch offen, vielleicht fragt es nach dem Speichern. „Erzwingen“ beendet es ohne Speichern.");}
                    else{state.Remove(app.Key);if(r==null){if(!app.Shell){apps.Remove(app);moved=DateTime.Now;}Say(app.Name+(app.Shell?" wurde neu gestartet":" wurde beendet"));}else Say(app.Name+": "+r);}Fetch();
                }));}catch(InvalidOperationException){}
            });
        }

        Bitmap Sign(Work.App a){
            Bitmap b;if(icons.TryGetValue(a.Key,out b))return b;
            if(!sample&&!a.Fixed||a.Name=="Crystal OS")try{using(var i=Icon.ExtractAssociatedIcon(a.File))b=i.ToBitmap();}catch(ArgumentException){}catch(IOException){}catch(System.ComponentModel.Win32Exception){}
            return icons[a.Key]=b;
        }
        static void Box(Graphics g,RectangleF r,float radius,Color fill){using(var path=Shape.Round(r,radius))using(var b=new SolidBrush(fill))g.FillPath(b,path);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.Clear(Look.Back);g.ScaleTransform(zoom,zoom);
            const string Text1="Segoe UI Variable Text",Bold="Segoe UI Variable Text Semibold";Color card=Color.FromArgb(24,24,26),lit=Color.FromArgb(37,33,28);
            var memory=Pressure();string[] name={"Prozessor","Arbeitsspeicher","Grafik","Netzwerk"},value={Math.Round(cpu)+" %",memory,gpu<0?"–":gpu+" %",Flow.Text(net)};float w=(wide-2*Left0-48)/4;
            for(int i=0;i<4;i++){var r=new RectangleF(Left0+i*(w+16),22,w,82);Box(g,r,12,card);Look.Text(g,name[i],Text1,13,Look.Quiet,new RectangleF(r.X+18,r.Y+12,w-30,20),StringAlignment.Near,false);Look.Text(g,value[i],Text1,22,Look.Light,new RectangleF(r.X+18,r.Y+36,w-30,32),StringAlignment.Near,false);}
            for(int i=0;i<4;i++){var c=Column(i,Head,24);Look.Text(g,columns[i]+(by==i?i==3?"  ↑":"  ↓":""),by==i?Bold:Text1,13,by==i||hover==i?Look.Light:Look.Quiet,c,i==1||i==2?StringAlignment.Far:StringAlignment.Near,false);}
            for(int i=first;i<Math.Min(apps.Count,first+Rows);i++){
                var a=apps[i];var r=Line(i);bool over=hover==100+i||hover==1000+i;int s;state.TryGetValue(a.Key,out s);if(over)Box(g,new RectangleF(r.X,r.Y+1,r.Width,r.Height-2),12,lit);
                var sign=Sign(a);if(sign!=null)g.DrawImage(sign,r.X+20,r.Y+High/2-12,24,24);else{using(var pen=new Pen(Look.Light,1.8f))g.DrawEllipse(pen,r.X+24,r.Y+High/2-8,16,16);}
                Look.Text(g,a.Name,Text1,16,Look.Ink,Column(3,r.Y-1,High),StringAlignment.Near,false);
                var c=Column(0,r.Y,High);float bar=c.Width-60;Box(g,new RectangleF(c.X,r.Y+High/2-2.5f,bar,5),2.5f,Color.FromArgb(52,50,47));float part=(float)Math.Min(1,a.Cpu/100)*bar;if(part>1)Box(g,new RectangleF(c.X,r.Y+High/2-2.5f,Math.Max(5,part),5),2.5f,Look.Light);
                Look.Text(g,(a.Cpu>0&&a.Cpu<9.95?a.Cpu.ToString("0.0",CultureInfo.GetCultureInfo("de-DE")):Math.Round(a.Cpu).ToString())+" %",Text1,15,Look.Ink,new RectangleF(c.Right-56,r.Y-1,56,High),StringAlignment.Far,false);
                Look.Text(g,Work.Size(a.Memory),Text1,15,Look.Soft,Column(1,r.Y-1,High),StringAlignment.Far,false);Look.Text(g,Math.Round(a.Gpu)+" %",Text1,15,Look.Soft,Column(2,r.Y-1,High),StringAlignment.Far,false);
                if(a.Fixed)continue;var b=Button(i);bool strong=over||s==2;string text=s==1?"Moment …":s==2?"Erzwingen":a.Shell?"Neu starten":"Beenden";
                if(strong&&s!=1)Box(g,b,b.Height/2,s==2?Look.Danger:hover==1000+i?Look.Spark:Look.Light);Look.Text(g,text,strong&&s!=1?Bold:Text1,14,strong&&s!=1?Look.Back:Look.Quiet,new RectangleF(b.X,b.Y-1,b.Width,b.Height),StringAlignment.Center,false);
            }
            if(apps.Count>Rows){float h=Rows*High,bar=Math.Max(24,h*Rows/apps.Count),y=Top0+(h-bar)*first/(apps.Count-Rows);using(var pen=new Pen(Color.FromArgb(80,80,87),3){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(pen,wide-12,y+2,wide-12,y+bar-4);}
            if(apps.Count==0)Look.Text(g,"Programme werden gelesen …",Text1,16,Look.Quiet,new RectangleF(0,Top0+60,wide,30),StringAlignment.Center,false);
            Look.Text(g,word,Text1,13.5f,Look.Light,new RectangleF(Left0+18,Other.Y,wide-2*Left0-300,28),StringAlignment.Near,false);Look.Text(g,"Task-Manager von Windows öffnen",Text1,13.5f,hover==50?Look.Light:Look.Quiet,Other,StringAlignment.Far,false);
        }
        [StructLayout(LayoutKind.Sequential)] struct Memory{public uint Size,Load;public ulong All,Free,C,D,E,F,G;}
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory memory);
        string Pressure(){if(sample)return "9,4 von 16 GB";var m=new Memory();m.Size=(uint)Marshal.SizeOf(m);if(!GlobalMemoryStatusEx(ref m))return "–";var de=CultureInfo.GetCultureInfo("de-DE");return ((m.All-m.Free)/1073741824.0).ToString("0.0",de)+" von "+Math.Ceiling(m.All/1073741824.0).ToString("0",de)+" GB";}
    }

    // Ctrl + Shift + Esc opens the own window.
    sealed class TasksKey : IDisposable {
        readonly KeyHook keys;readonly Control post=new Control();bool mine=false;
        public TasksKey(){IntPtr force=post.Handle;keys=new KeyHook(Key);}
        bool Key(int key,bool down){
            if(key!=0x1B)return false;if(!down){bool was=mine;mine=false;return was;}
            if(!KeyHook.Down(0x11)||!KeyHook.Down(0x10)||KeyHook.Down(0x12)||KeyHook.Down(0x5B)||KeyHook.Down(0x5C))return false;
            if(!mine){mine=true;post.BeginInvoke(new Action(Open));}return true;
        }
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);
        public static void Open(){try{AllowSetForegroundWindow(-1);Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--tasks"){UseShellExecute=false});}catch(Exception ex){Note.Log("Task-Manager öffnet nicht: "+ex.Message);}}
        public void Dispose(){keys.Dispose();post.Dispose();}
    }
}
