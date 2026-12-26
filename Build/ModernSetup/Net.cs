using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DarkCrystal {
    // Measures answer time, download and upload. Runs only when the user starts it; nothing is written to the disk.
    sealed class Speed {
        const int Lines=6;const long DownMost=500L<<20,UpMost=200L<<20;
        readonly string server;readonly double seconds;readonly object gate=new object();readonly List<HttpWebRequest> open=new List<HttpWebRequest>();long bytes=0;volatile bool phaseOver=false,cancelled=false;
        public volatile int Phase=0;public volatile string Error=null;public volatile int Ping=-1;public double Down=-1,Up=-1,Live=0;
        public Speed(string server,double seconds){this.server=server;this.seconds=seconds;ServicePointManager.SecurityProtocol|=(SecurityProtocolType)3072;ServicePointManager.DefaultConnectionLimit=Math.Max(16,ServicePointManager.DefaultConnectionLimit);ServicePointManager.Expect100Continue=false;}
        public Speed():this("https://speed.cloudflare.com",7){}
        public void Cancel(){cancelled=true;Stop();}
        void Stop(){phaseOver=true;HttpWebRequest[] all;lock(gate){all=open.ToArray();open.Clear();}foreach(var r in all)r.Abort();}
        HttpWebRequest Ask(string path){
            var r=(HttpWebRequest)WebRequest.Create(server+path);r.UserAgent="SpeedTest/1.0";r.Timeout=8000;r.ReadWriteTimeout=8000;r.AutomaticDecompression=DecompressionMethods.None;r.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            lock(gate)open.Add(r);if(cancelled)r.Abort();return r;
        }
        void Done(HttpWebRequest r){lock(gate)open.Remove(r);}
        public void Run(){
            try{
                Phase=1;Ping=Answer();if(cancelled)return;Phase=2;Down=Measure(true);if(cancelled)return;Phase=3;Up=Measure(false);if(!cancelled)Phase=4;
            }catch(Exception ex){if(cancelled)return;Note.Log("Tempo: "+ex.Message);Error=ex is WebException&&((WebException)ex).Status==WebExceptionStatus.NameResolutionFailure?"Keine Verbindung zum Internet.":"Der Messserver antwortet nicht. Versuche es später noch einmal.";Phase=0;}
        }
        // The first answer includes the set-up of the connection and does not count.
        int Answer(){
            var list=new List<double>();for(int i=0;i<7&&!cancelled;i++){var r=Ask("/__down?bytes=0");try{var c=Stopwatch.StartNew();using(var a=r.GetResponse())using(var s=a.GetResponseStream())while(s.ReadByte()>=0){}if(i>0)list.Add(c.Elapsed.TotalMilliseconds);}finally{Done(r);}}
            if(list.Count==0)return -1;list.Sort();return Math.Max(1,(int)Math.Round(list[list.Count/2]));
        }
        double Measure(bool down){
            Interlocked.Exchange(ref bytes,0);phaseOver=false;Live=0;long most=down?DownMost:UpMost;var threads=new List<Thread>();
            for(int i=0;i<Lines;i++){var t=new Thread(delegate(){Work(down);}){IsBackground=true};t.Start();threads.Add(t);}
            // The slow start of the connections is left out of the result.
            var clock=Stopwatch.StartNew();double warm=Math.Min(1.5,seconds/4),from=0;long start=0;var marks=new Queue<KeyValuePair<double,long>>();
            while(!cancelled){
                Thread.Sleep(50);double t=clock.Elapsed.TotalSeconds;long n=Interlocked.Read(ref bytes);marks.Enqueue(new KeyValuePair<double,long>(t,n));while(marks.Count>16)marks.Dequeue();var old=marks.Peek();if(t>old.Key)Live=(n-old.Value)*8/1e6/(t-old.Key);
                if(from==0&&t>=warm){from=t;start=n;}if(t>=seconds||n>=most||!threads.Exists(delegate(Thread x){return x.IsAlive;}))break;
            }
            double end=clock.Elapsed.TotalSeconds;long all=Interlocked.Read(ref bytes);Stop();foreach(var t in threads)t.Join(1500);if(cancelled)return -1;if(all==0)throw new IOException("keine Daten");
            return end-from>.3&&all>start&&from>0?(all-start)*8/1e6/(end-from):all*8/1e6/end;
        }
        void Work(bool down){
            var buffer=new byte[65536];if(!down)new Random().NextBytes(buffer);int failed=0;
            while(!phaseOver&&failed<3){
                HttpWebRequest r=null;
                try{
                    r=Ask(down?"/__down?bytes=25000000":"/__up");
                    if(down){using(var a=r.GetResponse())using(var s=a.GetResponseStream()){int n;while(!phaseOver&&(n=s.Read(buffer,0,buffer.Length))>0)Interlocked.Add(ref bytes,n);if(phaseOver)r.Abort();}}
                    else{const int size=64*65536;r.Method="POST";r.ContentType="application/octet-stream";r.AllowWriteStreamBuffering=false;r.ContentLength=size;using(var s=r.GetRequestStream())for(int i=0;i<size/buffer.Length;i++){if(phaseOver){r.Abort();return;}s.Write(buffer,0,buffer.Length);Interlocked.Add(ref bytes,buffer.Length);}using(r.GetResponse()){}}
                    failed=0;
                }catch(WebException){failed++;}catch(IOException){failed++;}catch(ObjectDisposedException){failed++;}catch(InvalidOperationException){failed++;}
                finally{if(r!=null)Done(r);}
                if(failed>0&&!phaseOver)Thread.Sleep(200);
            }
        }
        // 1, 10, 100 and 1000 Mbit/s are equally far apart on the ring.
        public static float Part(double mbit){return mbit<=0?0:(float)Math.Max(0,Math.Min(1,Math.Log10(1+mbit)/Math.Log10(1001)));}
        public static string Plain(double mbit){return mbit<0?"":mbit.ToString(mbit<10?"0.0":"#,0",CultureInfo.GetCultureInfo("de-DE"));}

        // A server on this PC that sends with a known speed.
        public static bool Test(){
            int port;var probe=new System.Net.Sockets.TcpListener(IPAddress.Loopback,0);probe.Start();port=((IPEndPoint)probe.LocalEndpoint).Port;probe.Stop();bool refuse=false;long received=0;
            using(var web=new HttpListener()){
                web.Prefixes.Add("http://localhost:"+port+"/");web.Start();
                var accept=new Thread(delegate(){while(true){HttpListenerContext c;try{c=web.GetContext();}catch(HttpListenerException){return;}catch(InvalidOperationException){return;}
                    new Thread(delegate(){try{
                        if(refuse){c.Response.StatusCode=403;c.Response.Close();return;}var b=new byte[65536];
                        if(c.Request.HttpMethod=="POST"){int n;while((n=c.Request.InputStream.Read(b,0,b.Length))>0)Interlocked.Add(ref received,n);c.Response.Close();return;}
                        int size=int.Parse(c.Request.QueryString["bytes"]);c.Response.ContentLength64=size;var clock=Stopwatch.StartNew();for(int sent=0;sent<size;){int n=Math.Min(b.Length,size-sent);c.Response.OutputStream.Write(b,0,n);sent+=n;int ahead=(int)(sent/800.0-clock.ElapsedMilliseconds);if(ahead>0)Thread.Sleep(ahead);}c.Response.Close();
                    }catch(HttpListenerException){}catch(IOException){}catch(InvalidOperationException){}}){IsBackground=true}.Start();}}){IsBackground=true};accept.Start();
                var good=new Speed("http://localhost:"+port,3);good.Run(); // six lines with 800 KB/s each: 38 Mbit/s
                bool ok=good.Phase==4&&good.Error==null&&good.Ping>=1&&good.Down>30&&good.Down<47&&good.Up>0&&received>0;
                refuse=true;var bad=new Speed("http://localhost:"+port,2);bad.Run();web.Stop();return ok&&bad.Error!=null&&bad.Phase==0&&Part(0)==0&&Part(1000)>.999f&&Part(5000)==1&&Plain(1234)=="1.234"&&Plain(5.25).StartsWith("5,");
            }
        }
    }

    sealed class SpeedWindow : Form {
        Speed run=null;readonly bool sample;readonly float zoom;float shown=0;int hover=-1;bool saved=true;readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=33};readonly Stopwatch clock=Stopwatch.StartNew();static readonly RectangleF button=new RectangleF(170,508,220,38);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);int dark=1;DwmSetWindowAttribute(Handle,20,ref dark,4);}
        public SpeedWindow(int sample){
            this.sample=sample>=0;Text="Internet-Tempo";BackColor=Look.Back;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;KeyPreview=true;StartPosition=FormStartPosition.CenterScreen;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))zoom=Math.Min(g.DpiX/96f*1.15f,Screen.PrimaryScreen.WorkingArea.Height/660f);ClientSize=new Size((int)(560*zoom),(int)(570*zoom));try{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch(ArgumentException){}
            if(sample>0){run=new Speed{Phase=sample==1?2:4,Ping=14,Down=sample==1?-1:248,Up=sample==1?-1:41,Live=187};shown=Speed.Part(sample==1?187:248);}
            else if(sample<0){timer.Tick+=delegate{shown+=(Speed.Part(Value())-shown)*.15f;if(run!=null&&run.Phase==4&&!saved){saved=true;Desk.Set("SpeedDown",(int)(run.Down*1000));Desk.Set("SpeedUp",(int)(run.Up*1000));Desk.Set("SpeedPing",run.Ping);Desk.Set("SpeedDay",(int)(DateTime.Today-new DateTime(2020,1,1)).TotalDays);}Invalidate();};timer.Start();}
            FormClosed+=delegate{timer.Dispose();if(run!=null&&!this.sample)run.Cancel();};KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Escape)Close();else if(e.KeyCode==Keys.Enter)Start();};
        }
        bool Busy{get{return run!=null&&run.Phase>0&&run.Phase<4;}}
        double Value(){return run==null?0:run.Phase==4?run.Down:run.Phase>1?run.Live:0;}
        void Start(){if(sample)return;if(Busy){run.Cancel();run=null;return;}var r=new Speed();r.Phase=1;run=r;saved=false;ThreadPool.QueueUserWorkItem(delegate{r.Run();});}
        protected override void OnMouseMove(MouseEventArgs e){int h=button.Contains(e.X/zoom,e.Y/zoom)?0:-1;if(h!=hover){hover=h;Cursor=h==0?Cursors.Hand:Cursors.Default;Invalidate();}}
        protected override void OnMouseClick(MouseEventArgs e){if(e.Button==MouseButtons.Left&&button.Contains(e.X/zoom,e.Y/zoom))Start();}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.ScaleTransform(zoom,zoom);
            const float c=280,cy=190,r=130;int phase=run==null?0:run.Phase;string error=run==null?null:run.Error;float pulse=.5f+.5f*(float)Math.Sin(clock.ElapsedMilliseconds%3600/3600.0*2*Math.PI);
            if(phase==1)Look.SparkRing(g,c,cy,r,clock.ElapsedMilliseconds%2600/2600f,.34f,Look.Light,pulse);else if(phase==0)Look.SparkRing(g,c,cy,r,.12f,1,error!=null?Look.Danger:Look.Light,pulse);
            else{
                using(var rest=new Pen(Look.Rest,2))g.DrawEllipse(rest,c-r,cy-r,2*r,2*r);if(shown>.004f)using(var pen=new Pen(Look.Light,6){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawArc(pen,c-r,cy-r,2*r,2*r,-90,Math.Min(359.9f,shown*360));
                double a=shown*2*Math.PI;float x=c+r*(float)Math.Sin(a),y=cy-r*(float)Math.Cos(a);Look.Glow(g,x,y,46,Look.Light,.6f+.15f*pulse);Look.Dot(g,x,y,8+pulse,Look.Spark);
            }
            Look.Text(g,phase==0?error!=null?"Fehler":"Tempo":phase==1?"Start":Speed.Plain(Math.Max(0,Value())),"Segoe UI Light",phase>1?66:40,Look.Ink,new RectangleF(c-r,cy-62,2*r,100),StringAlignment.Center,false);if(phase>1)Look.Text(g,"Mbit/s","Segoe UI",16,Look.Quiet,new RectangleF(c-r,cy+36,2*r,26),StringAlignment.Center,false);
            Look.Text(g,error??(phase==0?"Misst nur, wenn du es startest.":phase==1?"Verbindung wird aufgebaut":phase==2?"Herunterladen":phase==3?"Hochladen":Words(run.Down)),"Segoe UI",16,error!=null?Look.Danger:Look.Soft,new RectangleF(20,348,520,28),StringAlignment.Center,false);
            string[] head={"Herunterladen","Hochladen","Antwortzeit"},value={run!=null&&run.Down>=0?Speed.Plain(run.Down)+" Mbit/s":"–",run!=null&&run.Up>=0?Speed.Plain(run.Up)+" Mbit/s":"–",run!=null&&run.Ping>=0?run.Ping+" ms":"–"};
            for(int i=0;i<3;i++){Look.Text(g,value[i],"Segoe UI Semibold",18,value[i]=="–"?Look.Quiet:Look.Ink,new RectangleF(40+i*160,396,160,28),StringAlignment.Center,false);Look.Text(g,head[i],"Segoe UI",13,Look.Quiet,new RectangleF(40+i*160,424,160,20),StringAlignment.Center,false);}
            int day=sample?2551:Desk.Get("SpeedDay",0);string last=phase!=0||day==0?"Eine Messung verbraucht je nach Tempo bis zu 700 MB.":"Zuletzt am "+new DateTime(2020,1,1).AddDays(day).ToString("d.M.yyyy")+": "+(sample?"232":Speed.Plain(Desk.Get("SpeedDown",0)/1000.0))+" Mbit/s. Eine Messung verbraucht bis zu 700 MB.";
            Look.Text(g,last,"Segoe UI",13,Look.Quiet,new RectangleF(20,466,520,22),StringAlignment.Center,false);
            using(var path=Shape.Round(button,19))using(var fill=new SolidBrush(Busy?Look.Rest:hover==0?Look.Spark:Look.Light))g.FillPath(fill,path);Look.Text(g,Busy?"Abbrechen":phase==4||error!=null?"Noch einmal messen":"Messung starten","Segoe UI Semibold",15,Busy?Look.Ink:Look.Back,button,StringAlignment.Center,false);
        }
        public static string Words(double d){return d<6?"Reicht für Webseiten und Musik":d<25?"Reicht für Filme in Full HD":d<100?"Reicht für Filme in 4K":d<500?"Schnell, auch für mehrere Geräte zugleich":"Sehr schnell, auch für große Spiele";}
    }

    // Says when the internet is gone and when it is back. Asks only Windows, sends nothing itself.
    sealed class NetWatch : Overlay {
        public sealed class State{public bool Net,Linked,Wifi;}
        // Short interruptions and the minute after sleep are not worth a message.
        public sealed class Judge{
            bool known=false,online=false,wifi=false;int against=0;DateTime last=DateTime.MinValue,quiet=DateTime.MinValue,since;
            public bool Offline{get{return known&&!online;}}
            public string Ask(State s,DateTime now){
                if(last!=DateTime.MinValue&&(now-last).TotalSeconds>25){quiet=now.AddSeconds(30);against=0;}last=now;
                if(!known){if(s.Net){known=online=true;wifi=s.Wifi;}return null;}if(online&&s.Net&&s.Linked)wifi=s.Wifi;
                if(s.Net==online){against=0;return null;}if(!s.Net&&now<quiet)return null;if(against++==0)since=online?now:since;if(against<(online?3:2))return null;
                against=0;online=s.Net;if(online){int m=(int)(now-since).TotalMinutes;return "Internet ist wieder da"+(m<1?"":m<60?", es war "+m+" Min. weg":", es war "+m/60+" Std. "+m%60+" Min. weg");}
                return s.Linked?s.Wifi?"Kein Internet, das WLAN ist aber verbunden":"Kein Internet, das Netzwerk ist aber verbunden":wifi?"WLAN ist getrennt":"Netzwerk ist getrennt";
            }
        }
        readonly Judge judge=new Judge();readonly Stopwatch since=new Stopwatch();volatile State fresh=null;int tick=0,busy=0;bool small=false;string text=null;
        public NetWatch(){Text="CrystalOS Internet";IntPtr force=Handle;}
        public static State Read(){
            object list=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")));
            try{
                var s=new State{Net=(bool)list.GetType().InvokeMember("IsConnectedToInternet",System.Reflection.BindingFlags.GetProperty,null,list,null)};
                foreach(var n in NetworkInterface.GetAllNetworkInterfaces()){if(n.OperationalStatus!=OperationalStatus.Up||n.NetworkInterfaceType==NetworkInterfaceType.Loopback||n.NetworkInterfaceType==NetworkInterfaceType.Tunnel||n.NetworkInterfaceType==NetworkInterfaceType.Ppp)continue;
                    bool way=false;foreach(var a in n.GetIPProperties().GatewayAddresses)way|=!a.Address.Equals(IPAddress.Any)&&!a.Address.Equals(IPAddress.IPv6Any);if(!way)continue;if(!s.Linked)s.Wifi=true;s.Linked=true;s.Wifi&=n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211;}
                return s;
            }finally{Marshal.ReleaseComObject(list);}
        }
        // Called every second; the question itself runs outside the thread of the window.
        public void Check(){
            if(tick++%3==0&&Interlocked.Exchange(ref busy,1)==0)ThreadPool.QueueUserWorkItem(delegate{try{fresh=Read();}catch(Exception ex){if(tick<9)Note.Log("Internet: "+ex.Message);}finally{Interlocked.Exchange(ref busy,0);}});
            var s=fresh;fresh=null;string news=s==null?null:judge.Ask(s,DateTime.UtcNow);
            if(news!=null){text=news;small=false;since.Restart();Tell(news,false);return;}if(text==null)return;
            if(since.Elapsed.TotalSeconds>7){if(!judge.Offline){text=null;Hide();return;}if(!small){small=true;Tell("",true);return;}}Raise();
        }
        void Tell(string words,bool dot){var s=Screen.PrimaryScreen.Bounds;float z=s.Height/900f;if(!Visible)Show();using(var b=Eye.Draw(words,dot,z,judge.Offline?Look.Danger:Look.Light))Put(b,s.X+(s.Width-b.Width)/2,s.Y+(int)(38*z),255);Raise();} // below the sign for the camera
        public static bool Test(){
            var j=new Judge();var t=new DateTime(2026,1,1);State on=new State{Net=true,Linked=true,Wifi=true},lost=new State(),router=new State{Linked=true,Wifi=true};var said=new List<string>();Action<State,int> go=delegate(State s,int times){for(int i=0;i<times;i++){t=t.AddSeconds(3);string x=j.Ask(s,t);if(x!=null)said.Add(x);}};
            go(lost,5);go(on,3);go(lost,2);go(on,3);bool still=said.Count==0;go(lost,50);go(on,3);bool wifi=said.Count==2&&said[0]=="WLAN ist getrennt"&&said[1]=="Internet ist wieder da, es war 2 Min. weg";
            go(router,4);bool isp=said.Count==3&&said[2].StartsWith("Kein Internet")&&j.Offline;go(on,3);bool back=said.Count==4&&said[3]=="Internet ist wieder da";t=t.AddHours(5);go(lost,4);go(on,2);return still&&wifi&&isp&&back&&said.Count==4&&!j.Offline;
        }
    }
}
