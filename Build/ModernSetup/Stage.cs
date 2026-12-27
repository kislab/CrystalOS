using System;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DarkCrystal {
    // CrystalOS ring in place of the plain Windows texts while Windows is set up, shuts down or installs updates.
    // It only draws: no buttons, no password, no influence on what Windows does behind it.
    //   --show lock    own lock screen with clock; the first key or click uncovers the Windows sign-in
    //   --show setup   while the answer file is processed (ends with the restart)
    //   --show boot    from the next start until the first logon
    //   --show early   from the request to the sign-out; gives way after twelve seconds, because Windows then lists the programs that hold it up
    //   --show leave   from the sign-out to the shutdown, at most one minute
    //   --show down    during every restart and shutdown, including updates
    //   --show standby  waits, already loaded, on the secure desktop, so that nothing of Windows shows before the ring
    //   --service      starts the last ones on the secure desktop
    sealed class Stage : Form {
        string mode;readonly string capture;readonly float zoom;readonly int left,top;
        readonly Stopwatch clock=Stopwatch.StartNew();readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
        bool updates;readonly string user=UserName();int frame=0;
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        protected override bool ShowWithoutActivation{get{return true;}}
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x8;return p;}} // no activation, no taskbar button, topmost
        Stage(string mode,string capture){
            this.mode=mode;this.capture=capture;updates=!FirstStart&&(mode=="updates"||(mode=="down"||mode=="leave"||mode=="early"||mode=="standby")&&UpdatesPending());
            if(mode=="standby"){askedFor=Signal("early");locked=Signal("lock");timer.Interval=100;}
            FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;ShowInTaskbar=false;
            BackColor=Look.Back;DoubleBuffered=true;Text="CrystalOS";
            Rectangle area=capture!=null?new Rectangle(0,0,1600,900):Screen.PrimaryScreen.Bounds;Bounds=area;
            zoom=Math.Max(.6f,Math.Min(area.Width/1230f,area.Height/690f));left=(int)((area.Width-960*zoom)/2);top=(int)((area.Height-600*zoom)/2);
            timer.Interval=66;timer.Tick+=Tick;timer.Start();
        }
        // Windows keeps the keyboard. Only the time of the last input is compared, never which key it was.
        [StructLayout(LayoutKind.Sequential)] struct LastInput{public uint cb,time;}
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);
        [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
        uint firstInput=0;Point firstMouse;
        static uint InputTime(){var i=new LastInput();i.cb=8;return GetLastInputInfo(ref i)?i.time:0;}
        void LockTick(){
            bool secure=OnSecureDesktop();
            if(GetSystemMetrics(0x2000)!=0){updates=!FirstStart&&UpdatesPending();mode="leave";clock.Reset();clock.Start();Invalidate();return;}
            if(seen<0){if(secure){seen=clock.ElapsedMilliseconds;firstInput=InputTime();firstMouse=Cursor.Position;}else if(clock.Elapsed.TotalSeconds>30)Close();return;}
            if(!secure){Close();return;} // unlocked
            if(clock.ElapsedMilliseconds-seen<900){firstInput=InputTime();firstMouse=Cursor.Position;return;}
            uint now=InputTime();
            if(now!=firstInput){
                firstInput=now;Point p=Cursor.Position;bool moved=p!=firstMouse;
                // A slightly moved mouse does not open the sign-in, a key or a click does.
                if(!moved||Math.Abs(p.X-firstMouse.X)+Math.Abs(p.Y-firstMouse.Y)>160)Uncover();
            }
            if(frame%15==0)Invalidate();
        }
        void Uncover(){keybd_event(0x11,0,0,UIntPtr.Zero);keybd_event(0x11,0,2,UIntPtr.Zero);Close();} // Ctrl also lifts the picture page of Windows
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(mode=="lock"&&capture==null)Uncover();}
        internal static string UserName(){
            try{using(var k=Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Authentication\\LogonUI")){
                string name=k==null?null:k.GetValue("LastLoggedOnDisplayName") as string;if(string.IsNullOrEmpty(name)&&k!=null)name=k.GetValue("LastLoggedOnUser") as string;
                return name==null?"":name.Substring(name.LastIndexOf('\\')+1);
            }}catch(Exception){return "";}
        }
        void PaintLock(Graphics g,float pulse){
            const float mx=480,my=250,mr=196;var german=new System.Globalization.CultureInfo("de-DE");DateTime now=DateTime.Now;
            Look.SparkRing(g,mx,my,mr,now.Second/60f+.001f,1,Look.Light,pulse); // the spark is the second hand
            Look.Text(g,now.ToString("HH:mm"),"Segoe UI Light",92,Look.Ink,new RectangleF(mx-mr,my-86,mr*2,120),StringAlignment.Center,false);
            Look.Text(g,now.ToString("dddd, d. MMMM",german),"Segoe UI",18,Look.Soft,new RectangleF(mx-mr,my+42,mr*2,30),StringAlignment.Center,false);
            Look.Text(g,user,"Segoe UI Semibold",22,Look.Ink,new RectangleF(180,484,600,32),StringAlignment.Center,false);
            Look.Text(g,"Zum Anmelden klicken oder eine Taste drücken","Segoe UI",15,Look.Quiet,new RectangleF(180,518,600,28),StringAlignment.Center,false);
        }
        // Windows asks all windows to close when a session ends. This ring stays until the very end instead,
        // and a waiting or locked one takes the message as the earliest sign of the restart.
        protected override void WndProc(ref Message m){
            if(m.Msg==0x11){m.Result=new IntPtr(1);return;}
            if(m.Msg==0x16){Note("end session "+m.WParam+" "+m.LParam+" "+mode);
                // Windows ends this program as soon as it answers. The service starts CrystalBegin.exe; until that is visible, this ring stays.
                if(m.WParam!=IntPtr.Zero&&mode=="standby"&&phase==3){Signal("ending").Set();for(int i=0;i<15;i++){
                    IntPtr next=FindWindow("CrystalRing",null);if(next!=IntPtr.Zero&&IsWindowVisible(next)){Thread.Sleep(150);break;}
                    OnTop();Refresh();Thread.Sleep(50);
                }}
                Note("end session answered");
                m.Result=IntPtr.Zero;return;
            }
            base.WndProc(ref m);
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string kind,string title);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        // The window waits on the secure desktop; the time only counts once Windows switches to it.
        long seen=-1;
        [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr item,int index,System.Text.StringBuilder text,int size,out int needed);
        static bool OnSecureDesktop(){
            IntPtr desktop=OpenInputDesktop(0,false,1);if(desktop==IntPtr.Zero)return false;
            var name=new System.Text.StringBuilder(64);int needed;bool ok=GetUserObjectInformation(desktop,2,name,128,out needed);CloseDesktop(desktop);return ok&&name.ToString()=="Winlogon";
        }
        // Until the first logon Windows is still being set up, whatever its restarts are called.
        internal static bool FirstStart{get{return File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"State\\FirstStart.txt"));}}
        internal static EventWaitHandle Signal(string name){return new EventWaitHandle(false,EventResetMode.AutoReset,"Global\\CrystalStage."+name);}
        // Standby: while the user works, a dark window already lies on the secure desktop. When Windows switches there,
        // it turns into the ring if a restart was requested, and otherwise leaves at once (Ctrl+Alt+Del, sign-in).
        EventWaitHandle askedFor,locked;int phase=0;long since=0; // 0 hidden, 1 ready, 2 undecided, 3 ring
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        protected override void SetVisibleCore(bool value){if(mode=="standby"&&phase==0&&!IsHandleCreated){CreateHandle();value=false;}base.SetVisibleCore(value);}
        // Measurements for tests only (compiler switch RINGLOG).
        [Conditional("RINGLOG")] internal static void Note(string text){try{File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Logs\\Ring-Messung.log"),DateTime.Now.ToString("HH:mm:ss.fff")+" "+text+Environment.NewLine);}catch(Exception){}}
        void OnTop(){SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);}
        void Ready(int next){Note("phase "+next+" ending "+GetSystemMetrics(0x2000)+" state "+byState);phase=next;since=clock.ElapsedMilliseconds;timer.Interval=next==3?66:next==2?30:50;if(next==0)Hide();else{if(!Visible)Show();SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);Invalidate();}}
        void StandbyTick(){
            bool secure=OnSecureDesktop();long time=clock.ElapsedMilliseconds-since;
            // The shutdown state of the session is known seconds before the event log reports the restart.
            bool ending=GetSystemMetrics(0x2000)!=0;
            if(phase>=2)Note("p"+phase+" t"+time+" secure "+secure+" ending "+ending+" user "+LoggedOn()+" lock "+holding);
            // Windows puts its own page on top right after the switch. A lock screen must be able to take over.
            if(phase==3&&secure||phase==2&&!holding)OnTop();
            if(ending&&secure&&phase!=3&&!gaveWay){byState=true;updates=!FirstStart&&UpdatesPending();Ready(3);return;}
            if(!ending)gaveWay=false;
            if(phase==3&&byState&&!ending){byState=false;Ready(0);return;} // only signed out
            if(askedFor.WaitOne(0)){byState=false;updates=!FirstStart&&UpdatesPending();Ready(3);return;}
            if(phase==3){if(time>12000&&secure||time>900000){gaveWay=true;Ready(0);}else Invalidate();return;} // then Windows lists the programs that hold it up
            if(!secure){if(phase!=1&&LoggedOn()){locked.WaitOne(0);Ready(1);}return;}
            if(phase==1){holding=false;Ready(2);return;}
            if(phase==2&&locked.WaitOne(0))holding=true;
            if(phase==2&&time>(holding?2500:900))Ready(0);
        }
        bool byState=false,gaveWay=false;
        [DllImport("kernel32.dll")] static extern bool SetProcessShutdownParameters(uint level,uint flags);
        bool holding=false; // a lock was reported: the lock screen follows
        // Right after the start: the second half of an update is still to come.
        internal static bool Finishing(){foreach(string key in new[]{"PackagesPending","RebootInProgress","RebootPending"})try{using(var k=Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Component Based Servicing\\"+key))if(k!=null)return true;}catch(Exception){}return false;}
        internal static bool UpdatesPending(){
            foreach(string key in new[]{"Component Based Servicing\\RebootPending","WindowsUpdate\\Auto Update\\RebootRequired"})
                try{using(var k=Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\"+key))if(k!=null)return true;}catch(Exception){}
            return false;
        }
        static bool LoggedOn(){foreach(string name in new[]{"userinit","explorer","DarkCrystalWelcome"}){var all=Process.GetProcessesByName(name);foreach(var p in all)p.Dispose();if(all.Length>0)return true;}return false;}
        void Tick(object sender,EventArgs e){
            frame++;if(mode=="standby"&&capture==null){StandbyTick();return;}
            if(capture!=null){if(frame==20){using(var b=new Bitmap(Width,Height)){DrawToBitmap(b,new Rectangle(0,0,Width,Height));b.Save(capture,System.Drawing.Imaging.ImageFormat.Png);}Close();}Invalidate();return;}
            if(frame%6==0)SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);
            // Never stays in the way: gone with the first logon, and after a fixed time in any case.
            if(mode=="boot"&&frame%4==0&&LoggedOn()&&!OnSecureDesktop()||mode=="begin"&&frame%4==0&&LoggedOn()) // on the secure desktop the ring also covers the preparation of the account
               {Close();return;}
            if(mode=="lock"){LockTick();return;}
            if(mode=="early"){if(seen<0&&frame%3==0&&OnSecureDesktop())seen=clock.ElapsedMilliseconds;if(seen>=0&&clock.ElapsedMilliseconds-seen>12000||clock.Elapsed.TotalMinutes>15)Close();else Invalidate();return;}
            if(mode!="boot"&&mode!="setup"&&mode!="begin"&&clock.Elapsed.TotalSeconds>20&&frame%8==0&&LoggedOn()){Close();return;}
            if(clock.Elapsed.TotalMinutes>(mode=="boot"?8:mode=="leave"?1:mode=="begin"||mode=="setup"?20:60)){Close();return;}
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);Graphics g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.Clear(Look.Back);if(mode=="standby"&&phase!=3)return;g.TranslateTransform(left,top);g.ScaleTransform(zoom,zoom);
            long now=Environment.TickCount&0x7FFFFFFF;float pulse=.5f+.5f*(float)Math.Sin(now%3600/3600.0*2*Math.PI); // one clock for all, so a change of windows is not visible
            if(mode!="lock")Look.SparkRing(g,480,236,156,now%4200/4200f,.34f,Look.Light,pulse);
            if(mode=="lock"){PaintLock(g,.5f);return;}
            bool down=!FirstStart&&(mode=="down"||mode=="leave"||mode=="early"||mode=="updates"||mode=="standby");
            const float mx=480,my=236,mr=156;string word=updates?"Updates":down?"Bis gleich":"Moment",heading=updates?"Updates werden eingerichtet":down?"Windows wird beendet":"Windows wird eingerichtet";
            Look.Text(g,word,"Segoe UI Light",word.Length>8?44:50,Look.Ink,new RectangleF(mx-mr,my-mr-4,mr*2,mr*2),StringAlignment.Center,false);
            Look.Text(g,heading,"Segoe UI Semibold",22,Look.Ink,new RectangleF(180,446,600,32),StringAlignment.Center,false);
            Look.Text(g,"Bitte eingeschaltet lassen.","Segoe UI",16,Look.Quiet,new RectangleF(180,482,600,28),StringAlignment.Center,false);
        }
        internal const int Done=7; // ended by itself, not by Windows
        public static int Main(string[] args){
            string mode=args.Length>1&&args[0]=="--show"?args[1]:"";
            if(args.Length>0&&args[0]=="--service"){ServiceBase.Run(new StageService());return 0;}
            if(mode!="begin"&&mode!="setup"&&mode!="boot"&&mode!="down"&&mode!="leave"&&mode!="early"&&mode!="lock"&&mode!="updates"&&mode!="standby")return 2;
            SetProcessDPIAware();SetProcessShutdownParameters(0x100,1); // Windows asks this program last
            Application.Run(new Stage(mode,args.Length>3&&args[2]=="--capture"?Path.GetFullPath(args[3]):null));return Done;
        }
    }
    sealed class StageService : ServiceBase {
        readonly string flag=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"State\\FirstStart.txt");
        public StageService(){
            ServiceName="CrystalStage";CanStop=true;CanHandleSessionChangeEvent=true;
            // Pre-shutdown arrives after the user is signed out and before updates are installed. The class has no property for it.
            var field=typeof(ServiceBase).GetField("acceptedCommands",BindingFlags.Instance|BindingFlags.NonPublic);
            if(field!=null)field.SetValue(this,(int)field.GetValue(this)|0x100);
        }
        // From the end of the session on Windows ends every ring in turn, and reports the sign-out only afterwards.
        // Two rings are therefore kept until the last one takes over: whichever ends, another one is on the screen.
        void Keep(){
            var ending=Stage.Signal("ending");
            while(true){
                ending.WaitOne();if(File.Exists(flag))continue;signedOut=false;
                var rings=new IntPtr[2];long since=clock.ElapsedMilliseconds;
                while(clock.ElapsedMilliseconds-since<20000&&!last&&!signedOut){
                    for(int i=0;i<2;i++)if(rings[i]==IntPtr.Zero||WaitForSingleObject(rings[i],0)==0){if(rings[i]!=IntPtr.Zero)CloseHandle(rings[i]);rings[i]=IntPtr.Zero;Launch("leave",out rings[i]);Stage.Note("ring "+i+" started "+(rings[i]!=IntPtr.Zero));}
                    Thread.Sleep(20);
                }
                if(signedOut)Clear("CrystalBegin");
                foreach(IntPtr ring in rings)if(ring!=IntPtr.Zero)CloseHandle(ring);
            }
        }
        // Only signed out: Windows also ends the first lock screens. The one that stays replaces the rings of the sign-out.
        void LockAfterSignOut(){
            for(long since=clock.ElapsedMilliseconds;clock.ElapsedMilliseconds-since<15000&&!last;){
                IntPtr process;Launch("lock",out process);if(process==IntPtr.Zero){Thread.Sleep(100);continue;}
                uint code=0;bool stays=WaitForSingleObject(process,800)!=0;if(!stays)GetExitCodeProcess(process,out code);CloseHandle(process);
                Stage.Note("lock "+stays+" "+code);if(stays||code==Stage.Done)break;
            }
            signedOut=true;
        }
        static void Clear(string name){foreach(var p in Process.GetProcessesByName(name))using(p)try{p.Kill();}catch(Exception){}}
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process,out uint code);
        bool Asked(){return asked!=long.MinValue&&clock.ElapsedMilliseconds-asked<600000;}
        volatile bool last=false,signedOut=false;
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle,uint time);
        EventLogWatcher watcher;long asked=long.MinValue;readonly Stopwatch clock=Stopwatch.StartNew();
        // 1074: a restart or shutdown was requested, 1075: it was cancelled.
        void Watch(){
            try{
                watcher=new EventLogWatcher(new EventLogQuery("System",PathType.LogName,"*[System[(EventID=1074 or EventID=1075)]]"));
                watcher.EventRecordWritten+=delegate(object s,EventRecordWrittenEventArgs e){if(e.EventRecord!=null)using(e.EventRecord)if(e.EventRecord.Id==1074){Stage.Note("event 1074");asked=clock.ElapsedMilliseconds;if(!File.Exists(flag)){if(Waiting())early.Set();else Launch("early");}}else{asked=long.MinValue;Clear();LaunchSoon("standby");}};watcher.Enabled=true;
            }catch(Exception){} // without the log the ring simply appears a little later
        }
        readonly EventWaitHandle early=Stage.Signal("early"),locked=Stage.Signal("lock");
        static bool Waiting(){return standby!=0&&Alive(standby);}
        static int standby=0;
        static bool Alive(int id){try{using(var p=Process.GetProcessById(id))return !p.HasExited&&p.ProcessName=="CrystalStage";}catch(Exception){return false;}}
        // Restart cancelled: nothing may stay on the sign-in screen.
        // During the setup CrystalBegin.exe also waits for the Windows program and has to stay.
        void Clear(){
            if(!File.Exists(flag))Clear("CrystalBegin");
            using(var self=Process.GetCurrentProcess())foreach(var p in Process.GetProcessesByName(self.ProcessName))using(p)if(p.Id!=self.Id)try{p.Kill();}catch(Exception){}
        }
        protected override void OnSessionChange(SessionChangeDescription change){
            if(change.Reason==SessionChangeReason.SessionLock){locked.Set();Launch("lock");return;}
            if(change.Reason==SessionChangeReason.SessionLogon){if(!Waiting())LaunchSoon("standby");return;}
            if(!File.Exists(flag)&&change.Reason==SessionChangeReason.SessionLogoff){if(!Asked()){var thread=new Thread(LockAfterSignOut);thread.IsBackground=true;thread.Start();}}
        }
        protected override void OnStart(string[] args){
            Watch();var keep=new Thread(Keep);keep.IsBackground=true;keep.Start();if(!File.Exists(flag))LaunchSoon("standby");
            if(!File.Exists(flag)){if(!AutoLogon())LaunchSoon("lock");else if(Stage.Finishing())LaunchSoon("updates");return;} // Windows finishes updates before it signs in by itself
            // Only until the first logon; the setup script removes the marker there.
            LaunchSoon("boot");
        }
        static void LaunchSoon(string mode){var thread=new Thread(delegate(){for(int i=0;i<60&&!Launch(mode);i++)Thread.Sleep(500);});thread.IsBackground=true;thread.Start();}
        static bool AutoLogon(){try{using(var k=Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Winlogon"))return k!=null&&Convert.ToString(k.GetValue("AutoAdminLogon"))=="1";}catch(Exception){return true;}}
        protected override void OnCustomCommand(int command){if(command==0xF){last=true;Launch("down");Stop();}} // stopped at once, so the shutdown is not delayed
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct StartupInfo{public int cb;public string reserved,desktop,title;public int x,y,xs,ys,xc,yc,fill,flags;public short show,cb2;public IntPtr p2,i,o,e;}
        [StructLayout(LayoutKind.Sequential)] struct ProcessInfo{public IntPtr process,thread;public int pid,tid;}
        [DllImport("kernel32.dll")] static extern uint WTSGetActiveConsoleSessionId();
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("advapi32.dll",SetLastError=true)] static extern bool OpenProcessToken(IntPtr process,uint access,out IntPtr token);
        [DllImport("advapi32.dll",SetLastError=true)] static extern bool DuplicateTokenEx(IntPtr token,uint access,IntPtr attributes,int level,int type,out IntPtr copy);
        [DllImport("advapi32.dll",SetLastError=true)] static extern bool SetTokenInformation(IntPtr token,int kind,ref uint value,int size);
        [DllImport("advapi32.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern bool CreateProcessAsUser(IntPtr token,string file,string command,IntPtr a,IntPtr b,bool inherit,uint flags,IntPtr environment,string folder,ref StartupInfo start,out ProcessInfo info);
        static bool Launch(string mode){IntPtr process;bool ok=Launch(mode,out process);if(process!=IntPtr.Zero)CloseHandle(process);return ok;}
        static bool Launch(string mode,out IntPtr process){
            process=IntPtr.Zero;
            IntPtr token=IntPtr.Zero,copy=IntPtr.Zero;int error=0;bool ok=false;
            try{
                uint session=WTSGetActiveConsoleSessionId();if(session==0xFFFFFFFF)return false;
                using(var self=Process.GetCurrentProcess())if(!OpenProcessToken(self.Handle,0xF01FF,out token)){error=Marshal.GetLastWin32Error();return false;}
                if(!DuplicateTokenEx(token,0xF01FF,IntPtr.Zero,2,1,out copy)||!SetTokenInformation(copy,12,ref session,4)){error=Marshal.GetLastWin32Error();return false;}
                string file=Assembly.GetExecutingAssembly().Location,arguments="--show "+mode;
                if(mode=="leave"||mode=="down"||mode=="updates"){ // the native ring is there at once, even while Windows closes everything
                    file=Path.Combine(Path.GetDirectoryName(file),"CrystalBegin.exe");
                    arguments="--ring "+(mode=="leave"?"60":mode=="updates"?"1200":"3600")+(File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"State\\FirstStart.txt"))?" \"Moment\" \"Windows wird eingerichtet\"":mode=="updates"||Stage.UpdatesPending()?" \"Updates\" \"Updates werden eingerichtet\"":" \"Bis gleich\" \"Windows wird beendet\"");
                }
                var start=new StartupInfo();start.cb=Marshal.SizeOf(typeof(StartupInfo));start.desktop="winsta0\\Winlogon";ProcessInfo info;
                ok=CreateProcessAsUser(copy,file,"\""+file+"\" "+arguments,IntPtr.Zero,IntPtr.Zero,false,0,IntPtr.Zero,Path.GetDirectoryName(file),ref start,out info);
                if(ok){if(mode=="standby")standby=info.pid;process=info.process;CloseHandle(info.thread);}else error=Marshal.GetLastWin32Error();
                return ok;
            }finally{
                if(token!=IntPtr.Zero)CloseHandle(token);if(copy!=IntPtr.Zero)CloseHandle(copy);
                lock(typeof(StageService))try{File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Logs\\Anzeige.log"),DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+" "+mode+(ok?" gestartet":" Fehler "+error)+Environment.NewLine);}catch(Exception){}
            }
        }
    }
}
