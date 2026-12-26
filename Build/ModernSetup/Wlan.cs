using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DarkCrystal {
    // Wireless networks through the interface of Windows. The setup medium itself has no wireless parts, so this runs after the first logon.
    static class Wlan {
        public sealed class Net{public string Name;public byte[] Ssid;public int Signal,Auth,Cipher;public bool Hidden;public bool Secure{get{return Auth!=1&&Auth!=10;}}}
        [StructLayout(LayoutKind.Sequential)] struct ConnectBy{public int Mode;[MarshalAs(UnmanagedType.LPWStr)] public string Profile;public IntPtr Ssid,Bssids;public int Kind;public uint Flags;}
        [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(uint version,IntPtr reserved,out uint current,out IntPtr client);
        [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr client,IntPtr reserved);
        [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr client,IntPtr reserved,out IntPtr list);
        [DllImport("wlanapi.dll")] static extern int WlanScan(IntPtr client,ref Guid card,IntPtr ssid,IntPtr data,IntPtr reserved);
        [DllImport("wlanapi.dll")] static extern int WlanGetAvailableNetworkList(IntPtr client,ref Guid card,uint flags,IntPtr reserved,out IntPtr list);
        [DllImport("wlanapi.dll",CharSet=CharSet.Unicode)] static extern int WlanSetProfile(IntPtr client,ref Guid card,uint flags,string xml,string security,bool overwrite,IntPtr reserved,out uint reason);
        [DllImport("wlanapi.dll",CharSet=CharSet.Unicode)] static extern int WlanDeleteProfile(IntPtr client,ref Guid card,string name,IntPtr reserved);
        [DllImport("wlanapi.dll")] static extern int WlanConnect(IntPtr client,ref Guid card,ref ConnectBy how,IntPtr reserved);
        [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr memory);
        // Internet as Windows itself sees it.
        public static bool Online(){
            object list=null;
            try{list=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")));return (bool)list.GetType().InvokeMember("IsConnectedToInternet",System.Reflection.BindingFlags.GetProperty,null,list,null);}
            catch(Exception){return false;}finally{if(list!=null&&Marshal.IsComObject(list))Marshal.ReleaseComObject(list);}
        }
        static bool Open(out IntPtr client){client=IntPtr.Zero;uint v;try{return WlanOpenHandle(2,IntPtr.Zero,out v,out client)==0;}catch(DllNotFoundException){return false;}}
        // First network card and its state (1 = connected, 4 = not connected).
        static bool Card(IntPtr client,out Guid id,out int state){
            id=Guid.Empty;state=0;IntPtr list;if(WlanEnumInterfaces(client,IntPtr.Zero,out list)!=0)return false;
            try{
                int n=Marshal.ReadInt32(list);bool found=false;
                for(int i=0;i<n;i++){IntPtr at=IntPtr.Add(list,8+i*532);int s=Marshal.ReadInt32(at,528);if(!found||s==1){id=(Guid)Marshal.PtrToStructure(at,typeof(Guid));state=s;found=true;}}
                return found;
            }finally{WlanFreeMemory(list);}
        }
        public static bool HasCard(){IntPtr c;if(!Open(out c))return false;try{Guid id;int s;return Card(c,out id,out s);}finally{WlanCloseHandle(c,IntPtr.Zero);}}
        // Home networks only: open, WPA, WPA2 and WPA3 with a password. "denied": Windows hides the list without permission for the location.
        public static List<Net> List(out bool denied){
            var all=new Dictionary<string,Net>();denied=false;IntPtr c;if(!Open(out c))return new List<Net>();
            try{
                Guid id;int state;if(!Card(c,out id,out state))return new List<Net>();
                WlanScan(c,ref id,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);IntPtr list;int code=WlanGetAvailableNetworkList(c,ref id,0,IntPtr.Zero,out list);
                if(code!=0){denied=code==5;return new List<Net>();}
                try{
                    int n=Marshal.ReadInt32(list);
                    for(int i=0;i<n;i++){Net net=Entry(IntPtr.Add(list,8+i*628));if(net==null)continue;Net old;if(!all.TryGetValue(net.Name,out old)||old.Signal<net.Signal)all[net.Name]=net;}
                }finally{WlanFreeMemory(list);}
            }finally{WlanCloseHandle(c,IntPtr.Zero);}
            var result=new List<Net>(all.Values);result.Sort(delegate(Net a,Net b){return b.Signal.CompareTo(a.Signal);});return result;
        }
        public static Net Entry(IntPtr at){
            int size=Marshal.ReadInt32(at,512);if(size<1||size>32||Marshal.ReadInt32(at,556)==0)return null;var ssid=new byte[size];Marshal.Copy(IntPtr.Add(at,516),ssid,0,size);
            int auth=Marshal.ReadInt32(at,612);if(auth!=1&&auth!=4&&auth!=7&&auth!=9&&auth!=10)return null;
            int cipher=Marshal.ReadInt32(at,616);if(cipher==1||cipher==5||cipher==0x101)return null; // WEP
            return new Net{Name=Encoding.UTF8.GetString(ssid),Ssid=ssid,Signal=Marshal.ReadInt32(at,604),Auth=auth,Cipher=cipher};
        }
        public static bool KeyFits(string key){
            if(key.Length==64)return System.Text.RegularExpressions.Regex.IsMatch(key,"^[0-9A-Fa-f]+$");return key.Length>=8&&key.Length<=63;
        }
        public static string Profile(Net net,string key){
            string name=SecurityElement.Escape(net.Name),hex=BitConverter.ToString(net.Ssid).Replace("-","");
            string auth=net.Auth==1?"open":net.Auth==10?"OWE":net.Auth==4?"WPAPSK":net.Auth==9?"WPA3SAE":"WPA2PSK",cipher=net.Auth==1?"none":net.Cipher==2?"TKIP":"AES";
            string secret=net.Secure?"<sharedKey><keyType>"+(key.Length==64?"networkKey":"passPhrase")+"</keyType><protected>false</protected><keyMaterial>"+SecurityElement.Escape(key)+"</keyMaterial></sharedKey>":"";
            return "<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>"+name+"</name><SSIDConfig><SSID><hex>"+hex+"</hex><name>"+name+"</name></SSID>"+(net.Hidden?"<nonBroadcast>true</nonBroadcast>":"")+"</SSIDConfig><connectionType>ESS</connectionType><connectionMode>auto</connectionMode><MSM><security><authEncryption><authentication>"+auth+"</authentication><encryption>"+cipher+"</encryption><useOneX>false</useOneX></authEncryption>"+secret+"</security></MSM></WLANProfile>";
        }
        // Returns null or a message. Windows keeps the password encrypted in its own profile; it is never written to a log.
        public static string Join(Net net,string key){
            IntPtr c;if(!Open(out c))return "Der WLAN-Dienst von Windows antwortet nicht.";
            try{
                Guid id;int state;if(!Card(c,out id,out state))return "Es ist kein WLAN-Adapter mehr da.";
                uint reason;int code=WlanSetProfile(c,ref id,0,Profile(net,key),null,true,IntPtr.Zero,out reason);if(code!=0)return "Windows nimmt diese Angaben nicht an (Code "+code+").";
                var how=new ConnectBy{Mode=0,Profile=net.Name,Kind=1};code=WlanConnect(c,ref id,ref how,IntPtr.Zero);
                var time=Stopwatch.StartNew();bool tried=false;long idle=-1;
                while(code==0&&time.ElapsedMilliseconds<25000){
                    Thread.Sleep(250);if(!Card(c,out id,out state))break;if(state==1&&time.ElapsedMilliseconds>700)return null;
                    if(state==5||state==7){tried=true;idle=-1;}else if(state==4&&tried){if(idle<0)idle=time.ElapsedMilliseconds;else if(time.ElapsedMilliseconds-idle>3500)break;}
                }
                WlanDeleteProfile(c,ref id,net.Name,IntPtr.Zero);
                return net.Secure?"Das hat nicht geklappt. Stimmt das Passwort?":"Das hat nicht geklappt. Bitte noch einmal versuchen.";
            }finally{WlanCloseHandle(c,IntPtr.Zero);}
        }
    }

    // The page before the programs. Only shown without internet and with a wireless card; it can always be skipped.
    public sealed partial class Welcome {
        const int WlanRows=7,Patience=300000;
        bool wlan=false,wlanDenied=false,joining=false,manual=false,reading=false,asked=false;volatile int netState=0; // 1 go on, 2 ask
        List<Wlan.Net> nets=new List<Wlan.Net>();string picked=null,wlanNote=null;bool wlanBad=false;int wlanHover=-1;long lastInput,nextRead;
        readonly TextBox nameBox=new TextBox(),keyBox=new TextBox();readonly QuietButton join=new QuietButton(),offline=new QuietButton(),reveal=new QuietButton();
        void MakeWlan(){
            MakeButton(join,"Verbinden",delegate{Join();});MakeButton(offline,"Ohne WLAN weiter",delegate{if(!preview)LeaveWlan();});MakeButton(reveal,"Zeigen",delegate{keyBox.UseSystemPasswordChar=!keyBox.UseSystemPasswordChar;reveal.Text=keyBox.UseSystemPasswordChar?"Zeigen":"Verbergen";reveal.Invalidate();keyBox.Focus();});
            join.Primary=true;reveal.Side=StringAlignment.Far;keyBox.UseSystemPasswordChar=true;keyBox.MaxLength=64;nameBox.MaxLength=32;
            foreach(var box in new[]{nameBox,keyBox}){box.BorderStyle=BorderStyle.None;box.BackColor=Look.Back;box.ForeColor=Look.Ink;Controls.Add(box);box.TextChanged+=delegate{lastInput=clock.ElapsedMilliseconds;if(wlanBad){wlanBad=false;wlanNote=null;}};box.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Join();}};}
            foreach(Control c in new Control[]{join,offline,reveal,nameBox,keyBox})c.Visible=false;
        }
        // Without a wireless card nothing is waited for, exactly as before.
        // The location is switched on for this PC: automatic time zone, and Windows shows the list of networks only with it.
        void AllowLocation(){
            const string key="SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\CapabilityAccessManager\\ConsentStore\\location";
            try{
                using(var pc=Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine,Microsoft.Win32.RegistryView.Registry64))using(var k=pc.CreateSubKey(key))k.SetValue("Value","Allow");
                foreach(string end in new[]{"","\\NonPackaged"})using(var k=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(key+end))k.SetValue("Value","Allow");
            }catch(Exception ex){Log("Standort nicht eingeschaltet: "+ex.Message);}
        }
        void AskNet(){
            asked=true;netState=0;AllowLocation();
            ThreadPool.QueueUserWorkItem(delegate{
                int result=1;
                try{if(Wlan.HasCard()){result=2;for(int i=0;i<10;i++){if(Wlan.Online()){result=1;break;}Thread.Sleep(500);}}}catch(Exception ex){Log("WLAN-Prüfung: "+ex.Message);result=1;}
                netState=result;
            });
        }
        void ShowWlan(){wlan=true;lastInput=clock.ElapsedMilliseconds;nextRead=0;Log("Kein Internet, WLAN-Auswahl wird angezeigt.");ArrangeWlan();}
        void LeaveWlan(){if(!wlan)return;wlan=false;keyBox.Text="";ArrangeWlan();StartWorker();}
        Wlan.Net Picked{get{return picked==null?null:nets.Find(delegate(Wlan.Net n){return n.Name==picked;});}}
        void ArrangeWlan(){
            foreach(var b in new[]{join,offline,reveal})b.Zoom=zoom;Func<float,int> s=delegate(float v){return (int)(v*zoom);};var net=Picked;bool key=wlan&&(manual||net!=null&&net.Secure);
            foreach(var box in new[]{nameBox,keyBox})if(box.Font.Unit!=GraphicsUnit.Pixel||Math.Abs(box.Font.Size-18*zoom)>.2f)box.Font=new Font("Segoe UI",18*zoom,GraphicsUnit.Pixel);
            nameBox.SetBounds(left+s(590),top+s(384),s(322),s(28));keyBox.SetBounds(left+s(590),top+s(450),s(236),s(28));reveal.SetBounds(left+s(832),top+s(444),s(80),s(36));
            join.SetBounds(left+s(772),top+s(524),s(140),s(44));offline.SetBounds(left+s(48),top+s(524),s(150),s(44));
            nameBox.Visible=wlan&&manual;keyBox.Visible=reveal.Visible=key;join.Visible=wlan&&(manual||net!=null);offline.Visible=wlan;
            foreach(Control c in new Control[]{join,offline,reveal,nameBox,keyBox})c.Enabled=!joining;Invalidate();
        }
        void WlanTick(){
            if(preview)return;if(joining){lastInput=clock.ElapsedMilliseconds;return;}
            if(clock.ElapsedMilliseconds-lastInput>Patience){Log("Keine Eingabe, weiter ohne WLAN.");LeaveWlan();return;}
            if(reading||clock.ElapsedMilliseconds<nextRead)return;reading=true;
            ThreadPool.QueueUserWorkItem(delegate{
                bool online=false,denied=false;List<Wlan.Net> list=null;try{online=Wlan.Online();if(!online)list=Wlan.List(out denied);}catch(Exception ex){Log("WLAN-Liste: "+ex.Message);}
                Post(delegate{
                    reading=false;nextRead=clock.ElapsedMilliseconds+(nets.Count==0?2500:8000);if(!wlan||joining)return;if(online){LeaveWlan();return;} // a cable was plugged in
                    if(list!=null){if(Picked!=null&&!list.Exists(delegate(Wlan.Net n){return n.Name==picked;}))list.Insert(0,Picked);nets=list;}
                    if(denied&&!wlanDenied){wlanDenied=true;TopMost=false;Pick(-2);}else if(!denied)wlanDenied=false;ArrangeWlan();
                });
            });
        }
        void Post(Action action){try{if(IsHandleCreated)BeginInvoke(action);}catch(InvalidOperationException){}}
        int WlanCount{get{return Math.Min(WlanRows,nets.Count);}}
        int WlanAt(Point p){float x=(p.X-left)/zoom,y=(p.Y-top)/zoom;if(joining||x<540||x>916)return -1;int i=(int)Math.Floor((y-60)/36+.5f);return i>=0&&i<=WlanCount?i:-1;}
        void Pick(int row){
            lastInput=clock.ElapsedMilliseconds;wlanBad=false;wlanNote=null;string before=picked;bool was=manual;
            if(row==-2||row==WlanCount){manual=true;picked=null;}else if(row>=0){manual=false;picked=nets[row].Name;}else return;
            if(before!=picked||was!=manual)keyBox.Text="";ArrangeWlan();if(manual)nameBox.Focus();else if(keyBox.Visible)keyBox.Focus();else join.Focus();
        }
        void Join(){
            if(joining||preview)return;var net=Picked;string key=keyBox.Text;
            if(manual){string name=nameBox.Text;byte[] ssid=Encoding.UTF8.GetBytes(name);if(ssid.Length<1||ssid.Length>32){Say("Bitte den Namen des WLANs eingeben.",true);nameBox.Focus();return;}net=new Wlan.Net{Name=name,Ssid=ssid,Auth=key.Length==0?1:7,Cipher=4,Hidden=true};}
            if(net==null)return;if(net.Secure&&!Wlan.KeyFits(key)){Say("Das Passwort hat mindestens 8 Zeichen.",true);keyBox.Focus();return;}
            joining=true;wlanNote=null;wlanBad=false;ArrangeWlan();
            ThreadPool.QueueUserWorkItem(delegate{
                string error;bool online=false;try{error=Wlan.Join(net,key);if(error==null)for(int i=0;i<24&&!(online=Wlan.Online());i++)Thread.Sleep(500);}catch(Exception ex){error=ex.Message;}
                Post(delegate{
                    joining=false;nextRead=0;Log(error==null?"WLAN verbunden, Internet: "+(online?"ja":"nein"):"WLAN nicht verbunden.");if(!wlan)return;
                    if(error==null&&online){LeaveWlan();return;}ArrangeWlan();Say(error??"Verbunden, aber noch ohne Internet. Router prüfen oder ohne weitermachen.",true);if(keyBox.Visible){keyBox.Focus();keyBox.SelectAll();}
                });
            });
        }
        void Say(string text,bool bad){wlanNote=text;wlanBad=bad;Invalidate();}
        void SampleWlan(){
            wlan=true;foreach(string s in "Zuhause|92|7,FRITZ!Box 7590 AX|74|9,Nachbar 5G|51|7,Café am Markt|38|1,Garten|22|7".Split(',')){var p=s.Split('|');nets.Add(new Wlan.Net{Name=p[0],Signal=int.Parse(p[1]),Auth=int.Parse(p[2]),Ssid=Encoding.UTF8.GetBytes(p[0]),Cipher=4});}
            if(sample=="wlan-name"){nets.Clear();wlanDenied=true;manual=true;nameBox.Text="Zuhause";}else picked="FRITZ!Box 7590 AX";keyBox.Text="beispiel123";ArrangeWlan();
        }
        void DrawWlan(Graphics g,float pulse){
            const float cx=250,cy=206,radius=128;float turn=clock.ElapsedMilliseconds%4200/4200f;
            if(joining)Look.SparkRing(g,cx,cy,radius,turn,.34f,Look.Light,pulse);else Look.SparkRing(g,cx,cy,radius,.12f,.12f,wlanBad?Look.Danger:Look.Light,pulse);
            Look.Text(g,joining?"Verbinde":"WLAN","Segoe UI Light",joining?38:50,Look.Ink,new RectangleF(cx-radius,cy-radius-4,radius*2,radius*2),StringAlignment.Center,false);
            Look.Text(g,"Mit dem Internet verbinden","Segoe UI Semibold",20,Look.Ink,new RectangleF(40,384,420,30),StringAlignment.Center,false);
            int minutes=Math.Max(1,(int)Math.Ceiling((Patience-(clock.ElapsedMilliseconds-lastInput))/60000.0));
            string text=wlanNote??(joining?"Das dauert ein paar Sekunden.":wlanDenied?"Windows gibt die Liste gerade nicht frei. Du kannst den Namen deines WLANs selbst eintippen.":"Die meisten Programme werden aus dem Internet geladen. Ohne Eingabe geht es in "+minutes+(minutes==1?" Minute":" Minuten")+" ohne WLAN weiter.");
            Look.Text(g,text,"Segoe UI",15,wlanBad?Look.Danger:Look.Quiet,new RectangleF(50,420,400,86),StringAlignment.Center,true);
            int count=WlanCount;
            for(int i=0;i<=count;i++){
                float y=60+i*36;bool other=i==count,on=other?manual:nets[i].Name==picked,lit=i==wlanHover&&!joining;
                if(on)Look.Glow(g,560,y,34,Look.Light,.55f+.14f*pulse);Look.Dot(g,560,y,on?5:3,on?Look.Spark:Color.FromArgb(94,94,101));
                Look.Text(g,other?"Anderes WLAN eintippen …":nets[i].Name,on?"Segoe UI Semibold":"Segoe UI",on?18:16,on?Look.Ink:lit?Look.Light:Look.Soft,new RectangleF(590,y-14,other?322:210,28),StringAlignment.Near,false);
                if(other)continue;if(!nets[i].Secure)Look.Text(g,"offen","Segoe UI",13,Look.Quiet,new RectangleF(800,y-14,60,28),StringAlignment.Far,false);
                for(int k=0;k<4;k++){float h=4+k*3.6f;using(var pen=new Pen(nets[i].Signal>k*25?on?Look.Light:Look.Soft:Color.FromArgb(54,54,60),3){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(pen,890+k*6.5f,y+7,890+k*6.5f,y+7-h);}
            }
            if(count==0&&!wlanDenied)Look.Text(g,"WLANs werden gesucht …","Segoe UI",15,Look.Quiet,new RectangleF(590,84,322,28),StringAlignment.Near,false);
            if(manual)Field(g,"Name des WLANs",384,322);if(keyBox.Visible||preview&&Picked!=null&&Picked.Secure||manual)Field(g,manual?"Passwort (leer bei offenem WLAN)":"Passwort",450,322);
        }
        static void Field(Graphics g,string label,float y,float width){
            Look.Text(g,label,"Segoe UI",13,Look.Quiet,new RectangleF(590,y-24,width,20),StringAlignment.Near,false);using(var pen=new Pen(Color.FromArgb(110,92,66),1.4f))g.DrawLine(pen,590,y+31,590+width,y+31);
        }
        // For the tests: layout of the list entry of Windows, profiles and the check for a card. Nothing is searched or connected.
        static int WlanTest(string file){
            var t=new StringBuilder();Action<string,bool> say=delegate(string n,bool ok){t.AppendLine((ok?"PASS ":"FAIL ")+n);};
            IntPtr m=Marshal.AllocHGlobal(628);
            try{
                for(int i=0;i<628;i++)Marshal.WriteByte(m,i,0);byte[] ssid=Encoding.UTF8.GetBytes("Büro & <Gast>");Marshal.WriteInt32(m,512,ssid.Length);Marshal.Copy(ssid,0,IntPtr.Add(m,516),ssid.Length);Marshal.WriteInt32(m,556,1);Marshal.WriteInt32(m,604,80);Marshal.WriteInt32(m,612,7);Marshal.WriteInt32(m,616,4);
                var net=Wlan.Entry(m);say("Eintrag gelesen",net!=null&&net.Name=="Büro & <Gast>"&&net.Signal==80&&net.Secure);
                var x=new System.Xml.XmlDocument();x.LoadXml(Wlan.Profile(net,"a&b<c>\"d'12"));var ns=new System.Xml.XmlNamespaceManager(x.NameTable);ns.AddNamespace("w","http://www.microsoft.com/networking/WLAN/profile/v1");
                say("Profil mit Sonderzeichen",x.SelectSingleNode("//w:keyMaterial",ns).InnerText=="a&b<c>\"d'12"&&x.SelectSingleNode("/w:WLANProfile/w:name",ns).InnerText==net.Name&&x.SelectSingleNode("//w:authentication",ns).InnerText=="WPA2PSK");
                Marshal.WriteInt32(m,612,6);say("Firmennetz wird nicht angeboten",Wlan.Entry(m)==null);Marshal.WriteInt32(m,612,1);Marshal.WriteInt32(m,616,1);say("WEP wird nicht angeboten",Wlan.Entry(m)==null);
                Marshal.WriteInt32(m,616,0);net=Wlan.Entry(m);say("Offenes WLAN",net!=null&&!net.Secure&&!Wlan.Profile(net,"").Contains("sharedKey"));
                say("Passwortlänge",!Wlan.KeyFits("1234567")&&Wlan.KeyFits("12345678")&&!Wlan.KeyFits(new string('g',64))&&Wlan.KeyFits(new string('a',64)));
                say("WLAN-Adapter: "+Wlan.HasCard()+", Internet: "+Wlan.Online(),true);
            }finally{Marshal.FreeHGlobal(m);}
            System.IO.File.WriteAllText(file,t.ToString(),new UTF8Encoding(false));return t.ToString().Contains("FAIL")?1:0;
        }
    }
}
