using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DarkCrystal {
    // A narrow golden bar instead of the copy window of Windows. Windows itself goes on copying: its window is only made
    // transparent and read. As soon as it asks something, cannot be read or belongs to an administrator, it stays visible.
    sealed class CopyBar : IDisposable {
        public sealed class Card{public IntPtr Window;public string Id="",Title="",Line="";public float Part,Shown=-1;public bool Paused;}
        sealed class Job{
            public IntPtr Window;public bool Hidden,Refused,Known,Asking,Opened,Done;public int Strange;public Stopwatch Seen,Cancelled;public readonly Stopwatch Age=Stopwatch.StartNew();public List<Card> Cards=new List<Card>();
        }
        delegate void Event(IntPtr hook,uint kind,IntPtr window,int item,int child,uint thread,uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint from,uint to,IntPtr module,Event call,uint process,uint thread,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,StringBuilder text,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,StringBuilder text,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string name,string title);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetLong(IntPtr window,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] static extern IntPtr SetLong(IntPtr window,int index,IntPtr value);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr window,uint key,byte alpha,uint flags);
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr window,IntPtr area,IntPtr region,uint flags);
        const string Own="Software\\CrystalOS",Kind="OperationStatusWindow",Mode="Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\OperationStatusManager";const long Clear=0x80020; // layered, clicks pass through
        readonly Event call;IntPtr hook;readonly List<Job> jobs=new List<Job>();readonly AutoResetEvent wake=new AutoResetEvent(false);volatile bool stop=false;readonly BarWindow bar;readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=33};

        public CopyBar(){
            // With its details open the window of Windows also tells speed and remaining time.
            // The choice of the user is kept in the registry, because an update ends this program without Dispose. -1: there was none.
            using(var own=Registry.CurrentUser.CreateSubKey(Own))using(var k=Registry.CurrentUser.CreateSubKey(Mode)){if(own.GetValue("CopyMode")==null)own.SetValue("CopyMode",Convert.ToInt32(k.GetValue("EnthusiastMode",-1)),RegistryValueKind.DWord);k.SetValue("EnthusiastMode",1,RegistryValueKind.DWord);}
            bar=new BarWindow(this);IntPtr force=bar.Handle;timer.Tick+=delegate{Step();};
            call=Seen;hook=SetWinEventHook(0x8000,0x8002,IntPtr.Zero,call,0,0,2);
            var thread=new Thread(Watch){IsBackground=true,Name="Kopier-Leiste"};thread.SetApartmentState(ApartmentState.MTA);thread.Start();Check();
        }
        static bool Ours(IntPtr window){var name=new StringBuilder(32);return GetClassName(window,name,32)>0&&name.ToString()==Kind;}
        void Seen(IntPtr h,uint kind,IntPtr window,int item,int child,uint thread,uint time){
            if(item!=0||child!=0||window==IntPtr.Zero)return;
            if(kind==0x8001){Job gone=jobs.Find(delegate(Job j){return j.Window==window;});if(gone!=null)gone.Done=true;return;}
            if(Ours(window))Take(window);
        }
        // Once a second: windows that were there before, or that were missed.
        public void Check(){for(IntPtr w=IntPtr.Zero;(w=FindWindowEx(IntPtr.Zero,w,Kind,null))!=IntPtr.Zero;)if(IsWindowVisible(w))Take(w);}
        void Take(IntPtr window){
            Job job=jobs.Find(delegate(Job j){return j.Window==window;});
            if(job==null){job=new Job{Window=window};lock(jobs)jobs.Add(job);timer.Start();}
            else if(job.Hidden)return;
            if(!job.Refused&&!job.Asking)Hide(job);
        }
        void Hide(Job job){
            SetLong(job.Window,-20,new IntPtr(GetLong(job.Window,-20).ToInt64()|Clear));job.Hidden=SetLayeredWindowAttributes(job.Window,0,0,2);
            if(!job.Hidden)job.Refused=true; // a window with administrator rights stays as it is
        }
        static void Reveal(IntPtr window){if(!IsWindow(window))return;SetLayeredWindowAttributes(window,0,255,2);SetLong(window,-20,new IntPtr(GetLong(window,-20).ToInt64()&~Clear));RedrawWindow(window,IntPtr.Zero,IntPtr.Zero,0x585);}
        static string Name(IntPtr window){var t=new StringBuilder(300);GetWindowText(window,t,300);return t.ToString();}
        static readonly Regex percent=new Regex(@"(\d{1,3})\s?%");
        public static float Part(string text){var m=percent.Match(text??"");return m.Success?Math.Min(100,int.Parse(m.Groups[1].Value))/100f:-1;}

        // Runs in the thread of the windows. Decides who is shown and moves the bar.
        void Step(){
            var cards=new List<Card>();
            for(int i=jobs.Count-1;i>=0;i--){
                Job j=jobs[i];
                // Windows only hides the window of a finished copy and keeps it for a while. It gets its look back, in case it is used again.
                bool left=j.Seen!=null?!IsWindowVisible(j.Window):j.Age.ElapsedMilliseconds>30000&&!IsWindowVisible(j.Window);
                if(j.Done||left||!IsWindow(j.Window)){lock(jobs)jobs.RemoveAt(i);j.Done=true;if(j.Hidden){Reveal(j.Window);if(j.Cancelled==null)bar.Finished(j.Cards);}continue;}
                if(!IsWindowVisible(j.Window))continue;
                if(j.Seen==null){j.Seen=Stopwatch.StartNew();wake.Set();}
                string name=Name(j.Window);float part=Part(name);bool ask=j.Asking||!j.Known&&(j.Seen.ElapsedMilliseconds>12000||part<0&&j.Seen.ElapsedMilliseconds>3000);if(j.Cancelled!=null&&j.Cancelled.ElapsedMilliseconds<6000)ask=false;
                if(ask){if(j.Hidden){j.Hidden=false;Reveal(j.Window);SetForegroundWindow(j.Window);}continue;}
                if(!j.Hidden){if(j.Refused)continue;Hide(j);if(!j.Hidden)continue;}
                if(IsIconic(j.Window))continue; // minimized with the button in the taskbar
                if(j.Cards.Count==0)j.Cards=new List<Card>{new Card{Window=j.Window,Title="Wird vorbereitet …"}};if(!j.Known&&part>=0){j.Cards[0].Part=part;if(part>0)j.Cards[0].Title="Läuft …";}
                lock(j)foreach(Card c in j.Cards){if(j.Cancelled!=null){c.Paused=true;c.Line="Wird abgebrochen …";}cards.Add(c);}
            }
            bar.Set(cards);if(jobs.Count==0&&!bar.Visible)timer.Stop();
        }

        // Reading can take a second while the PC is busy, so it has a thread of its own.
        void Watch(){
            while(!stop){
                Job[] now;lock(jobs)now=jobs.ToArray();if(now.Length==0||!Array.Exists(now,delegate(Job j){return j.Seen!=null;})){wake.WaitOne(now.Length==0?Timeout.Infinite:200);if(stop)return;Thread.Sleep(30);continue;}
                foreach(Job j in now){if(stop)return;if(j.Done||j.Seen==null||j.Refused)continue;try{Reader.Read(j);}catch(ElementNotAvailableException){}catch(COMException){}catch(InvalidOperationException){}catch(TimeoutException){}catch(ArgumentException){}catch(UnauthorizedAccessException){}}
                wake.WaitOne(300);
            }
        }
        static class Reader {
            static CacheRequest All(){var r=new CacheRequest{TreeScope=TreeScope.Subtree};r.Add(AutomationElement.NameProperty);r.Add(AutomationElement.AutomationIdProperty);r.Add(AutomationElement.ClassNameProperty);return r;}
            static readonly CacheRequest all=All();
            public static void Read(Job j){
                AutomationElement root;using(all.Activate())root=AutomationElement.FromHandle(j.Window);
                var cards=new List<Card>();bool asks=false,odd=false,small=false;
                foreach(AutomationElement tile in root.CachedChildren){
                    if(tile.Cached.ClassName!="OperationTileDialog")continue;var parts=new Dictionary<string,string>();bool question=false;Collect(tile,parts,ref question);
                    if(question)asks=true;else if(!parts.ContainsKey("eltPauseButton"))odd=true;if(parts.ContainsKey("eltProgressBar"))small=true;cards.Add(Make(tile.Cached.AutomationId,tile.Cached.Name,parts));
                }
                if(cards.Count==0){j.Strange++;if(j.Strange>8)j.Asking=true;return;}
                // A tile without its buttons may only be changing at this moment; twice in a row it needs the user.
                j.Strange=odd?j.Strange+1:0;
                lock(j){foreach(Card c in cards){Card old=j.Cards.Find(delegate(Card o){return o.Id==c.Id||o.Id=="";});if(old!=null){c.Shown=old.Shown;if(c.Part==0)c.Part=old.Part;}c.Window=j.Window;}j.Cards=cards;j.Known=true;j.Asking=asks||j.Strange>1;}
                if(small&&!j.Opened&&!j.Asking){j.Opened=true;Press(root,"","eltDisplayModeBtn");}
            }
            static void Collect(AutomationElement e,Dictionary<string,string> parts,ref bool question){
                foreach(AutomationElement c in e.CachedChildren){string id=c.Cached.AutomationId??"";if(id.Length>0)parts[id]=c.Cached.Name??"";if(id.IndexOf("Interrupt",StringComparison.Ordinal)>=0||c.Cached.ClassName=="ConflictItemTile")question=true;Collect(c,parts,ref question);}
            }
            static AutomationElement Find(AutomationElement e,string id){return e.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,id));}
            public static bool Press(AutomationElement root,string tile,string button){if(tile.Length>0)root=Find(root,tile);if(root==null)return false;var e=Find(root,button);if(e==null)return false;((InvokePattern)e.GetCurrentPattern(InvokePattern.Pattern)).Invoke();return true;}
        }
        static string Of(Dictionary<string,string> d,string key){string s;return d.TryGetValue(key,out s)?s:"";}
        // "1 (1,22 GB)", "Vorgangsstatus: 27%; Geschwindigkeit: 52,8 MB pro Sekunde", "Ungefähr 20 Sekunden" become one short line.
        public static Card Make(string id,string name,Dictionary<string,string> parts){
            int cut=name.LastIndexOf(" – ",StringComparison.Ordinal);string state=Of(parts,"eltSummary");if(state.Length==0&&cut>0)state=name.Substring(cut+3);
            var c=new Card{Id=id,Title=(cut>0?name.Substring(0,cut):name).Trim(),Part=Math.Max(0,Part(state))};c.Paused=Regex.IsMatch(state,@"^\p{L}+ ?- ");
            var line=new List<string>();if(c.Paused)line.Add("Angehalten");
            string left=Of(parts,"eltItemsRemaining");var m=Regex.Match(left,@"\(([^)]+)\)");if(m.Success)line.Add("noch "+m.Groups[1].Value);else if(Regex.IsMatch(left,@"^[\d.]+$"))line.Add("noch "+left+(left=="1"?" Element":" Elemente"));
            m=Regex.Match(Of(parts,"eltRateChart_New"),@": ([\d.,]+ (?:[KMGT]B|Bytes?|Elemente))",RegexOptions.IgnoreCase);if(m.Success&&!c.Paused)line.Add(m.Groups[1].Value+"/s");
            string time=Of(parts,"eltTimeRemaining");if(!c.Paused&&Regex.IsMatch(time,@"\d"))line.Add(Regex.Replace(time,@"^Ungefähr ","etwa "));
            c.Line=line.Count>0?string.Join(" · ",line.ToArray()):"Wird vorbereitet …";return c;
        }
        public void Press(Card card,bool cancel){
            Job job=jobs.Find(delegate(Job j){return j.Window==card.Window;});if(job==null||job.Cancelled!=null)return;if(cancel&&job.Cards.Count==1)job.Cancelled=Stopwatch.StartNew();
            ThreadPool.QueueUserWorkItem(delegate{
                bool done=false;for(int i=0;i<3&&!done;i++)try{done=Reader.Press(AutomationElement.FromHandle(job.Window),card.Id,cancel?"eltCancelButton":"eltPauseButton");if(!done)Thread.Sleep(400);}catch(ElementNotAvailableException){return;}catch(COMException){Thread.Sleep(400);}catch(InvalidOperationException){Thread.Sleep(400);}catch(ArgumentException){return;}catch(UnauthorizedAccessException){break;}
                if(!done){job.Cancelled=null;job.Asking=true;}wake.Set(); // then the window of Windows is there with its own buttons
            });
        }
        public void Dispose(){
            stop=true;wake.Set();if(hook!=IntPtr.Zero)UnhookWinEvent(hook);hook=IntPtr.Zero;timer.Dispose();foreach(Job j in jobs)if(j.Hidden)Reveal(j.Window);bar.Dispose();
            using(var own=Registry.CurrentUser.CreateSubKey(Own))using(var k=Registry.CurrentUser.CreateSubKey(Mode)){int old=Convert.ToInt32(own.GetValue("CopyMode",-1));if(old<0)k.DeleteValue("EnthusiastMode",false);else k.SetValue("EnthusiastMode",old,RegistryValueKind.DWord);own.DeleteValue("CopyMode",false);}
        }
        public static string Test(){
            var bad=new List<string>();
            var a=Make("eltTile1","2.502 Elemente werden von Öffentlich nach KopieZiel kopiert – 42% abgeschlossen",new Dictionary<string,string>{{"eltSummary","42% abgeschlossen"},{"eltRateChart_New","Vorgangsstatus: 27%; Geschwindigkeit: 52,8 MB pro Sekunde"},{"eltTimeRemaining","Ungefähr 20 Sekunden"},{"eltItemsRemaining","1 (1,22 GB)"}});
            if(a.Title!="2.502 Elemente werden von Öffentlich nach KopieZiel kopiert"||a.Line!="noch 1,22 GB · 52,8 MB/s · etwa 20 Sekunden"||Math.Abs(a.Part-.42f)>.001f||a.Paused)bad.Add(a.Title+"|"+a.Line+"|"+a.Part);
            var b=Make("eltTile1","x – Angehalten - 19% abgeschlossen",new Dictionary<string,string>{{"eltSummary","Angehalten - 19% abgeschlossen"},{"eltItemsRemaining","120"}});if(!b.Paused||b.Line!="Angehalten · noch 120 Elemente"||Math.Abs(b.Part-.19f)>.001f)bad.Add(b.Line);
            var c=Make("eltTile1","Wird berechnet",new Dictionary<string,string>());if(c.Part!=0||c.Title!="Wird berechnet"||c.Line!="Wird vorbereitet …")bad.Add(c.Line);
            if(Part("Dateien ersetzen oder überspringen")>=0||Part("100% abgeschlossen")!=1)bad.Add("Prozent");return string.Join("; ",bad.ToArray());
        }

        // One card per running operation, at the bottom right above the taskbar. Can be dragged away.
        sealed class BarWindow : Form {
            readonly CopyBar owner;List<Card> cards=new List<Card>();float zoom=1;int over=-1;Point grab;bool drag=false,moved=false;Point place;Stopwatch end;readonly Stopwatch clock=Stopwatch.StartNew();
            const int W=470,H=112,Gap=10;
            public BarWindow(CopyBar owner){this.owner=owner;Text="CrystalOS Kopier-Leiste";FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;BackColor=Look.Back;TopMost=true;}
            protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x80|0x08000000|0x8;p.ClassStyle|=0x20000;return p;}}
            protected override bool ShowWithoutActivation{get{return true;}}
            public void Finished(List<Card> last){if(last.Count==0||last.Exists(delegate(Card c){return c.Paused||Math.Max(c.Part,c.Shown)<.8f;})||!Visible)return;foreach(Card c in last){c.Part=1;c.Line="Fertig";c.Paused=false;}end=Stopwatch.StartNew();cards=last;}
            public void Set(List<Card> now){
                if(now.Count>0){end=null;if(now.Count>4)now=now.GetRange(0,4);cards=now;}
                else if(end==null||end.ElapsedMilliseconds>1100){if(Visible)Hide();cards=new List<Card>();return;}
                if(Glow.Full()){if(Visible)Hide();return;} // not over a game or film
                foreach(Card c in cards)c.Shown=c.Shown<0?c.Part:c.Shown+(c.Part-c.Shown)*.16f;
                Arrange();if(!Visible)Show();Invalidate();
            }
            void Arrange(){
                var s=Screen.PrimaryScreen;zoom=s.Bounds.Height/1080f*(s.Bounds.Height<1000?1.12f:1);int w=(int)(W*zoom),h=(int)((cards.Count*(H+Gap)-Gap)*zoom);var area=s.WorkingArea;
                var at=moved?new Point(Math.Max(area.X,Math.Min(area.Right-w,place.X)),Math.Max(area.Y,Math.Min(area.Bottom-h,place.Y))):new Point(area.Right-w-(int)(18*zoom),area.Bottom-h-(int)(18*zoom));var now=new Rectangle(at,new Size(w,h));if(now==Bounds&&Region!=null)return;
                bool same=now.Size==Size&&Region!=null;Bounds=now;if(same)return;using(var path=new GraphicsPath()){for(int i=0;i<cards.Count;i++)using(var one=Shape.Round(new RectangleF(0,i*(H+Gap)*zoom,w,H*zoom),18*zoom))path.AddPath(one,false);Region=new Region(path);}
            }
            // 0 pause, 1 cancel of the first card, 2 and 3 of the second one ...
            static RectangleF Button(int id){return new RectangleF(id%2==0?396:428,id/2*(H+Gap)+72,28,28);}
            int At(Point p){for(int i=0;i<cards.Count*2;i++)if(end==null&&Button(i).Contains(p.X/zoom,p.Y/zoom))return i;return -1;}
            protected override void OnMouseMove(MouseEventArgs e){if(drag){place=new Point(Left+e.X-grab.X,Top+e.Y-grab.Y);moved=true;Location=place;return;}over=At(e.Location);Cursor=over>=0?Cursors.Hand:Cursors.Default;}
            protected override void OnMouseLeave(EventArgs e){over=-1;}
            protected override void OnMouseDown(MouseEventArgs e){if(e.Button!=MouseButtons.Left)return;int id=At(e.Location);if(id>=0)owner.Press(cards[id/2],id%2==1);else{drag=true;grab=e.Location;}}
            protected override void OnMouseUp(MouseEventArgs e){drag=false;}
            protected override void OnPaint(PaintEventArgs e){e.Graphics.ScaleTransform(zoom,zoom);Draw(e.Graphics,cards,over,clock.ElapsedMilliseconds);}
        }
        public static void Draw(Graphics g,List<Card> cards,int over,long time){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.Clear(Look.Back);
            for(int i=0;i<cards.Count;i++){
                Card c=cards[i];float y=i*122,part=Math.Max(0,Math.Min(1,c.Shown<0?c.Part:c.Shown)),x=24+422*part;bool done=c.Line=="Fertig";
                using(var path=Shape.Round(new RectangleF(.8f,y+.8f,468.4f,110.4f),17))using(var pen=new Pen(Color.FromArgb(110,92,66),1.4f))g.DrawPath(pen,path);
                Look.Text(g,c.Title,"Segoe UI",15,Look.Ink,new RectangleF(24,y+16,358,26),StringAlignment.Near,false);Look.Text(g,Math.Round(part*100)+" %","Segoe UI Semibold",16,c.Paused?Look.Quiet:Look.Light,new RectangleF(386,y+16,60,26),StringAlignment.Far,false);
                using(var path=Shape.Round(new RectangleF(24,y+53,422,6),3))using(var b=new SolidBrush(Look.Rest))g.FillPath(b,path);
                if(part>.004f){
                    var fill=new RectangleF(24,y+53,Math.Max(6,422*part),6);
                    using(var path=Shape.Round(fill,3))using(var b=new LinearGradientBrush(new RectangleF(23,y+52,Math.Max(8,424*part),8),c.Paused?Color.FromArgb(70,66,60):Color.FromArgb(139,109,66),c.Paused?Color.FromArgb(120,112,100):Look.Light,0f)){
                        g.FillPath(b,path);
                        // A light runs along the finished part to its end.
                        if(!c.Paused&&!done&&fill.Width>30){var keep=g.Save();g.SetClip(path);float run=time%1700/1700f,at=24+fill.Width*run*run;Look.Glow(g,at,y+56,34,Look.Spark,.85f*(float)Math.Sin(run*Math.PI));g.Restore(keep);}
                    }
                }
                if(!c.Paused)Look.Glow(g,x,y+56,20+3*(float)Math.Sin(time/260.0),Look.Light,.6f);Look.Dot(g,x,y+56,c.Paused?5:6,c.Paused?Look.Quiet:Look.Spark);
                Look.Text(g,c.Line,"Segoe UI",13,done?Look.Light:Look.Quiet,new RectangleF(24,y+74,366,22),StringAlignment.Near,false);if(done)continue;
                for(int k=0;k<2;k++){
                    var r=new RectangleF(k==0?396:428,y+72,28,28);bool lit=over==i*2+k;if(lit)using(var b=new SolidBrush(Color.FromArgb(38,34,29)))g.FillEllipse(b,r);Color ink=lit?Look.Light:Look.Quiet;float cx=r.X+14,cy=r.Y+14;
                    using(var pen=new Pen(ink,1.8f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
                        if(k==1){g.DrawLine(pen,cx-4,cy-4,cx+4,cy+4);g.DrawLine(pen,cx+4,cy-4,cx-4,cy+4);}
                        else if(c.Paused)using(var b=new SolidBrush(ink))g.FillPolygon(b,new[]{new PointF(cx-3,cy-5.5f),new PointF(cx+5.5f,cy),new PointF(cx-3,cy+5.5f)});
                        else{g.DrawLine(pen,cx-3,cy-4.5f,cx-3,cy+4.5f);g.DrawLine(pen,cx+3,cy-4.5f,cx+3,cy+4.5f);}
                    }
                }
            }
        }
    }
}
