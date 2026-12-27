using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DarkCrystal {
    // Plain words for secondary actions, one filled pill for the main one.
    sealed class QuietButton : Button {
        public bool Primary;public StringAlignment Side=StringAlignment.Near;public float Zoom=1;
        bool hover,down;
        public QuietButton(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);Cursor=Cursors.Hand;}
        protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
        protected override void OnMouseLeave(EventArgs e){hover=down=false;Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e){down=true;Invalidate();base.OnMouseDown(e);}
        protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
        protected override void OnPaint(PaintEventArgs e){
            Graphics g=e.Graphics;g.Clear(Look.Back);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.ScaleTransform(Zoom,Zoom);
            float w=Width/Zoom,h=Height/Zoom;bool focus=Focused&&ShowFocusCues;
            if(Primary){
                Color fill=down?Look.Blend(Look.Light,Look.Back,.18f):hover?Look.Spark:Look.Light;float d=h-3;
                using(var path=new GraphicsPath()){path.AddArc(1.5f,1.5f,d,d,90,180);path.AddArc(w-d-1.5f,1.5f,d,d,270,180);path.CloseFigure();
                    using(var brush=new SolidBrush(fill))g.FillPath(brush,path);if(focus)using(var pen=new Pen(Look.Spark,2))g.DrawPath(pen,path);}
                Look.Text(g,Text,"Segoe UI Semibold",15,Look.Back,new RectangleF(0,0,w,h),StringAlignment.Center,false);
            }else{
                Look.Text(g,Text,"Segoe UI",15,down||hover?Look.Light:Look.Soft,new RectangleF(0,0,w,h),Side,false);
                if(focus){float x=Side==StringAlignment.Far?w-34:0;using(var pen=new Pen(Look.Light,1.5f))g.DrawLine(pen,x,h-7,x+34,h-7);}
            }
        }
    }
    sealed class AppRow {public string Name,State;public bool Setting;}

    public sealed partial class Welcome : Form {
        readonly string root=AppDomain.CurrentDomain.BaseDirectory;
        readonly bool preview;
        readonly string capture,sample;
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
        readonly Stopwatch elapsed=Stopwatch.StartNew(),clock=Stopwatch.StartNew();
        readonly JavaScriptSerializer json=new JavaScriptSerializer();
        readonly object logLock=new object();
        List<AppRow> apps=new List<AppRow>();
        Process worker;
        string title="Einrichtung wird gestartet",detail="Programme und Berechtigungen werden geprüft.",phase="Running";
        int completed=0,total=13,frame=0;
        float shown=0,zoom=1,dpi=1;
        bool full=true;              // full screen only for the restart, otherwise a maximized window
        bool allowClose=false,exited=false;
        bool showLog=false;int hover=-1;
        readonly HashSet<string> dropped=new HashSet<string>();
        List<string[]> log=new List<string[]>(); // time, title, detail
        int left=0,top=0;            // the 960 x 600 layout sits in the middle of the full screen
        long completeAt=long.MinValue;          // the script restarts Windows ten seconds after reporting success
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint state);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
        DateTime started=DateTime.UtcNow;
        readonly QuietButton desktop=new QuietButton(),logs=new QuietButton(),retry=new QuietButton(),folder=new QuietButton();

        public Welcome(bool isPreview,string screenshot,string state){
            preview=isPreview;capture=screenshot;sample=state;
            Text="Crystal OS 11 · Einrichtung";
            ShowIcon=false;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;TopMost=!preview;
            BackColor=Look.Back;DoubleBuffered=true;KeyPreview=true;MaximizeBox=true;MinimizeBox=true;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))dpi=capture!=null?1:g.DpiX/96f;
            Rectangle area=capture!=null?new Rectangle(0,0,1600,900):Screen.PrimaryScreen.Bounds;
            MakeButton(logs,"Protokoll",delegate{showLog=!showLog;hover=-1;Cursor=Cursors.Default;ReadLog();logs.Text=showLog?"Programme":"Protokoll";folder.Visible=showLog;logs.Invalidate();Invalidate();});
            MakeButton(folder,"Ordner öffnen",delegate{if(!preview){Process.Start(new ProcessStartInfo("explorer.exe","\""+Path.Combine(root,"Logs")+"\""){UseShellExecute=true});WindowState=FormWindowState.Minimized;}});
            MakeButton(retry,"Erneut versuchen",delegate{if(exited&&!preview){retry.Visible=false;asked=begun=false;}});retry.Visible=false;
            MakeButton(desktop,"Desktop anzeigen",delegate{if(choosing)CloseChoose();else if(exited||preview){allowClose=true;Close();}else{WindowState=FormWindowState.Minimized;}});
            folder.Visible=false;desktop.Side=StringAlignment.Far;
            MakeChoose();MakeWlan();LoadSkip();
            Bounds=area;if(capture==null)SetFull(false);else Arrange();Resize+=delegate{Arrange();};
            KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Escape){if(choosing){if(clock.ElapsedMilliseconds-escaped>1500)CloseChoose();}else if(capture==null&&clock.ElapsedMilliseconds-escaped>1500)WindowState=FormWindowState.Minimized;e.Handled=true;}};
            // A Windows restart must never be held up by this window.
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(e.CloseReason==CloseReason.WindowsShutDown)return;if(!allowClose&&!exited&&!preview){e.Cancel=true;WindowState=FormWindowState.Minimized;}};
            LoadApps();
            Shown+=delegate{if(preview)ShowSample();};
            timer.Interval=66;timer.Tick+=Tick;timer.Start(); // calm motion, leaves the CPU to the installers
        }
        void MakeButton(QuietButton button,string text,EventHandler action){button.Text=text;button.Zoom=zoom;button.Click+=action;Controls.Add(button);}
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);int dark=1;try{DwmSetWindowAttribute(Handle,20,ref dark,4);if(!preview&&!drawn)DwmSetWindowAttribute(Handle,13,ref dark,4);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}}
        // Follows the display scaling and the window size, but never grows beyond the window.
        void Arrange(){
            if(WindowState==FormWindowState.Minimized||ClientSize.Width<200||ClientSize.Height<150)return;
            zoom=Math.Max(.4f,Math.Min(dpi*1.3f,Math.Min(ClientSize.Width/1100f,ClientSize.Height/650f)));
            left=(int)((ClientSize.Width-960*zoom)/2);top=(int)((ClientSize.Height-600*zoom)/2);
            foreach(var button in new[]{logs,pointers,retry,folder,desktop})button.Zoom=zoom;PlaceButtons();ArrangeWlan();Invalidate(true);
        }
        void SetFull(bool on){
            full=on;SuspendLayout();
            if(on){WindowState=FormWindowState.Normal;FormBorderStyle=FormBorderStyle.None;Bounds=Screen.PrimaryScreen.Bounds;}
            else{FormBorderStyle=FormBorderStyle.Sizable;MinimumSize=new Size(720,480);WindowState=FormWindowState.Maximized;}
            ResumeLayout();Arrange();
        }
        void PlaceButtons(){
            int y=top+(int)(524*zoom),h=(int)(44*zoom);
            logs.SetBounds(left+(int)(48*zoom),y,(int)(80*zoom),h);pointers.SetBounds(left+(int)(150*zoom),y,(int)(150*zoom),h);retry.SetBounds(left+(int)(320*zoom),y,(int)(130*zoom),h);folder.SetBounds(left+(int)(470*zoom),y,(int)(120*zoom),h);
            int width=(int)((desktop.Primary?170:130)*zoom);desktop.SetBounds(left+(int)(912*zoom)-width,y,width,h);
        }
        // Stays in front of installers for the whole setup. "Desktop anzeigen" minimizes it on purpose.
        // Windows also opens its start menu at the first logon, on top of every other window.
        long sorted=-10000;  // rows just changed places: a click meant for the row before must not skip another program
        long escaped=-10000; // the own Escape below must not minimize this window
        void KeepInFront(){
            if(preview||wlan&&wlanDenied||exited&&phase!="Complete"||WindowState==FormWindowState.Minimized)return;
            SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13); // topmost, without moving, sizing or taking the focus
            IntPtr front=GetForegroundWindow();if(front==IntPtr.Zero||front==Handle)return;
            uint id;GetWindowThreadProcessId(front,out id);string name="";
            try{using(var process=Process.GetProcessById((int)id))name=process.ProcessName;}catch(ArgumentException){}catch(InvalidOperationException){}
            if(name=="StartMenuExperienceHost"||name=="SearchHost"){escaped=clock.ElapsedMilliseconds;keybd_event(0x1B,0,0,UIntPtr.Zero);keybd_event(0x1B,0,2,UIntPtr.Zero);Activate();}
        }
        // Programs can be skipped as long as they are not finished. Settings are mandatory.
        // The line of the pointers opens the choice, at any time.
        bool CanChoose(int i){return i>=0&&i<apps.Count&&apps[i].Setting&&apps[i].Name=="Mauszeiger"&&!showLog&&phase!="Complete";}
        bool CanSkip(int i){return i>=0&&i<apps.Count&&!apps[i].Setting&&!exited&&phase=="Running"&&!showLog&&(apps[i].State=="Waiting"||apps[i].State=="Running"&&!dropped.Contains(apps[i].Name));}
        float Pitch{get{return apps.Count>1?Math.Min(33,430f/(apps.Count-1)):33;}} // rows shrink a little when more are added
        int RowAt(Point p){
            float x=(p.X-left)/zoom,y=(p.Y-top)/zoom;if(x<540||x>916)return -1;
            int i=(int)Math.Floor((y-60)/Pitch+.5f);return CanSkip(i)||CanChoose(i)?i:-1;
        }
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(wlan){int at=WlanAt(e.Location);if(at!=wlanHover){wlanHover=at;Cursor=at>=0?Cursors.Hand:Cursors.Default;Invalidate();}return;}if(choosing){ChooseMove(e.Location);return;}int row=RowAt(e.Location);if(row!=hover){hover=row;Cursor=row>=0?Cursors.Hand:Cursors.Default;Invalidate();}}
        protected override void OnMouseClick(MouseEventArgs e){
            base.OnMouseClick(e);if(wlan){if(e.Button==MouseButtons.Left)Pick(WlanAt(e.Location));return;}if(choosing){if(e.Button==MouseButtons.Left)ChooseClick(e.Location);return;}int row=e.Button==MouseButtons.Left&&clock.ElapsedMilliseconds-sorted>700?RowAt(e.Location):-1;if(row<0)return;if(CanChoose(row)){OpenChoose();return;}
            string name=apps[row].Name;if(!dropped.Remove(name))dropped.Add(name);
            Log((dropped.Contains(name)?"Überspringen: ":"Doch installieren: ")+name);SaveSkip();Invalidate();
        }
        string SkipFile{get{return Path.Combine(root,"State","Skip.txt");}}
        void LoadSkip(){if(preview)return;try{if(File.Exists(SkipFile))foreach(string name in File.ReadAllLines(SkipFile,Encoding.UTF8))if(name.Length>0)dropped.Add(name);}catch(IOException){}catch(UnauthorizedAccessException){}}
        void SaveSkip(){
            if(preview)return;
            for(int i=0;i<10;i++)try{File.WriteAllLines(SkipFile,dropped,new UTF8Encoding(false));return;}catch(IOException){Thread.Sleep(30);}catch(UnauthorizedAccessException ex){Log(ex.Message);return;}
        }
        void ReadLog(){
            if(preview)return;
            try{using(var stream=new FileStream(Path.Combine(root,"Logs","Ablauf.log"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(stream.Length>65536)stream.Seek(-65536,SeekOrigin.End);
                using(var reader=new StreamReader(stream,Encoding.UTF8))ParseLog(reader.ReadToEnd());
            }}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void ParseLog(string text){
            var next=new List<string[]>();
            foreach(string line in text.Split('\n')){
                string value=line.Trim('\r','\uFEFF',' ');if(value.Length<11||value[2]!=':'||value[5]!=':')continue;
                string rest=value.Substring(8).Trim();int cut=rest.IndexOf(" — ");string head=cut<0?rest:rest.Substring(0,cut),info=cut<0?"":rest.Substring(cut+3);
                info=info=="Installed"?"Fertig installiert.":info=="AlreadyInstalled"?"Ist schon installiert.":info.StartsWith("Skipped: ")?info.Substring(9)+".":info.StartsWith("NeedsAttention: ")?"Offen: "+info.Substring(16):info;
                // Repeated messages and running times replace the previous line instead of filling the list.
                if(next.Count>0&&next[next.Count-1][1]==head&&!info.StartsWith("Offen"))next.RemoveAt(next.Count-1);
                next.Add(new[]{value.Substring(0,8),head,info});
            }
            log=next;
        }
        void DrawLog(Graphics g,float pulse){
            const int rows=12;int first=Math.Max(0,log.Count-rows);
            if(log.Count==0)Look.Text(g,"Noch keine Einträge","Segoe UI",15,Look.Quiet,new RectangleF(560,46,352,28),StringAlignment.Near,false);
            for(int i=first;i<log.Count;i++){
                float y=46+(i-first)*37.5f;bool last=i==log.Count-1&&!exited,fail=log[i][2].StartsWith("Offen");
                if(last)Look.Glow(g,560,y+11,30,Look.Light,.50f+.14f*pulse);
                Look.Dot(g,560,y+11,last?4.5f:3,fail?Look.Danger:last?Look.Spark:Color.FromArgb(110,108,104));
                Look.Text(g,log[i][1],last?"Segoe UI Semibold":"Segoe UI",15,fail?Look.Danger:last?Look.Ink:Look.Soft,new RectangleF(580,y,262,22),StringAlignment.Near,false);
                Look.Text(g,log[i][0],"Segoe UI",13,Color.FromArgb(140,140,147),new RectangleF(842,y,70,22),StringAlignment.Far,false);
                Look.Text(g,log[i][2],"Segoe UI",13,Look.Quiet,new RectangleF(580,y+18,332,18),StringAlignment.Near,false);
            }
        }
        void Finish(){exited=true;ChooseButtons();}
        void LoadApps(){
            apps=new List<AppRow>();
            try{
                string path=Path.Combine(root,"Apps.json");
                if(File.Exists(path)){var order=new List<KeyValuePair<int,AppRow>>();int n=0;foreach(object item in json.Deserialize<object[]>(File.ReadAllText(path,Encoding.UTF8))){var one=(Dictionary<string,object>)item;object place;order.Add(new KeyValuePair<int,AppRow>((one.TryGetValue("Order",out place)?Convert.ToInt32(place):50)*1000+n++,new AppRow{Name=Convert.ToString(one["Name"]),State="Waiting"}));}order.Sort(delegate(KeyValuePair<int,AppRow> x,KeyValuePair<int,AppRow> y){return x.Key.CompareTo(y.Key);});foreach(var one in order)apps.Add(one.Value);}
            }catch(Exception ex){apps.Clear();Log("Programmliste nicht lesbar: "+ex.Message);}
            if(apps.Count>0){ // the same rows as in Install-All.ps1, already before its first report
                int at=0;foreach(string name in "Farben|Mauszeiger".Split('|'))apps.Insert(at++,new AppRow{Name=name,State="Waiting",Setting=true});apps.Add(new AppRow{Name="Taskleiste und Explorer",State="Waiting",Setting=true});
            }
            if(apps.Count==0&&preview)foreach(string name in "Farben|Mauszeiger|Discord|VLC|Free Download Manager|Steam|Epic Games Launcher|Ubisoft Connect|Windhawk|StartAllBack|NVIDIA App|EA App|Battle.net|Google Chrome|Taskleiste und Explorer".Split('|'))apps.Add(new AppRow{Name=name,State="Waiting",Setting=apps.Count<2||apps.Count==14});
            if(apps.Count>0)total=apps.Count;
        }
        void ShowSample(){
            if(sample.StartsWith("wlan")){SampleWlan();return;}if(sample=="pointers"){SampleChoose();return;}
            for(int i=0;i<apps.Count;i++)apps[i].State=(sample!="running"||i<4)&&sample!="look"?"Installed":sample=="running"&&i<7||sample=="look"&&i==0?"Running":"Waiting";
            completed=sample=="running"?4:sample=="look"?0:apps.Count;
            if(sample=="running"){string[] order={"VLC","Free Download Manager","Discord","Steam"};for(int i=0;i<4;i++)apps[2+i].Name=order[i];}
            if(sample=="running"){dropped.Add("Windhawk");hover=11;title="Steam wird installiert";detail="Die Installation läuft vollständig automatisch.";}
            else if(sample=="log"){
                completed=6;for(int i=0;i<apps.Count;i++)apps[i].State=i<6?"Installed":i==6?"Running":"Waiting";title="Epic Games Launcher wird installiert";
                ParseLog("21:50:32  Einrichtung startet — Berechtigungen und Installationsdateien werden geprüft.\n21:50:38  Hintergrund wird eingestellt — Einstellungen werden angewendet.\n21:50:40  VLC — AlreadyInstalled\n21:51:07  Free Download Manager — Installed\n21:51:09  Steam — NeedsAttention: Installation nicht bestätigt (ExitCode=1). Herstellerfenster und Logs prüfen.\n21:51:16  Epic Games Launcher wird installiert — Automatische Installation läuft seit 0 Sekunden.\n21:51:45  Epic Games Launcher wird installiert — Automatische Installation läuft seit 30 Sekunden.");
                showLog=true;logs.Text="Programme";folder.Visible=true;
            }
            else if(sample=="look")title="Farben werden eingestellt";
            else if(sample=="start"){foreach(AppRow app in apps)app.State="Waiting";completed=0;}
            else if(sample=="restart"){phase="Complete";completeAt=clock.ElapsedMilliseconds-20000;Finish();}
            else if(sample=="done"){completeAt=clock.ElapsedMilliseconds;phase="Complete";title="Dein Windows ist bereit";apps[11].State="Skipped";Finish();}
            else if(sample=="error"){phase="Error";title="Einrichtung angehalten";detail="Ein vorheriger Installationslauf wurde unterbrochen: Steam. Bitte Windows neu starten, bevor erneut installiert wird.";foreach(AppRow app in apps)app.State="Waiting";completed=0;retry.Visible=true;Finish();}
            else{phase="Attention";apps[11].State="Failed";retry.Visible=true;Finish();}
        }
        void Log(string value){if(preview)return;try{lock(logLock){File.AppendAllText(Path.Combine(root,"Logs","Launcher.log"),DateTime.Now.ToString("HH:mm:ss")+" "+value+Environment.NewLine,Encoding.UTF8);}}catch{}}
        void StartWorker(){
            try{
                Directory.CreateDirectory(Path.Combine(root,"Logs"));Directory.CreateDirectory(Path.Combine(root,"State"));
                string script=Path.Combine(root,"Scripts","Install-All.ps1");if(!File.Exists(script))throw new FileNotFoundException("Installationsskript fehlt: "+script);
                exited=false;phase="Running";title="Einrichtung wird gestartet";detail="Programme und Berechtigungen werden geprüft.";completed=0;shown=0;LoadApps();
                retry.Visible=false;desktop.Text="Desktop anzeigen";desktop.Primary=false;PlaceButtons();started=DateTime.UtcNow;elapsed.Restart();
                var info=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"System32\\WindowsPowerShell\\v1.0\\powershell.exe"),"-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \""+script+"\"");
                info.WorkingDirectory=root;info.UseShellExecute=false;info.CreateNoWindow=true;info.RedirectStandardOutput=true;info.RedirectStandardError=true;
                if(worker!=null)worker.Dispose();worker=new Process();worker.StartInfo=info;
                worker.OutputDataReceived+=delegate(object s,DataReceivedEventArgs e){if(e.Data!=null)Log(e.Data);};
                worker.ErrorDataReceived+=delegate(object s,DataReceivedEventArgs e){if(e.Data!=null)Log("ERROR "+e.Data);};
                Log("Installer wird gestartet.");worker.Start();worker.BeginOutputReadLine();worker.BeginErrorReadLine();
            }catch(Exception ex){phase="Error";title="Die Einrichtung konnte nicht starten";detail=ex.Message;retry.Visible=true;Finish();Log(ex.ToString());}
        }
        // Also used by --read-test, so the script output and this reader are checked together.
        void ReadProgress(string path){
            var data=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(path,Encoding.UTF8));
            title=Convert.ToString(data["Title"]);detail=Convert.ToString(data["Detail"]);phase=Convert.ToString(data["Phase"]);
            // Early and fatal messages carry no program list: keep the last known one.
            object value;var list=data.TryGetValue("Apps",out value)?value as IList:null;
            if(list!=null&&list.Count>0){
                var next=new List<AppRow>();
                foreach(object item in list){var row=(Dictionary<string,object>)item;next.Add(new AppRow{Name=Convert.ToString(row["Name"]),State=Convert.ToString(row["State"]),Setting=row.ContainsKey("Kind")&&Convert.ToString(row["Kind"])=="Setting"});}
                for(int i=0;i<apps.Count&&i<next.Count;i++)if(apps[i].Name!=next[i].Name){sorted=clock.ElapsedMilliseconds;hover=-1;break;}
                apps=next;
            }
            if(phase!="Error"){completed=Convert.ToInt32(data["Completed"]);total=Math.Max(1,Convert.ToInt32(data["Total"]));}
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string name,string title);
        // Settings only start once the taskbar exists, otherwise the first logon would overwrite them.
        bool begun=false;long ready=long.MinValue;
        // At the first logon Windows starts with a light, centred taskbar and a wide search field, whatever the template of the account says.
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SendNotifyMessage(IntPtr window,uint message,IntPtr w,string l);
        static void DarkTaskbar(){
            try{
                using(var k=Microsoft.Win32.Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize")){k.SetValue("SystemUsesLightTheme",0);k.SetValue("AppsUseLightTheme",0);}
                // Left-aligned with only the magnifier, for Windows and already for StartAllBack. Configure-Preferences.ps1 repeats it.
                using(var k=Microsoft.Win32.Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Search")){k.SetValue("SearchboxTaskbarMode",1);k.SetValue("SearchboxTaskbarModeCache",1);}
                using(var k=Microsoft.Win32.Registry.CurrentUser.CreateSubKey("Software\\StartIsBack"))k.SetValue("TaskbarCenterIcons",0);
                using(var k=Microsoft.Win32.Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced"))k.SetValue("TaskbarAl",0);
                SendNotifyMessage(new IntPtr(0xFFFF),0x1A,IntPtr.Zero,"TraySettings");
                SendNotifyMessage(new IntPtr(0xFFFF),0x1A,IntPtr.Zero,"ImmersiveColorSet");
            }catch(Exception){} // the colour step repeats it
        }
        void BeginWhenReady(){
            if(begun||preview)return;
            if(ready==long.MinValue&&FindWindow("Shell_TrayWnd",null)!=IntPtr.Zero){ready=clock.ElapsedMilliseconds;if(!preview)DarkTaskbar();}
            if(ready!=long.MinValue&&clock.ElapsedMilliseconds-ready>2500||clock.ElapsedMilliseconds>90000){
                if(!asked){AskNet();return;}if(netState==0)return;begun=true;if(netState==2)ShowWlan();else StartWorker();
            }
        }
        void Tick(object sender,EventArgs args){
            frame++;BeginWhenReady();
            if(frame%8==4)KeepInFront();
            if(phase=="Complete"&&completeAt==long.MinValue)completeAt=clock.ElapsedMilliseconds;
            if(phase=="Complete"||wlan)CloseChoose();if(frame%8==6)ApplyChoice();
            bool alone=phase=="Complete"; // the restart shows only the ring, without list and buttons
            if(alone!=full&&capture==null&&WindowState!=FormWindowState.Minimized)SetFull(alone);
            if(wlan)WlanTick();bool plain=alone||wlan;
            if(desktop.Visible==plain){desktop.Visible=!plain;ChooseButtons();}
            if(frame%8==2&&showLog)ReadLog();
            if(frame%8==0&&!preview&&!exited){
                bool ended=worker!=null&&worker.HasExited; // sampled first, so the final status is always read
                string path=Path.Combine(root,"State","Progress.json");
                try{if(File.Exists(path)&&File.GetLastWriteTimeUtc(path)>=started)ReadProgress(path);}
                catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}catch(KeyNotFoundException){}catch(InvalidCastException){}
                if(ended){
                    if(phase!="Complete"&&phase!="Attention"&&phase!="Error"){
                        phase="Error";title=worker.ExitCode==20?"Einrichtung läuft bereits":"Einrichtung wurde angehalten";
                        detail=worker.ExitCode==20?"Ein anderer Installationsprozess ist noch aktiv. Protokolle öffnen oder zum Desktop wechseln.":"Das Installationsskript wurde beendet (Code "+worker.ExitCode+"). Die Ursache steht in Launcher.log und Start-Fehler.log.";
                    }
                    noRetry=worker.ExitCode==20;Finish();Log("Installer beendet. Code: "+worker.ExitCode);
                }else if(elapsed.Elapsed.TotalMinutes>2&&title=="Einrichtung wird gestartet"){
                    detail="Der Start dauert länger als erwartet. Unter Protokolle findest du die Ursache.";
                }
            }
            if(WindowState!=FormWindowState.Minimized)Invalidate();
            if(capture!=null&&frame==25){using(var bitmap=new Bitmap(Width,Height)){DrawToBitmap(bitmap,new Rectangle(0,0,Width,Height));bitmap.Save(capture,System.Drawing.Imaging.ImageFormat.Png);}allowClose=true;Close();}
        }
        // Hidden by the window manager until the first picture is complete, otherwise it flashes white.
        bool drawn=false;
        void ShowDrawn(){int off=0;try{DwmSetWindowAttribute(Handle,13,ref off,4);}catch(Exception){}}
        protected override void OnPaint(PaintEventArgs e){
            if(!drawn){drawn=true;if(!preview)BeginInvoke(new MethodInvoker(ShowDrawn));}
            base.OnPaint(e);Graphics g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            g.Clear(Look.Back);g.TranslateTransform(left,top);g.ScaleTransform(zoom,zoom);
            float pulse=.5f+.5f*(float)Math.Sin(clock.ElapsedMilliseconds%3600/3600.0*2*Math.PI);
            if(wlan){DrawWlan(g,pulse);return;}if(choosing){DrawChoose(g);return;}
            bool good=phase=="Complete",bad=phase=="Error"||phase=="Attention";
            int failed=0,running=-1;for(int i=0;i<apps.Count;i++){if(apps[i].State=="Failed")failed++;if(apps[i].State=="Running")running=i;}

            if(good){
                const float mx=480,my=236,mr=156;float turn=clock.ElapsedMilliseconds%4200/4200f;int wait=Math.Max(0,(int)Math.Ceiling((completeAt+10000-clock.ElapsedMilliseconds)/1000.0));bool restart=wait==0;
                if(!restart)Look.SparkRing(g,mx,my,mr,0,1,Look.Light,pulse);else Look.SparkRing(g,mx,my,mr,turn,.34f,Look.Light,pulse);
                Look.Text(g,restart?"Neustart":"Fertig","Segoe UI Light",50,Look.Ink,new RectangleF(mx-mr,my-mr-4,mr*2,mr*2),StringAlignment.Center,false);
                Look.Text(g,restart?"Windows wird neu gestartet":"Dein Windows ist bereit","Segoe UI Semibold",22,Look.Ink,new RectangleF(180,446,600,32),StringAlignment.Center,false);
                Look.Text(g,restart?"Bitte eingeschaltet lassen.":"Neustart in "+wait+(wait==1?" Sekunde.":" Sekunden."),"Segoe UI",16,Look.Quiet,new RectangleF(180,482,600,28),StringAlignment.Center,false);
                return;
            }
            const float cx=250,cy=206,radius=128;string centre,heading,text;
            if(bad){
                Look.SparkRing(g,cx,cy,radius,0,1,Look.Danger,0);
                centre="Angehalten";
                heading=phase=="Error"?title:failed==1?"Ein Punkt ist noch offen":failed>1?failed+" Punkte sind noch offen":"Eine Einstellung ist noch offen";
                text=phase=="Error"?detail:"Bei der nächsten Anmeldung wird es erneut versucht.";
            }else{
                float ratio=Math.Max(0,Math.Min(1,completed/(float)Math.Max(1,total)));bool all=completed>=total;
                shown+=(ratio-shown)*.18f;
                Look.SparkRing(g,cx,cy,radius,shown,shown,Look.Light,pulse);
                centre=all?"Fast fertig":Math.Floor(ratio*100)+" %";
                heading=running>=0&&!apps[running].Setting?"Programme werden installiert":title;
                text=running>=0?completed+" von "+total+" fertig":detail;
            }
            bool number=!bad&&completed<total;
            Look.Text(g,centre,"Segoe UI Light",number?56:38,Look.Ink,new RectangleF(cx-radius,cy-radius-4,radius*2,radius*2),StringAlignment.Center,false);
            Look.Text(g,heading,"Segoe UI Semibold",20,bad?Look.Danger:Look.Ink,new RectangleF(40,384,420,30),StringAlignment.Center,false);
            Look.Text(g,text,"Segoe UI",15,Look.Quiet,new RectangleF(50,420,400,86),StringAlignment.Center,true);

            if(showLog){DrawLog(g,pulse);return;}
            float pitch=Pitch;
            for(int i=0;i<apps.Count;i++){
                float y=60+i*pitch;string state=apps[i].State;if(state=="Running"&&exited)state="Failed";
                bool drop=dropped.Contains(apps[i].Name)&&(state=="Waiting"||state=="Running"),point=i==hover&&CanSkip(i);
                bool on=state=="Running",fail=state=="Failed",skip=state=="Skipped",done=state=="Installed";
                if(on)Look.Glow(g,560,y,34,Look.Light,.58f+.14f*pulse);
                Look.Dot(g,560,y,on?5:done||fail?4:3,on?Look.Spark:fail?Look.Danger:done?Look.Light:Color.FromArgb(74,74,81));
                Color name=on?Look.Ink:fail?Look.Danger:done?Look.Soft:point?Look.Ink:drop?Color.FromArgb(96,96,102):Color.FromArgb(140,140,147);
                Look.Text(g,apps[i].Name,on||fail?"Segoe UI Semibold":"Segoe UI",on?18:16,name,new RectangleF(590,y-14,232,28),StringAlignment.Near,false);
                string word=on?(apps[i].Setting?"wird eingestellt":"wird installiert"):fail?"offen":skip?"übersprungen":done?"fertig":"";
                bool choose=state=="Waiting"&&!apps[i].Setting&&!exited;
                if(drop)word=on?"wird beendet":point?"doch installieren":"übersprungen";else if(point||choose)word="überspringen";else if(state=="Waiting"&&apps[i].Setting)word="Pflicht";
                if(CanChoose(i)){word="auswählen";point=true;}
                Look.Text(g,word,"Segoe UI",14,point||on?Look.Light:fail?Look.Danger:Color.FromArgb(140,140,147),new RectangleF(792,y-14,120,28),StringAlignment.Far,false);
            }
            if(preview&&capture==null)Look.Text(g,"Vorschau, es wird nichts installiert",  "Segoe UI",14,Look.Quiet,new RectangleF(330,524,300,44),StringAlignment.Center,false);
        }
        int ReadTest(string path,string output){
            ReadProgress(path);var text=new StringBuilder(phase+"|"+completed+"/"+total+"|"+title);
            foreach(AppRow app in apps)text.Append(Environment.NewLine+app.Name+"="+app.State);
            File.WriteAllText(output,text.ToString(),new UTF8Encoding(false));return 0;
        }
        static string Option(string[] args,string name){int i=Array.IndexOf(args,name);return i>=0&&i+1<args.Length?args[i+1]:null;}
        [STAThread] static int Main(string[] args){
            bool preview=Array.IndexOf(args,"--preview")>=0;string capture=Option(args,"--capture"),read=Option(args,"--read-test"),state=Option(args,"--state")??"running";
            if(capture!=null){if(!preview)return 2;capture=Path.GetFullPath(capture);}
            if(Option(args,"--wlan-test")!=null)return WlanTest(Path.GetFullPath(Option(args,"--wlan-test")));
            if(read!=null)using(var form=new Welcome(true,null,state))return form.ReadTest(Path.GetFullPath(read),Path.GetFullPath(read)+".txt");
            if(!preview){
                var identity=WindowsIdentity.GetCurrent();if(!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)){
                    try{Process.Start(new ProcessStartInfo(Application.ExecutablePath){UseShellExecute=true,Verb="runas"});return 0;}catch(Exception ex){MessageBox.Show(ex.Message,"Administratorrechte erforderlich");return 1;}
                }
            }
            bool created;using(var mutex=new Mutex(true,preview?"Local\\DarkCrystalPreview":"Local\\DarkCrystalWelcome",out created)){
                if(!created)return 0;
                Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
                if(!preview&&capture==null)SetThreadExecutionState(0x80000003); // screen stays on until this window closes
                using(var form=new Welcome(preview,capture,state)){Application.Run(form);}mutex.ReleaseMutex();
            }return 0;
        }
    }
}
