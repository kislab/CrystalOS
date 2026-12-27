# Crystal OS - USB creator. Start with Windows + R:  powershell "irm https://raw.githubusercontent.com/kislab/CrystalOS/main/install.ps1 | iex"
# Builds Crystal OS from the original Windows file of Microsoft, asks for a USB stick, erases it and makes it bootable.
$crystalUsb={
    param([string]$File)
    $ErrorActionPreference='Stop'
    # PowerShell also exists for the Mac. There the Mac version takes over.
    if($IsMacOS){& /bin/bash -c 'curl -fsSL https://raw.githubusercontent.com/kislab/CrystalOS/main/install.sh | bash';return}
    if($IsLinux){Write-Host 'Dieser Installer laeuft auf Windows und auf dem Mac.';return}
    $me=[Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
    # Only administrators may erase a stick. The window needs the PowerShell that comes with Windows.
    if(!$me.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) -or $PSVersionTable.PSVersion.Major -ne 5 -or [Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){
        $what=if($File){'-File "'+$File+'"'}else{'-Command "[Net.ServicePointManager]::SecurityProtocol=[Net.ServicePointManager]::SecurityProtocol -bor 3072; try{irm https://raw.githubusercontent.com/kislab/CrystalOS/main/install.ps1 | iex}catch{Add-Type -AssemblyName System.Windows.Forms;[void][Windows.Forms.MessageBox]::Show(''Crystal OS konnte nicht geladen werden. Bitte die Internetverbindung pruefen und noch einmal starten. ''+$_.Exception.Message,''Crystal OS'')}"'}
        Write-Host 'Crystal OS wird gestartet. Bitte die Frage von Windows bestaetigen.' -ForegroundColor Yellow
        try{Start-Process "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -Verb RunAs -WindowStyle Hidden -ArgumentList ('-NoProfile -ExecutionPolicy Bypass -STA '+$what);Write-Host 'Das Fenster oeffnet sich in wenigen Sekunden.' -ForegroundColor Yellow}catch{Write-Host 'Ohne diese Erlaubnis kann kein USB-Stick erstellt werden.' -ForegroundColor Red}
        return
    }
    try{
        $code=@'
using Microsoft.Win32.SafeHandles;
using Microsoft.Win32;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Drawing;
using System.Globalization;
using System.IO.Compression;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System;

namespace DarkCrystal {
    // Same look as Setup.cpp: black, warm light, coral only for problems.
    static class Look {
        public static readonly Color Back=Color.FromArgb(12,12,14),Ink=Color.FromArgb(241,238,230),Soft=Color.FromArgb(196,195,192),Quiet=Color.FromArgb(150,150,156);
        public static readonly Color Light=Color.FromArgb(255,227,184),Spark=Color.FromArgb(255,250,240),Danger=Color.FromArgb(255,138,112),Rest=Color.FromArgb(43,43,48);
        public static Color Blend(Color a,Color b,float t){t=Math.Max(0,Math.Min(1,t));return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));}
        // The user can replace "Segoe UI" for the whole PC; then the drawing takes the chosen font, too.
        static string plain=null;
        // The newer cut of the font is sharper in small sizes. It steps back when it is missing or the user has chosen a font.
        static readonly System.Collections.Generic.Dictionary<string,string> cuts=new System.Collections.Generic.Dictionary<string,string>();
        static string Cut(string name){
            lock(cuts){string s;if(cuts.TryGetValue(name,out s))return s;bool bold=name.Contains("Semib");s=bold?"Segoe UI Semibold":"Segoe UI";if(Face("Segoe UI")=="Segoe UI")try{using(new FontFamily(name))s=name;}catch(ArgumentException){}else s=Face("Segoe UI");return cuts[name]=s;}
        }
        public static string Face(string name){
            if(name.StartsWith("Segoe UI Variable",StringComparison.Ordinal))return Cut(name);if(name!="Segoe UI")return name;if(plain!=null)return plain;
            try{using(new FontFamily(name))return plain=name;}catch(ArgumentException){}
            using(var pc=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))using(var k=pc.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\FontSubstitutes")){string s=k==null?"":Convert.ToString(k.GetValue(name));return plain=s.Length>0?s:"Segoe UI Semilight";}
        }
        public static void Text(Graphics g,string text,string face,float size,Color color,RectangleF area,StringAlignment align,bool wrap){
            using(var font=new Font(Face(face),size,FontStyle.Regular,GraphicsUnit.Pixel))using(var brush=new SolidBrush(color))using(var format=new StringFormat(StringFormat.GenericTypographic)){
                format.FormatFlags=wrap?0:StringFormatFlags.NoWrap;format.Alignment=align;format.LineAlignment=wrap?StringAlignment.Near:StringAlignment.Center;format.Trimming=StringTrimming.EllipsisCharacter;
                g.DrawString(text,font,brush,area,format);
            }
        }
        public static void Dot(Graphics g,float x,float y,float r,Color color){using(var brush=new SolidBrush(color))g.FillEllipse(brush,x-r,y-r,r*2,r*2);}
        public static void Glow(Graphics g,float x,float y,float r,Color color,float strength){
            using(var area=new GraphicsPath()){
                area.AddEllipse(x-r,y-r,r*2,r*2);
                using(var brush=new PathGradientBrush(area)){
                    // Many small steps along a smooth falloff: few stops show visible rings.
                    const int count=17;var blend=new ColorBlend(count);double end=Math.Exp(-4.4);
                    for(int i=0;i<count;i++){double d=1-i/(double)(count-1);blend.Positions[i]=i/(float)(count-1);blend.Colors[i]=Color.FromArgb((int)(255*strength*(Math.Exp(-4.4*d)-end)/(1-end)),color);}
                    brush.CenterPoint=new PointF(x,y);brush.InterpolationColors=blend;g.FillPath(brush,area);
                }
            }
        }
        public static void SparkRing(Graphics g,float cx,float cy,float radius,float turn,float tail,Color color,float pulse){
            double angle=turn*2*Math.PI;float x=cx+radius*(float)Math.Sin(angle),y=cy-radius*(float)Math.Cos(angle);
            Glow(g,x,y,radius*1.42f,color,.50f+.10f*pulse);
            Dot(g,cx,cy,radius,Back);
            using(var ring=new Pen(Rest,1.5f))g.DrawEllipse(ring,cx-radius,cy-radius,radius*2,radius*2);
            const int parts=60;
            for(int i=0;i<parts&&tail>0;i++){
                float power=(float)Math.Pow((i+1)/(double)parts,2.2);
                using(var pen=new Pen(Blend(Rest,color,.16f+.84f*power),1.5f+3*power))g.DrawArc(pen,cx-radius,cy-radius,radius*2,radius*2,(turn-tail+tail*i/parts)*360-90,tail*360/parts+.4f);
            }
            Dot(g,x,y,8+pulse,Spark);
        }
    }
}

namespace DarkCrystal {
    // Writes Crystal OS to a USB stick. C# 5 only: install.ps1 compiles this on any Windows with its own compiler.
    public sealed class Stick {
        public int Number;public string Name="",Id="",Letters="";public long Size,Used;
        public string Text{get{return Name+"  \u00B7  "+Units.Text(Size);}}
        public string Note{get{return (Letters.Length>0?"Laufwerk "+Letters:"Ohne Laufwerksbuchstaben")+(Used>0?"  \u00B7  "+Units.Text(Used)+" belegt":"");}}
    }
    static class Units {
        static readonly CultureInfo De=CultureInfo.GetCultureInfo("de-DE");
        public static string Text(double n){string[] u={"Byte","KB","MB","GB","TB"};int i=0;while(n>=1000&&i<4){n/=1000;i++;}return n.ToString(i==0||n>=100?"0":n>=10?"0.#":"0.0",De)+" "+u[i];}
        // "2,3 von 6,2 GB": both in the unit of the whole.
        public static string Of(double n,double all){string end=Text(all);string unit=end.Substring(end.LastIndexOf(' ')+1);double size=1;foreach(string u in new[]{"Byte","KB","MB","GB","TB"}){if(u==unit)break;size*=1000;}n=Math.Min(n,all)/size;return n.ToString(n>=100||size==1?"0":"0.0",De)+" von "+end;}
        public static string Time(double s){if(s<75)return "noch etwa 1 Minute";int m=(int)Math.Ceiling(s/60);return m<90?"noch etwa "+m+" Minuten":"noch etwa "+(m/60)+" Std. "+(m%60)+" Min.";}
    }
    sealed class Stopped : Exception {}
    sealed class Problem : Exception {public Problem(string text):base(text){}}

    static class Sticks {
        public const long Smallest=14000000000; // what a "16 GB" stick really holds
        static ManagementObjectCollection Ask(string query){return new ManagementObjectSearcher(new ManagementScope("\\\\.\\root\\Microsoft\\Windows\\Storage"),new ObjectQuery(query)).Get();}
        // USB sticks and SD cards only. A disk Windows starts from is never offered.
        public static bool Allowed(int bus,bool system,bool boot,long size){return (bus==7||bus==12)&&!system&&!boot&&size>=Smallest;}
        public static List<Stick> Find(){
            var list=new List<Stick>();
            foreach(ManagementObject d in Ask("SELECT * FROM MSFT_Disk"))using(d){
                long size=Convert.ToInt64(d["Size"]);
                if(!Allowed(Convert.ToInt32(d["BusType"]),Convert.ToBoolean(d["IsSystem"]),Convert.ToBoolean(d["IsBoot"]),size))continue;
                list.Add(new Stick{Number=Convert.ToInt32(d["Number"]),Name=Convert.ToString(d["FriendlyName"]).Trim(),Id=Convert.ToString(d["UniqueId"]),Size=size});
            }
            if(list.Count>0)foreach(ManagementObject p in Ask("SELECT DiskNumber,DriveLetter FROM MSFT_Partition"))using(p){
                int number=Convert.ToInt32(p["DiskNumber"]);char letter=Convert.ToChar(p["DriveLetter"]);var s=list.FirstOrDefault(x=>x.Number==number);
                if(s==null||letter<'A'||letter>'Z')continue;
                s.Letters+=(s.Letters.Length>0?", ":"")+letter+":";
                try{var v=new DriveInfo(letter.ToString());if(v.IsReady)s.Used+=v.TotalSize-v.TotalFreeSpace;}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return list.OrderBy(x=>x.Number).ToList();
        }
    }

    // The start entry of the stick without logo and loading circle. Works on the file only, see Set-BootLook.ps1.
    static class BootStore {
        const string Lib="offreg.dll",Global="Objects\\{7ea2e1ac-2e61-4728-aaa3-896d9d0a9f0e}\\Elements",Loader="Objects\\{7619dcc9-fafe-11d9-b411-000476eba25f}\\Elements";
        [DllImport(Lib,CharSet=CharSet.Unicode)]static extern int OROpenHive(string file,out IntPtr hive);
        [DllImport(Lib,CharSet=CharSet.Unicode)]static extern int ORSaveHive(IntPtr hive,string file,int major,int minor);
        [DllImport(Lib)]static extern int ORCloseHive(IntPtr hive);
        [DllImport(Lib,CharSet=CharSet.Unicode)]static extern int OROpenKey(IntPtr key,string name,out IntPtr result);
        [DllImport(Lib,CharSet=CharSet.Unicode)]static extern int ORCreateKey(IntPtr key,string name,string cls,int options,IntPtr security,out IntPtr result,out int disposition);
        [DllImport(Lib)]static extern int ORCloseKey(IntPtr key);
        [DllImport(Lib,CharSet=CharSet.Unicode)]static extern int ORSetValue(IntPtr key,string name,int type,byte[] data,int size);
        static void Check(int code){if(code!=0)throw new Win32Exception(code);}
        public static void Quiet(string file,string target){
            IntPtr hive,parent,key;int state;Check(OROpenHive(file,out hive));
            try{
                foreach(string e in new[]{"16000067","16000069","26000041"}){Check(OROpenKey(hive,e[0]=='2'?Loader:Global,out parent));Check(ORCreateKey(parent,e,null,0,IntPtr.Zero,out key,out state));Check(ORSetValue(key,"Element",3,new byte[]{1},1));ORCloseKey(key);ORCloseKey(parent);}
                if(File.Exists(target))File.Delete(target);Check(ORSaveHive(hive,target,5,1));
            }finally{ORCloseHive(hive);}
        }
    }

    // The work itself, without any window. Reports through the public fields.
    public sealed class Writer {
        public static readonly string[] Steps={"Crystal OS laden","Windows laden","Programme laden","Windows vorbereiten","Stick l\u00F6schen","Dateien schreiben","Stick pr\u00FCfen"};
        public volatile int Step=-1;public volatile bool Cancel;public volatile string Detail="",Error=null;public volatile bool Finished;
        long done,total;readonly Stopwatch clock=new Stopwatch();
        readonly string source,folder,iso,extra;readonly Stick stick;string mounted=null;volatile bool whole=false;
        public Writer(string source,string iso,string extra,Stick stick,string folder){this.source=source;this.iso=iso;this.extra=extra;this.stick=stick;this.folder=folder;}
        public bool Whole1{get{return whole;}} // the file already is a finished Crystal OS
        public float Part{get{long t=Interlocked.Read(ref total);return t<=0?0:Math.Min(1,Interlocked.Read(ref done)/(float)t);}}
        // Rough share of the whole time.
        static readonly float[] Weight={2,20,12,22,1,32,11};
        public float Whole{get{if(Finished)return 1;if(Step<0)return 0;float sum=0,before=0;for(int i=0;i<Weight.Length;i++){if(Skips(i))continue;sum+=Weight[i];if(i<Step)before+=Weight[i];}return (before+Weight[Step]*Part)/sum;}}
        // A Windows file of one's own needs no download, a finished Crystal OS nothing at all.
        public bool Skips(int step){return step==1&&iso!=null||step<3&&whole;}
        public string Rate{get{if(busy!=null)return busy;
            double s=clock.Elapsed.TotalSeconds;long d=Interlocked.Read(ref done)-from,t=Interlocked.Read(ref total);if(Step==3)return Detail+(s>20&&d>0?"  \u00B7  "+Units.Time((t-from-d)/(d/s)):"");if(d<0||t<2||Step==4)return Detail;string amount=(Step==2&&current.Length>0?current+"  \u00B7  ":"")+Units.Of(from+d,t);if(s<3||d==0)return amount+(Detail.Length>0?"\n"+Detail:"");
            double speed=d/s;return amount+"\n"+Units.Text(speed)+"/s  \u00B7  "+Units.Time((t-from-d)/speed);
        }}
        internal void Sample(float part){total=6900000000;done=(long)(part*total);Detail="24,8 MB/s  \u00B7  noch etwa 3 Minuten";} // for pictures only
        long from;volatile string busy=null;
        // What happened and when, for the entry "Protokoll \u00F6ffnen".
        public static string LogFile(string folder){return Path.Combine(folder,"Protokoll.txt");}
        void Note(string text){try{File.AppendAllText(LogFile(folder),DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss")+"  "+text+Environment.NewLine,Encoding.UTF8);}catch(IOException){}catch(UnauthorizedAccessException){}}
        // The folder belongs to the administrators, but everybody at this PC may read what happened.
        void Readable(){try{string f=LogFile(folder);var s=File.GetAccessControl(f);s.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid,null),FileSystemRights.Read,AccessControlType.Allow));File.SetAccessControl(f,s);}catch(IOException){}catch(UnauthorizedAccessException){}}
        // Free space the way from Microsoft still needs on this drive.
        public static long Needed(string folder){
            if(File.Exists(Path.Combine(folder,"Windows\\Quelle.txt"))&&File.Exists(Path.Combine(folder,"Microsoft\\Quelle.txt")))return 2000000000;
            long have=0;foreach(string n in new[]{"Windows.esd","Windows.esd.teil"}){var i=new FileInfo(Path.Combine(folder,n));if(i.Exists)have=Math.Max(have,i.Length);}return Math.Max(18000000000,25000000000-have);
        }
        void Begin(int step,long all,long already){Check();if(Step!=step&&all>1)Note(Steps[step]);Step=step;Interlocked.Exchange(ref done,already);from=already;Interlocked.Exchange(ref total,all);clock.Reset();clock.Start();}
        void Add(long n){Interlocked.Add(ref done,n);Check();}
        void Check(){if(Cancel)throw new Stopped();}

        public void Run(){
            try{
                Folder();Note("--------------------");Readable();Note("Start auf "+Environment.OSVersion.VersionString);Note("Stick: "+stick.Text+", Nummer "+stick.Number+", "+stick.Note);Note("Windows: "+(iso==null?"wird bei Microsoft geladen":iso+" ("+Units.Text(new FileInfo(iso).Length)+")")+(extra!=null?", Zusatzdatei: "+extra:""));Begin(0,1,0);string root=null;
                if(iso!=null){Detail="Die Windows-Datei wird ge\u00F6ffnet";root=Mount();}
                if(root!=null)foreach(string need in new[]{"sources\\boot.wim","efi\\boot\\bootx64.efi"})if(!File.Exists(root+need))throw new Problem("In dieser ISO-Datei fehlt "+need+". Sie ist keine Windows-Installation.");
                whole=root!=null&&File.Exists(root+"ModernSetup\\media.tag");if(whole)Note("Die Datei ist bereits ein fertiges Crystal OS.");
                if(whole)Take(root,Split(root));else Assemble(root);
                Fits();Note(plan.Count+" Dateien, zusammen "+Units.Text(bytes));
                string target=Erase();
                var sums=Copy(target);
                Shell("Write-VolumeCache -DriveLetter "+target[0]); // the small files, all at once
                Compare(target,sums);
                Shell("Write-VolumeCache -DriveLetter "+target[0]);
                Note("Fertig. Alle Dateien wurden zur\u00FCckgelesen und stimmen.");Finished=true;
            }
            catch(Stopped){Note("Vom Benutzer abgebrochen.");Error="Abgebrochen."+(Step>=4?" Der Stick ist noch nicht fertig und muss neu erstellt werden.":"");}
            catch(Problem e){Note("FEHLER: "+e.Message);Error=e.Message;}
            catch(Exception e){Note("FEHLER: "+e);Error=(Step>=4?"Der Stick konnte nicht fertig geschrieben werden: ":"")+e.Message;}
            finally{
                try{if(mounted!=null)Shell("Dismount-DiskImage -ImagePath "+Quote(mounted)+" | Out-Null");}catch(Exception){}
                foreach(string temp in new[]{"Geteilt","Teile"})try{Drop(Path.Combine(folder,temp));}catch(Exception){}
                clock.Stop();
            }
        }

        static HttpWebRequest Ask(string url){var r=(HttpWebRequest)WebRequest.Create(url);r.UserAgent="Mozilla/5.0 (Windows NT 10.0; Win64; x64) CrystalOS-USB";r.Timeout=30000;r.ReadWriteTimeout=30000;r.AllowAutoRedirect=true;return r;}
        public static Dictionary<string,object> Manifest(string source){
            ServicePointManager.SecurityProtocol|=(SecurityProtocolType)3072;
            using(var a=Ask(source+"/latest/download/CrystalOS-Teile.json").GetResponse())using(var r=new StreamReader(a.GetResponseStream(),Encoding.UTF8))return (Dictionary<string,object>)new JavaScriptSerializer().DeserializeObject(r.ReadToEnd());
        }
        static readonly Regex Plain=new Regex("^[A-Za-z0-9._-]{1,80}$"),Sum=new Regex("^[0-9A-Fa-f]{64}$");
        // Everything that runs later with full rights lies here, so only administrators may change it.
        void Folder(){
            Directory.CreateDirectory(folder);var s=new DirectorySecurity();s.SetAccessRuleProtection(true,false);
            foreach(var who in new[]{WellKnownSidType.LocalSystemSid,WellKnownSidType.BuiltinAdministratorsSid})s.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(who,null),FileSystemRights.FullControl,InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
            s.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null));Directory.SetAccessControl(folder,s);
        }
        static void Drop(string f){if(!Directory.Exists(f))return;foreach(string x in Directory.GetFiles(f,"*",SearchOption.AllDirectories))File.SetAttributes(x,FileAttributes.Normal);Directory.Delete(f,true);}
        readonly Dictionary<string,string> plan=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase); // place on the stick, file on this PC
        void Take(string root,string split){
            foreach(string f in Directory.GetFiles(root,"*",SearchOption.AllDirectories))plan[f.Substring(3)]=f;
            if(split!=null){plan.Remove("sources\\install.wim");foreach(string f in Directory.GetFiles(split))plan["sources\\"+Path.GetFileName(f)]=f;}
        }
        void Under(string from,string to){if(Directory.Exists(from))foreach(string f in Directory.GetFiles(from,"*",SearchOption.AllDirectories))plan[to+f.Substring(from.Length+1)]=f;}
        const string Setup="sources\\$OEM$\\$1\\CustomSetup\\";
        // The original Windows of Microsoft, the own parts of Crystal OS and the programs of their makers become one medium.
        void Assemble(string root){
            string parts=Parts();var json=new JavaScriptSerializer();
            string tool=Path.Combine(parts,"tools\\wimlib\\wimlib-imagex.exe"),image,key,sum=null;const string edition="Windows 11 Home";
            if(root==null){sum=Microsoft(parts,edition,out image);key=sum+"|"+edition;}
            else{
                string esd=root+"sources\\install.esd",wim=root+"sources\\install.wim";image=File.Exists(esd)?esd:wim;if(!File.Exists(image))throw new Problem("In dieser ISO-Datei fehlt das Windows-Abbild.");
                var i=new FileInfo(iso);key=i.Length+"|"+i.LastWriteTimeUtc.Ticks+"|"+edition;
            }
            if(image!=null){
                string about=Tool(tool,"info \""+image+"\" \""+edition+"\"",null,0,0);
                if(!Regex.IsMatch(about,"Architecture:\\s+x86_64")||!Regex.IsMatch(about,"Default Language:\\s+de-DE"))throw new Problem("Bitte die deutsche ISO von Windows 11 f\u00FCr x64-Ger\u00E4te nehmen.");
            }
            Programs(parts);Begin(3,1000,0);
            if(root==null){if(image!=null)Medium(tool,image,sum);root=Path.Combine(folder,"Microsoft\\Medium")+"\\";}
            // The unpacked parts first, so that they win over the files of Windows.
            foreach(string f in Directory.GetFiles(root,"*",SearchOption.AllDirectories)){string r=f.Substring(root.Length);if(!Regex.IsMatch(r,"^sources\\\\install\\d*\\.(wim|esd|swm)$",RegexOptions.IgnoreCase))plan[r]=f;}
            Under(Path.Combine(parts,"media"),"");Under(Path.Combine(folder,"Teile\\zusatz"),"");Under(Path.Combine(folder,"Programme"),Setup+"Apps\\");
            string hashes=Path.Combine(folder,"Teile\\Installer-Hashes.json");File.WriteAllText(hashes,json.Serialize(sums.Select(x=>new Dictionary<string,object>{{"File",x.Key},{"Hash",x.Value}}).ToList()),new UTF8Encoding(false));plan[Setup+"Installer-Hashes.json"]=hashes;
            foreach(string store in new[]{"boot\\bcd","efi\\microsoft\\boot\\bcd"}){
                string copy=Path.Combine(folder,"Teile\\"+store.Replace('\\','-'));File.Copy(root+store,copy,true);File.SetAttributes(copy,FileAttributes.Normal);BootStore.Quiet(copy,copy+".neu");plan[store]=copy+".neu";
            }
            Windows(tool,image,edition,key);Boot(tool,parts,root);
            if(sum!=null&&image!=null)File.Delete(image); // everything needed from it is kept unpacked
        }
        // Windows straight from Microsoft: the file its own Media Creation Tool uses. The checksum comes with Crystal OS over a secure connection.
        // Returns the checksum; image is null if everything made from this file is still there.
        string Microsoft(string parts,string edition,out string image){
            var w=(Dictionary<string,object>)new JavaScriptSerializer().DeserializeObject(File.ReadAllText(Path.Combine(parts,"windows.json"),Encoding.UTF8));
            string url=Convert.ToString(w["url"]),sum=Convert.ToString(w["sha256"]).ToUpperInvariant(),name=Convert.ToString(w["name"]);long size=Convert.ToInt64(w["size"]);
            if(!Regex.IsMatch(url,"^https?://[^\\s\"]+$")||!Sum.IsMatch(sum)||size<=0)throw new Problem("Die Angaben zu Windows sind unvollst\u00E4ndig.");
            image=null;Begin(1,size,0);
            if(Marked("Microsoft",sum)&&Marked("Windows",sum+"|"+edition)){Note(name+" vom letzten Mal wird verwendet.");Interlocked.Exchange(ref done,size);return sum;}
            string file=Path.Combine(folder,"Windows.esd"),part=file+".teil";
            if(!File.Exists(file)){
                long have=File.Exists(part)?new FileInfo(part).Length:0;Room(Math.Max(0,size-have)+17500000000);
                Note(name+" wird bei Microsoft geladen, "+Units.Text(size));Load(url,part,size,true);File.Move(part,file);
            }
            busy="Wird gepr\u00FCft";Interlocked.Exchange(ref done,0);bool good=Same(FileHash(file),sum);busy=null;
            if(!good){File.Delete(file);throw new Problem("Die Windows-Datei von Microsoft ist besch\u00E4digt und wurde gel\u00F6scht. Bitte noch einmal starten.");}
            Note(name+": Pr\u00FCfsumme von Microsoft stimmt");image=file;return sum;
        }
        bool Marked(string place,string key){string f=Path.Combine(folder,place+"\\Quelle.txt");return File.Exists(f)&&File.ReadAllText(f)==key;}
        // The file holds the setup medium, the two start systems and the editions. The first three become the usual folders of an ISO.
        void Medium(string tool,string esd,string sum){
            string place=Path.Combine(folder,"Microsoft"),medium=Path.Combine(place,"Medium"),boot=Path.Combine(medium,"sources\\boot.wim");
            Drop(place);Directory.CreateDirectory(medium);Detail="Windows wird ausgepackt";Note(Detail);
            Tool(tool,"apply \""+esd+"\" 1 \""+medium+"\" --no-acls",null,0,20);if(File.Exists(boot)){File.SetAttributes(boot,FileAttributes.Normal);File.Delete(boot);}
            Tool(tool,"export \""+esd+"\" 2 \""+boot+"\" --compress=LZX",null,20,30);Tool(tool,"export \""+esd+"\" 3 \""+boot+"\" --boot",null,30,40);
            foreach(string need in new[]{"sources\\boot.wim","efi\\boot\\bootx64.efi","boot\\bcd","efi\\microsoft\\boot\\bcd"})if(!File.Exists(Path.Combine(medium,need)))throw new Problem("In der Windows-Datei von Microsoft fehlt "+need+".");
            File.WriteAllText(Path.Combine(place,"Quelle.txt"),sum);
        }
        string Parts(){
            Begin(0,1,0);Detail="GitHub wird gefragt";
            Dictionary<string,object> info;try{info=Manifest(source);}catch(WebException e){throw new Problem("Crystal OS ist auf GitHub gerade nicht erreichbar: "+e.Message);}
            string tag=Convert.ToString(info["tag"]),name=Convert.ToString(info["name"]),sum=Convert.ToString(info["sha256"]);long size=Convert.ToInt64(info["size"]);
            // Everything in this file ends up in addresses and file names.
            if(!Plain.IsMatch(tag)||!Plain.IsMatch(name)||!Sum.IsMatch(sum)||size<=0)throw new Problem("Die Angaben zur neuesten Version sind unvollst\u00E4ndig.");
            string zip=Path.Combine(folder,"Teile.zip"),into=Path.Combine(folder,"Teile");
            Note("Crystal OS "+Convert.ToString(info["version"])+" von "+source);Begin(0,size,0);
            if(!File.Exists(zip)||!Same(FileHash(zip),sum)){Interlocked.Exchange(ref done,0);Load(source+"/download/"+tag+"/"+name,zip,size);if(!Same(FileHash(zip),sum)){File.Delete(zip);throw new Problem("Die geladene Datei ist besch\u00E4digt und wurde gel\u00F6scht. Bitte noch einmal starten.");}}
            busy="Wird entpackt";Drop(into);Unpack(zip,into,null);
            // Private additions, for example pointer packs that their makers do not allow to be published. Nothing but these places is taken from the file.
            if(extra!=null)Unpack(extra,Path.Combine(into,"zusatz"),new Regex("^(sources/\\$OEM\\$/\\$1/(CustomSetup/(Cursors/.+|Schemes\\.json)|Drivers/Storage/.+)|\\$WinPEDriver\\$/.+)$",RegexOptions.IgnoreCase));
            busy=null;return into;
        }
        static bool Same(string a,string b){return string.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        void Unpack(string zip,string into,Regex only){
            Directory.CreateDirectory(into);string start=Path.GetFullPath(into)+"\\";
            using(var z=ZipFile.OpenRead(zip))foreach(var e in z.Entries){
                string name=e.FullName.Replace('\\','/');if(name.EndsWith("/")||only!=null&&!only.IsMatch(name))continue;Check();
                string file=Path.GetFullPath(Path.Combine(into,name.Replace('/','\\')));if(!file.StartsWith(start,StringComparison.OrdinalIgnoreCase))throw new Problem("In "+Path.GetFileName(zip)+" steht ein unerlaubter Pfad.");
                Directory.CreateDirectory(Path.GetDirectoryName(file));e.ExtractToFile(file,true);
            }
        }
        string FileHash(string file){using(var s=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,1<<20,FileOptions.SequentialScan))return Hash(s,s.Length);}
        readonly SortedDictionary<string,string> sums=new SortedDictionary<string,string>();
        void Programs(string parts){
            var list=((object[])new JavaScriptSerializer().DeserializeObject(File.ReadAllText(Path.Combine(parts,"apps.json"),Encoding.UTF8))).Cast<Dictionary<string,object>>().ToList();
            string place=Path.Combine(folder,"Programme");Directory.CreateDirectory(place);
            foreach(string f in Directory.GetFiles(place))if(!list.Any(a=>Same(Convert.ToString(a["file"]),Path.GetFileName(f)))&&!f.EndsWith(".teil"))File.Delete(f);
            Begin(2,list.Sum(a=>Convert.ToInt64(a["size"])),0);long before=0;
            foreach(var a in list){
                string name=Convert.ToString(a["file"]),file=Path.Combine(place,name),title=Convert.ToString(a["name"]);if(!Plain.IsMatch(name))throw new Problem("Die Programmliste ist besch\u00E4digt.");
                current=title;
                if(!File.Exists(file)||(DateTime.UtcNow-File.GetLastWriteTimeUtc(file)).TotalDays>7||!Signed(file,Convert.ToString(a["signer"]))){
                    try{Load(Convert.ToString(a["url"]),file+".teil",0);}catch(Problem e){throw new Problem(title+" lie\u00DF sich nicht vom Hersteller laden. "+e.Message);}
                    // The signature needs the real ending of the file.
                    if(File.Exists(file))File.Delete(file);File.Move(file+".teil",file);
                    if(!Signed(file,Convert.ToString(a["signer"]))){File.Delete(file);throw new Problem("Die geladene Datei von "+title+" tr\u00E4gt nicht die Unterschrift des Herstellers und wurde gel\u00F6scht.");}
                    File.SetLastWriteTimeUtc(file,DateTime.UtcNow);Note(title+": vom Hersteller geladen, "+Units.Text(new FileInfo(file).Length)+", Unterschrift in Ordnung");
                }else Note(title+": schon vorhanden, Unterschrift in Ordnung");
                before+=Convert.ToInt64(a["size"]);Interlocked.Exchange(ref done,before);
                using(var s=File.OpenRead(file))using(var sha=SHA256.Create())sums[name]=BitConverter.ToString(sha.ComputeHash(s)).Replace("-","");
            }
            current="";
        }
        volatile string current="";
        static bool Signed(string file,string signer){
            string text=Shell("$s=Get-AuthenticodeSignature -LiteralPath "+Quote(file)+";[string]$s.Status+'|'+$(if($s.SignerCertificate){$s.SignerCertificate.Subject})");
            return Signer(text,signer);
        }
        internal static bool Signer(string text,string signer){return signer.Length>0&&text.StartsWith("Valid|",StringComparison.Ordinal)&&Regex.IsMatch(text.Substring(6),"(^|, )(O|CN)=\"?"+Regex.Escape(signer)+"\"?(, |$)");}
        // Goes on where it stopped. The size is only known for the own files.
        void Load(string url,string file,long size,bool keep=false){
            int failed=0;if(File.Exists(file)){if(keep&&new FileInfo(file).Length<=size){from=new FileInfo(file).Length;Interlocked.Exchange(ref done,from);if(from==size)return;}else File.Delete(file);}
            while(true){
                try{
                    using(var output=new FileStream(file,FileMode.OpenOrCreate,FileAccess.Write,FileShare.Read,1<<20)){
                        output.Seek(0,SeekOrigin.End);long at=output.Position;var ask=Ask(url);if(at>0)ask.AddRange(at);
                        using(var answer=(HttpWebResponse)ask.GetResponse())using(var input=answer.GetResponseStream()){
                            if(at>0&&answer.StatusCode!=HttpStatusCode.PartialContent){output.SetLength(0);Interlocked.Add(ref done,-at);at=0;} // the server started over
                            long length=answer.ContentLength;if(size>0&&at+length!=size)throw new IOException("Unerwartete Gr\u00F6\u00DFe.");if(size<=0&&length>4000000000)throw new Problem("Die Datei ist unerwartet gro\u00DF.");
                            if(length>0)Room(length);
                            var buffer=new byte[1<<18];int n;long got=0;while((n=input.Read(buffer,0,buffer.Length))>0){output.Write(buffer,0,n);got+=n;failed=0;Add(n);}
                            if(length<0||got==length){if(at+got==0)throw new IOException("Die Datei ist leer.");return;}
                        }
                    }
                    throw new IOException("Die Verbindung wurde getrennt.");
                }catch(Exception e){
                    if(!(e is WebException||e is IOException))throw;
                    var w=e as WebException;var h=w==null?null:w.Response as HttpWebResponse;
                    if(h!=null&&(h.StatusCode==HttpStatusCode.NotFound||h.StatusCode==HttpStatusCode.Gone))throw new Problem("Die Datei ist dort nicht mehr vorhanden.");
                    Note("Verbindung unterbrochen, neuer Versuch: "+e.Message);if(++failed>6)throw new Problem("Das Laden ist mehrmals abgebrochen. ("+e.Message+")");
                    for(int i=0;i<failed*10;i++){Check();Thread.Sleep(200);}
                }
            }
        }
        // One edition, packed so that it unpacks fast, in parts below 4 GB. Kept for the next stick.
        void Windows(string tool,string image,string edition,string key){
            string place=Path.Combine(folder,"Windows"),mark=Path.Combine(place,"Quelle.txt"),wim=Path.Combine(place,"install.wim");Interlocked.Exchange(ref done,40);
            if(!File.Exists(mark)||File.ReadAllText(mark)!=key){
                Drop(place);Directory.CreateDirectory(place);Room(16500000000);
                Detail="Das Windows-Abbild wird umgepackt";Note(Detail);Tool(tool,"export \""+image+"\" \""+edition+"\" \""+wim+"\" --compress=LZX:20 --check",null,40,720);
                Detail="Das Abbild wird geteilt";Note(Detail);Tool(tool,"split \""+wim+"\" \""+Path.Combine(place,"install.swm")+"\" 3800 --check",null,720,960);
                File.Delete(wim);File.WriteAllText(mark,key);
            }else Note("Das Windows-Abbild vom letzten Mal wird verwendet.");
            foreach(string f in Directory.GetFiles(place,"*.swm"))plan["sources\\"+Path.GetFileName(f)]=f;
        }
        void Boot(string tool,string parts,string root){
            Interlocked.Exchange(ref done,960);Detail="Das Startprogramm wird eingebaut";
            string copy=Path.Combine(folder,"Teile\\boot.wim"),own=Path.Combine(parts,"boot"),drivers=Path.Combine(folder,"Teile\\zusatz\\$WinPEDriver$");File.Copy(root+"sources\\boot.wim",copy,true);File.SetAttributes(copy,FileAttributes.Normal);
            string orders="add \""+Path.Combine(own,"DarkCrystalSetup.exe")+"\" /ModernSetup/DarkCrystalSetup.exe\nadd \""+Path.Combine(own,"winpeshl.ini")+"\" /Windows/System32/winpeshl.ini\n";
            if(Directory.Exists(drivers))orders+="add \""+drivers+"\" /WinPE-Drivers\n";
            Tool(tool,"update \""+copy+"\" 2",orders,960,1000);
            foreach(string f in new[]{"/ModernSetup/DarkCrystalSetup.exe","/Windows/System32/winpeshl.ini"})Tool(tool,"dir \""+copy+"\" 2 --path="+f,null,1000,1000);
            plan["sources\\boot.wim"]=copy;
        }
        // Runs wimlib and moves the bar between two places while it reports its progress.
        string Tool(string file,string arguments,string orders,int from,int to){
            var i=new ProcessStartInfo(file,arguments){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=orders!=null,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
            var all=new StringBuilder();var bad=new StringBuilder();
            using(var p=Process.Start(i)){
                p.ErrorDataReceived+=(s,e)=>{if(e.Data!=null)lock(bad)bad.AppendLine(e.Data);};p.BeginErrorReadLine();
                if(orders!=null){p.StandardInput.Write(orders);p.StandardInput.Close();}
                var reader=new Thread(()=>{int c;var line=new StringBuilder();while((c=p.StandardOutput.Read())>=0){lock(all)all.Append((char)c);line.Append((char)c);if(c=='%'){var m=Regex.Match(line.ToString(),"\\((\\d+)%$");if(m.Success&&to>from)Interlocked.Exchange(ref done,from+(to-from)*int.Parse(m.Groups[1].Value)/100);line.Length=0;}}}){IsBackground=true};reader.Start();
                while(!p.WaitForExit(150))if(Cancel){try{p.Kill();}catch(InvalidOperationException){}p.WaitForExit();throw new Stopped();}
                p.WaitForExit();reader.Join(5000);
                if(p.ExitCode!=0){string text;lock(bad)text=Regex.Replace(bad.ToString(),"\\s+"," ").Trim();throw new Problem("Das Windows-Abbild lie\u00DF sich nicht verarbeiten. "+text.Substring(0,Math.Min(300,text.Length)));}
                if(to>from)Interlocked.Exchange(ref done,to);lock(all)return all.ToString();
            }
        }
        string Hash(Stream input,long length){
            using(var sha=SHA256.Create()){
                var buffer=new byte[1<<20];int n;while(length>0&&(n=input.Read(buffer,0,(int)Math.Min(buffer.Length,length)))>0){sha.TransformBlock(buffer,0,n,null,0);length-=n;Add(n);}
                sha.TransformFinalBlock(buffer,0,0);return BitConverter.ToString(sha.Hash).Replace("-","");
            }
        }
        void Room(long need){need+=500000000;var d=new DriveInfo(Path.GetPathRoot(folder));if(d.AvailableFreeSpace<need)throw new Problem("Auf Laufwerk "+d.Name.Substring(0,2)+" fehlt Platz. N\u00F6tig sind "+Units.Text(need)+", frei sind "+Units.Text(d.AvailableFreeSpace)+".");}

        static string Quote(string s){return "'"+s.Replace("'","''").Replace("\u2018","\u2018\u2018").Replace("\u2019","\u2019\u2019").Replace("\u201A","\u201A\u201A").Replace("\u201B","\u201B\u201B")+"'";}
        static string Shell(string script){
            string code="$ErrorActionPreference='Stop';$ProgressPreference='SilentlyContinue';[Console]::OutputEncoding=[Text.Encoding]::UTF8;try{"+script+"}catch{'FEHLER:'+$_.Exception.Message;exit 1}";
            var i=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"WindowsPowerShell\\v1.0\\powershell.exe"),"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand "+Convert.ToBase64String(Encoding.Unicode.GetBytes(code))){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8};
            using(var p=Process.Start(i)){string text=p.StandardOutput.ReadToEnd().Trim();p.WaitForExit();int at=text.IndexOf("FEHLER:",StringComparison.Ordinal);if(p.ExitCode!=0||at>=0)throw new Problem(at>=0?text.Substring(at+7).Trim():"Windows hat den Schritt nicht ausgef\u00FChrt.");return text;}
        }
        string Mount(){
            string text=Shell("$p="+Quote(iso)+";$i=Mount-DiskImage -ImagePath $p -PassThru;for($n=0;$n -lt 40;$n++){$l=($i|Get-Volume).DriveLetter;if($l){break};Start-Sleep -Milliseconds 250};if(!$l){Dismount-DiskImage -ImagePath $p|Out-Null;throw 'Die ISO-Datei bekam keinen Laufwerksbuchstaben.'};[string]$l");
            mounted=iso;return text.Substring(text.Length-1)+":\\";
        }
        const long Limit=4294967295; // largest file on FAT32, the only format every PC starts from
        string Split(string root){
            string wim=root+"sources\\install.wim";
            foreach(string f in Directory.GetFiles(root,"*",SearchOption.AllDirectories))if(new FileInfo(f).Length>Limit&&!string.Equals(f,wim,StringComparison.OrdinalIgnoreCase))throw new Problem("Die Datei "+f.Substring(3)+" ist zu gro\u00DF f\u00FCr den Stick.");
            Begin(3,1000,0);Detail="Gro\u00DFe Dateien werden geteilt";
            if(!File.Exists(wim)||new FileInfo(wim).Length<=Limit)return null;
            string temp=Path.Combine(folder,"Geteilt");if(Directory.Exists(temp))Directory.Delete(temp,true);Directory.CreateDirectory(temp);Room(new FileInfo(wim).Length);
            var i=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"dism.exe"),"/English /Split-Image /ImageFile:\""+wim+"\" /SWMFile:\""+Path.Combine(temp,"install.swm")+"\" /FileSize:3800"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
            using(var p=Process.Start(i)){
                var all=new StringBuilder();var line=new StringBuilder();int c;
                // DISM redraws its bar in one line.
                while((c=p.StandardOutput.Read())>=0){all.Append((char)c);line.Append((char)c);if(c=='%'){var m=Regex.Match(line.ToString(),"(\\d+)[.,](\\d)%$");if(m.Success)Interlocked.Exchange(ref done,int.Parse(m.Groups[1].Value)*10+int.Parse(m.Groups[2].Value));line.Length=0;}if(Cancel){try{p.Kill();}catch(InvalidOperationException){}p.WaitForExit();throw new Stopped();}}
                p.WaitForExit();if(p.ExitCode!=0){var e=Regex.Match(all.ToString(),"Error:[\\s\\S]{0,300}");throw new Problem("Windows konnte die gro\u00DFe Datei nicht teilen. "+Regex.Replace(e.Value,"\\s+"," "));}
            }
            return temp;
        }
        long bytes;
        void Fits(){
            bytes=plan.Values.Sum(f=>new FileInfo(f).Length);
            foreach(var f in plan)if(new FileInfo(f.Value).Length>Limit)throw new Problem("Die Datei "+f.Key+" ist zu gro\u00DF f\u00FCr den Stick.");
            if(bytes+300000000>Math.Min(stick.Size,34000000000))throw new Problem("Der Stick ist zu klein. N\u00F6tig sind "+Units.Text(bytes+300000000)+".");
        }
        string Erase(){
            Begin(4,1,0);Detail="Dauert nur einen Moment";
            // The number of a disk can change when something is plugged in. The stick must still be exactly the chosen one.
            string text=Shell("$n="+stick.Number+";$d=Get-Disk -Number $n;"+
                "if($d.UniqueId -ne "+Quote(stick.Id)+" -or $d.Size -ne "+stick.Size+" -or $d.IsSystem -or $d.IsBoot -or [string]$d.BusType -notin 'USB','SD'){throw 'Der gew\u00E4hlte Stick wurde gewechselt. Es wurde nichts gel\u00F6scht.'};"+
                "if($d.IsReadOnly){throw 'Der Stick ist schreibgesch\u00FCtzt.'};"+
                "if($d.PartitionStyle -ne 'RAW'){Clear-Disk -Number $n -RemoveData -RemoveOEM -Confirm:$false};Update-Disk -Number $n;$d=Get-Disk -Number $n;"+
                "if($d.PartitionStyle -eq 'RAW'){Initialize-Disk -Number $n -PartitionStyle MBR}elseif($d.PartitionStyle -ne 'MBR'){Set-Disk -Number $n -PartitionStyle MBR};$d=Get-Disk -Number $n;"+
                "$p=New-Partition -DiskNumber $n -Size ([Math]::Min($d.LargestFreeExtent,34358689792)) -IsActive;"+
                "$p|Format-Volume -FileSystem FAT32 -NewFileSystemLabel CRYSTALOS -Force -Confirm:$false|Out-Null;"+
                "$p=Get-Partition -DiskNumber $n -PartitionNumber $p.PartitionNumber;if(!$p.DriveLetter -or [int]$p.DriveLetter -eq 0){$p|Add-PartitionAccessPath -AssignDriveLetter;$p=Get-Partition -DiskNumber $n -PartitionNumber $p.PartitionNumber};"+
                "for($i=0;$i -lt 40 -and !(Test-Path ([string]$p.DriveLetter+':\\'));$i++){Start-Sleep -Milliseconds 250};[string]$p.DriveLetter");
            char letter=text.Length>0?text[text.Length-1]:' ';if(letter<'A'||letter>'Z')throw new Problem("Der Stick bekam keinen Laufwerksbuchstaben.");
            return letter+":\\";
        }
        Dictionary<string,string> Copy(string target){
            Begin(5,bytes,0);var sums=new Dictionary<string,string>();
            foreach(var f in plan)Put(f.Value,target+f.Key,sums);
            return sums;
        }
        void Put(string from,string to,Dictionary<string,string> sums){
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            using(var sha=SHA256.Create())using(var input=new FileStream(from,FileMode.Open,FileAccess.Read,FileShare.Read,1<<20,FileOptions.SequentialScan))
            // Large files bypass the cache, so the shown speed is the one of the stick.
            using(var output=new FileStream(to,FileMode.Create,FileAccess.Write,FileShare.None,1<<20,input.Length>1<<20?FileOptions.WriteThrough:FileOptions.None)){
                output.SetLength(input.Length);var buffer=new byte[1<<22];int n;
                while((n=input.Read(buffer,0,buffer.Length))>0){sha.TransformBlock(buffer,0,n,null,0);output.Write(buffer,0,n);Add(n);}
                sha.TransformFinalBlock(buffer,0,0);if(input.Length>1<<20)output.Flush(true);sums[to]=BitConverter.ToString(sha.Hash).Replace("-","");
            }
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr security,uint mode,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)]static extern bool ReadFile(SafeFileHandle h,IntPtr buffer,int length,out int read,IntPtr overlapped);
        [DllImport("kernel32.dll")]static extern IntPtr VirtualAlloc(IntPtr at,IntPtr size,uint type,uint protect);
        [DllImport("kernel32.dll")]static extern bool VirtualFree(IntPtr at,IntPtr size,uint type);
        void Compare(string target,Dictionary<string,string> sums){
            Begin(6,bytes,0);const int block=1<<22;IntPtr memory=VirtualAlloc(IntPtr.Zero,(IntPtr)block,0x3000,4);if(memory==IntPtr.Zero)throw new Win32Exception();
            try{
                var buffer=new byte[block];
                foreach(var f in sums)using(var h=CreateFile(f.Key,0x80000000,1,IntPtr.Zero,3,0x28000000,IntPtr.Zero)){ // past the cache of Windows: what the stick really holds
                    if(h.IsInvalid)throw new Problem("Der Stick l\u00E4sst sich nicht fehlerfrei lesen: "+f.Key);
                    using(var sha=SHA256.Create()){
                        int n;while(true){if(!ReadFile(h,memory,block,out n,IntPtr.Zero))throw new Problem("Der Stick l\u00E4sst sich nicht fehlerfrei lesen: "+f.Key);if(n==0)break;Marshal.Copy(memory,buffer,0,n);sha.TransformBlock(buffer,0,n,null,0);Add(n);}
                        sha.TransformFinalBlock(buffer,0,0);if(BitConverter.ToString(sha.Hash).Replace("-","")!=f.Value)throw new Problem("Der Stick hat Daten falsch gespeichert ("+f.Key.Substring(3)+"). Er ist wahrscheinlich defekt.");
                    }
                }
            }finally{VirtualFree(memory,IntPtr.Zero,0x8000);}
        }
    }

    public sealed class UsbWindow : Form {
        readonly string source,folder;readonly bool preview;readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=33};
        readonly Stopwatch clock=Stopwatch.StartNew();float zoom=1;
        int page=0;int hover=0,press=0; // pages: 0 choose, 1 confirm, 2 work, 3 done, 4 problem
        volatile List<Stick> sticks=null;Stick chosen=null;volatile string iso=null,extra=null;volatile string latest="Neueste Version wird gesucht \u2026";volatile bool reachable=false;
        Writer writer;float shown=0;DateTime sure=DateTime.MinValue;bool removed=false;volatile bool looking=false;DateTime looked=DateTime.MinValue;
        volatile string space=null;readonly Stopwatch work=new Stopwatch();int before=0;double since=-9;
        const int Next=1,Back=2,Pick=3,Stop=4,Remove=5,Get=6,Log=7,Row=100;
        [DllImport("user32.dll")]static extern bool SetProcessDPIAware();[DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern int SetCurrentProcessExplicitAppUserModelID(string id);
        [DllImport("user32.dll")]static extern bool ShowWindow(IntPtr h,int how);
        [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int what,ref int value,int size);
        [DllImport("kernel32.dll")]static extern uint SetThreadExecutionState(uint flags);

        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string kind,string title);
        [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr h);
        const string Title="Crystal OS \u00B7 USB-Stick erstellen";
        public static void Start(string source){
            SetProcessDPIAware();SetCurrentProcessExplicitAppUserModelID("CrystalOS.Usb");Application.EnableVisualStyles();bool first; // own place in the taskbar, not that of PowerShell
            // Two of them would work in the same folder. The second start shows the window that is already there.
            using(var one=new Mutex(true,"Global\\CrystalOS-USB",out first)){
                if(!first){IntPtr h=FindWindow(null,Title);if(h!=IntPtr.Zero){ShowWindow(h,9);SetForegroundWindow(h);}return;}
                Application.Run(new UsbWindow(source,false));
            }
        }
        UsbWindow(string source,bool preview){
            this.source=source;this.preview=preview;folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"CrystalOS-USB");
            using(var g=CreateGraphics())zoom=preview?1:g.DpiX/96f;var area=Screen.PrimaryScreen.WorkingArea;zoom=Math.Min(zoom,Math.Min(area.Width/980f,area.Height/620f));if(preview)zoom=1;
            Text=Title;BackColor=Look.Back;ForeColor=Look.Ink;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;Icon=Badge();AutoScaleMode=AutoScaleMode.None;
            ClientSize=new Size((int)(960*zoom),(int)(560*zoom));SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint,true);
            if(preview)return;
            timer.Tick+=(s,e)=>Tick();timer.Start();
        }
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);int on=1;DwmSetWindowAttribute(Handle,20,ref on,4);int back=Look.Back.R|Look.Back.G<<8|Look.Back.B<<16;DwmSetWindowAttribute(Handle,35,ref back,4);}
        protected override void OnShown(EventArgs e){base.OnShown(e);if(preview)return;ShowWindow(Handle,5);TopMost=true;Activate();TopMost=false;} // PowerShell was started hidden; Windows hands that on to the first window
        volatile bool asking=false;DateTime asked=DateTime.MinValue;
        void Tick(){
            // Asked again until there is an answer: the network may come later than this window.
            if(page<2&&!reachable&&!asking&&(DateTime.UtcNow-asked).TotalSeconds>10){
                asking=true;ThreadPool.QueueUserWorkItem(o=>{try{var m=Writer.Manifest(source);latest="Version "+m["version"]+"  \u00B7  "+Units.Text(Convert.ToInt64(m["size"]));reachable=true;}catch(Exception){latest="GitHub ist gerade nicht erreichbar";}finally{asked=DateTime.UtcNow;asking=false;}});
            }
            if(page<2&&!looking&&(DateTime.UtcNow-looked).TotalSeconds>2){
                looking=true;ThreadPool.QueueUserWorkItem(o=>{try{sticks=Sticks.Find();Search();}catch(Exception){if(sticks==null)sticks=new List<Stick>();}finally{looked=DateTime.UtcNow;looking=false;}});
            }
            if(page!=before){before=page;since=clock.Elapsed.TotalSeconds;}
            var list=sticks;
            if(page<2&&chosen!=null&&list!=null){var same=list.FirstOrDefault(s=>s.Number==chosen.Number&&s.Id==chosen.Id&&s.Size==chosen.Size);if(same==null){chosen=null;page=0;}else chosen=same;}
            if(page==2){
                shown+=(writer.Whole-shown)*.12f;
                if(writer.Finished||writer.Error!=null&&!running){page=writer.Finished?3:4;work.Stop();SetThreadExecutionState(0x80000000);}
            }
            Invalidate();
        }
        volatile bool running=false;
        // The private additions are found by themselves, in the downloads or next to a Windows file of one's own.
        static readonly string Downloads=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads");
        void Search(){
            try{
                string found=null;foreach(string d in new[]{iso==null?null:Path.GetDirectoryName(iso),Downloads})if(d!=null&&found==null&&File.Exists(Path.Combine(d,"CrystalOS-Zusatz.zip")))found=Path.Combine(d,"CrystalOS-Zusatz.zip");extra=found;
                var d2=new DriveInfo(Path.GetPathRoot(folder));long need=iso==null?Writer.Needed(folder):0;
                space=d2.AvailableFreeSpace<need?"Auf Laufwerk "+d2.Name.Substring(0,2)+" fehlt Platz: "+Units.Text(need)+" n\u00F6tig, "+Units.Text(d2.AvailableFreeSpace)+" frei":null;
            }catch(IOException){}catch(UnauthorizedAccessException){} // still being written
        }
        bool Ready{get{return chosen!=null&&space==null;}}
        void Do(int id){
            if(id>=Row){var list=sticks;if(list!=null&&id-Row<list.Count)chosen=list[id-Row];return;}
            if(id==Pick){using(var d=new OpenFileDialog{Title="Windows-11-ISO w\u00E4hlen",Filter="ISO-Datei|*.iso"})if(d.ShowDialog(this)==DialogResult.OK){iso=d.FileName;space=null;}return;}
            if(id==Back){page=0;return;}
            if(id==Log){string log=Writer.LogFile(folder);if(File.Exists(log))Process.Start("notepad.exe","\""+log+"\"");return;}
            if(id==Get){iso=null;looked=DateTime.MinValue;return;}
            if(id==Remove){try{foreach(string d in Directory.GetDirectories(folder))Directory.Delete(d,true);foreach(string f in Directory.GetFiles(folder))if(f!=Writer.LogFile(folder))File.Delete(f);removed=true;}catch(IOException){}catch(UnauthorizedAccessException){}return;}
            if(id==Stop){if((DateTime.UtcNow-sure).TotalSeconds<5)writer.Cancel=true;else sure=DateTime.UtcNow;return;}
            if(id!=Next)return;
            if(page==0){if(Ready)page=1;}
            else if(page==1){
                shown=0;writer=new Writer(source,iso,extra,chosen,folder);page=2;running=true;work.Restart();SetThreadExecutionState(0x80000001); // the PC must not go to sleep now
                var t=new Thread(()=>{writer.Run();running=false;}){IsBackground=true};t.Start();
            }
            else if(page==3)Close();
            else {chosen=null;looked=DateTime.MinValue;page=0;}
        }
        protected override void OnFormClosing(FormClosingEventArgs e){
            if(running&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;if((DateTime.UtcNow-sure).TotalSeconds<5)writer.Cancel=true;else sure=DateTime.UtcNow;}
            base.OnFormClosing(e);
        }

        RectangleF Area(int id){
            if(id>=Row)return new RectangleF(508,146+(id-Row)*66,408,60);
            if(id==Next)return new RectangleF(708,492,220,44);
            if(id==Pick||id==Log)return new RectangleF(520,424,230,32);return new RectangleF(496,492,180,44);
        }
        IEnumerable<int> Ids(){
            if(page==0){var l=sticks;if(l!=null)for(int i=0;i<Math.Min(4,l.Count);i++)yield return Row+i;yield return Pick;if(iso!=null)yield return Get;if(Ready)yield return Next;}
            if(page==1){yield return Back;yield return Next;}
            if(page>1)yield return Log;
            if(page==2)yield return Stop;
            if(page==3){if(writer!=null&&!writer.Whole1&&!removed)yield return Remove;yield return Next;}
            if(page==4)yield return Next;
        }
        int At(Point p){float x=p.X/zoom,y=p.Y/zoom;foreach(int id in Ids())if(Area(id).Contains(x,y))return id;return 0;}
        protected override void OnMouseMove(MouseEventArgs e){hover=At(e.Location);Cursor=hover!=0?Cursors.Hand:Cursors.Default;base.OnMouseMove(e);}
        protected override void OnMouseDown(MouseEventArgs e){press=e.Button==MouseButtons.Left?At(e.Location):0;base.OnMouseDown(e);}
        protected override void OnMouseUp(MouseEventArgs e){int id=At(e.Location);if(id!=0&&id==press&&e.Button==MouseButtons.Left)Do(id);press=0;base.OnMouseUp(e);}
        // Keyboard: arrows choose, Enter goes on, Escape goes back. Erasing itself needs a click.
        protected override bool ProcessCmdKey(ref Message m,Keys k){
            var l=sticks;
            if(page==0&&l!=null&&l.Count>0&&(k==Keys.Down||k==Keys.Up)){int i=chosen==null?-1:l.FindIndex(s=>s.Number==chosen.Number);chosen=l[Math.Max(0,Math.Min(Math.Min(4,l.Count)-1,i+(k==Keys.Down?1:-1)))];return true;}
            if(k==Keys.Enter&&page!=1&&page!=2){Do(Next);return true;}
            if(k==Keys.Escape&&page==1){Do(Back);return true;}
            return base.ProcessCmdKey(ref m,k);
        }

        static readonly Color Card=Color.FromArgb(19,19,22),Edge=Color.FromArgb(40,39,41),Lit=Color.FromArgb(34,31,28),Dim=Color.FromArgb(74,74,81);
        static GraphicsPath Round(RectangleF r,float radius){float d=radius*2;var p=new GraphicsPath();p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;}
        static void Fill(Graphics g,RectangleF r,float radius,Color fill,Color edge){using(var p=Round(r,radius)){using(var b=new SolidBrush(fill))g.FillPath(b,p);if(edge.A>0)using(var pen=new Pen(edge,1))g.DrawPath(pen,p);}}
        static void Bar(Graphics g,float x,float y,float w,float part,Color color){Fill(g,new RectangleF(x,y,w,3),1.5f,Color.FromArgb(50,50,55),Color.Transparent);if(part>0)Fill(g,new RectangleF(x,y,Math.Max(3.1f,w*Math.Min(1,part)),3),1.5f,color,Color.Transparent);}
        static void Tick(Graphics g,float x,float y,float size,float width,Color color){using(var pen=new Pen(color,width){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})g.DrawLines(pen,new[]{new PointF(x-size,y+size*.05f),new PointF(x-size*.3f,y+size*.72f),new PointF(x+size,y-size*.68f)});}
        static void Plug(Graphics g,float x,float y,Color color){
            using(var pen=new Pen(color,1.6f)){using(var p=Round(new RectangleF(x-8,y-5,16,19),3.5f))g.DrawPath(pen,p);g.DrawRectangle(pen,x-5,y-13,10,8);}
            using(var b=new SolidBrush(color)){g.FillRectangle(b,x-3,y-10,2,2.4f);g.FillRectangle(b,x+1,y-10,2,2.4f);}
        }
        // The ring as the icon of the window; otherwise the taskbar shows the one of PowerShell.
        static Icon Badge(){
            using(var b=new Bitmap(64,64))using(var g=Graphics.FromImage(b)){
                g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Color.Transparent);Look.Dot(g,32,32,31,Look.Back);
                using(var pen=new Pen(Look.Light,6))g.DrawEllipse(pen,10,10,44,44);Look.Dot(g,32,10,7,Look.Spark);
                IntPtr h=b.GetHicon();try{using(var i=Icon.FromHandle(h))return (Icon)i.Clone();}finally{DestroyIcon(h);}
            }
        }
        void Pill(Graphics g,int id,string text,bool on){
            var r=Area(id);if(on&&hover==id&&press!=id)Look.Glow(g,r.X+r.Width/2,r.Y+r.Height/2,r.Width*.62f,Look.Light,.16f);
            Color c=!on?Color.FromArgb(32,32,36):press==id?Look.Blend(Look.Light,Look.Back,.18f):hover==id?Look.Spark:Look.Light;
            if(page==1&&on)c=press==id?Look.Blend(Look.Danger,Look.Back,.18f):hover==id?Look.Blend(Look.Danger,Color.White,.25f):Look.Danger;
            Fill(g,r,r.Height/2,c,Color.Transparent);
            Look.Text(g,text,"Segoe UI Semibold",15,on?Look.Back:Look.Quiet,new RectangleF(r.X,r.Y-1,r.Width,r.Height),StringAlignment.Center,false);
        }
        // The quiet second button.
        void Ghost(Graphics g,int id,string text){
            var r=Area(id);Fill(g,r,r.Height/2,hover==id?Color.FromArgb(26,26,30):Look.Back,hover==id?Look.Blend(Edge,Look.Light,.45f):Color.FromArgb(52,51,54));
            Look.Text(g,text,"Segoe UI",15,hover==id?Look.Light:Look.Soft,new RectangleF(r.X,r.Y-1,r.Width,r.Height),StringAlignment.Center,false);
        }
        void Words(Graphics g,int id,string text){Look.Text(g,text,"Segoe UI",14,hover==id?Look.Light:Look.Soft,Area(id),StringAlignment.Near,false);}
        void Title2(Graphics g,string text,string note,Color color){Look.Text(g,text,"Segoe UI Semibold",20,Look.Ink,new RectangleF(520,88,384,30),StringAlignment.Near,false);Look.Text(g,note,"Segoe UI",14,color,new RectangleF(520,116,384,22),StringAlignment.Near,false);}
        static void Line(Graphics g){using(var pen=new Pen(Edge,1))g.DrawLine(pen,520,414,904,414);}
        void Ring(Graphics g,string word,string heading,string text,float turn,float tail,Color color){
            const float cx=248,cy=222,r=126;float pulse=.5f+.5f*(float)Math.Sin(clock.Elapsed.TotalSeconds*2*Math.PI/3.6);
            Look.SparkRing(g,cx,cy,r,turn,tail,color,pulse);
            // Fine marks around it, bright where the light has just been.
            for(int i=0;i<72;i++){
                float behind=turn-i/72f;behind-=(float)Math.Floor(behind);float lit=behind<=tail?(tail>.9f?1:1-behind/tail):0;double a=i/72.0*2*Math.PI;float sx=(float)Math.Sin(a),sy=(float)-Math.Cos(a);
                using(var pen=new Pen(Look.Blend(Color.FromArgb(40,40,44),color,lit*.75f),1.3f))g.DrawLine(pen,cx+sx*(r+17),cy+sy*(r+17),cx+sx*(r+(i%6==0?25:21)),cy+sy*(r+(i%6==0?25:21)));
            }
            if(word=="")Tick(g,cx,cy+2,34,5,Look.Light);else Look.Text(g,word,"Segoe UI Light",word.Length>8?34:46,Look.Ink,new RectangleF(cx-r,cy-r-4,r*2,r*2),StringAlignment.Center,false);
            Look.Text(g,heading,"Segoe UI Semibold",20,color==Look.Danger?Look.Danger:Look.Ink,new RectangleF(28,406,440,30),StringAlignment.Center,false);
            Look.Text(g,text,"Segoe UI",14,Look.Quiet,new RectangleF(38,442,420,90),StringAlignment.Center,true);
        }
        static readonly string[] Way={"Ausw\u00E4hlen","Best\u00E4tigen","Erstellen","Fertig"};
        void Head(Graphics g){
            using(var pen=new Pen(Look.Light,2))g.DrawEllipse(pen,33,27,15,15);Look.Dot(g,40.5f,27,2.6f,Look.Spark);Look.Text(g,"Crystal OS","Segoe UI Semibold",14,Look.Soft,new RectangleF(58,23,200,22),StringAlignment.Near,false);
            int at=page==4?2:page;for(int i=0;i<4;i++){float x=496+i*110;bool now=i==at;Color c=page==4&&now||page==1&&now?Look.Danger:i<=at?Look.Light:Dim;Look.Text(g,Way[i],now?"Segoe UI Semibold":"Segoe UI",13,now?Look.Ink:Look.Quiet,new RectangleF(x,20,102,20),StringAlignment.Near,false);Bar(g,x,45,102,i<=at?1:0,c);}
        }
        protected override void OnPaint(PaintEventArgs e){Show(e.Graphics);}
        void Show(Graphics g){
            g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.Clear(Look.Back);g.ScaleTransform(zoom,zoom);
            float spin=(float)(clock.Elapsed.TotalSeconds%4.2/4.2);var card=new RectangleF(496,68,432,400);
            if(page==0)Ring(g,"USB","Crystal OS auf einen USB-Stick",latest+"\n"+(iso==null?"Windows 11 kommt direkt von Microsoft":Path.GetFileName(iso))+(extra!=null?"\nmit deiner Zusatzdatei":""),spin,.34f,Look.Light);
            else if(page==1)Ring(g,"Achtung","Alles auf dem Stick wird gel\u00F6scht","Das l\u00E4sst sich nicht r\u00FCckg\u00E4ngig machen.",.62f,.34f,Look.Danger);
            else if(page==2){int step=writer==null?0:writer.Step;Ring(g,(int)(shown*100)+" %",step<0?"Gleich geht es los":Writer.Steps[step],writer==null?"":writer.Rate,shown,Math.Max(.002f,shown),Look.Light);}
            else if(page==3)Ring(g,"","Der USB-Stick ist bereit","Alle Dateien wurden zur\u00FCckgelesen und stimmen.",.999f,.999f,Look.Light);
            else Ring(g,"Stopp","Es hat nicht geklappt","Es geht dort weiter, wo es aufgeh\u00F6rt hat.",.62f,.34f,Look.Danger);
            Head(g);Fill(g,card,18,Card,page==1||page==4?Look.Blend(Edge,Look.Danger,.35f):Edge);Inside(g);
            // A new page comes softly out of the card.
            double age=preview?1:(clock.Elapsed.TotalSeconds-since)/.32;if(age<1)Fill(g,new RectangleF(498,70,428,396),16,Color.FromArgb((int)(255*Math.Pow(1-Math.Max(0,age),2)),Card),Color.Transparent);
            Foot(g);
        }
        void Foot(Graphics g){
            if(page==0){if(iso!=null)Ghost(g,Get,"Doch automatisch");Pill(g,Next,"Weiter",Ready);}
            else if(page==1){Ghost(g,Back,"Zur\u00FCck");Pill(g,Next,"L\u00F6schen und erstellen",true);}
            else if(page==2)Ghost(g,Stop,writer!=null&&writer.Cancel?"Wird abgebrochen \u2026":(DateTime.UtcNow-sure).TotalSeconds<5?"Wirklich abbrechen?":"Abbrechen");
            else if(page==3){if(writer==null||!writer.Whole1)if(removed)Look.Text(g,"Gel\u00F6scht","Segoe UI",15,Look.Quiet,Area(Remove),StringAlignment.Center,false);else Ghost(g,Remove,"Geladenes l\u00F6schen");Pill(g,Next,"Schlie\u00DFen",true);}
            else Pill(g,Next,"Noch einmal",true);
        }
        void Inside(Graphics g){
            if(page==0){
                var l=sticks;string no=space;Title2(g,"Welcher Stick?",no!=null?no:l!=null&&l.Count>4?"Weitere Sticks bitte abziehen, damit die Wahl eindeutig bleibt.":"Mindestens 16 GB. Der Inhalt wird sp\u00E4ter gel\u00F6scht.",no!=null?Look.Danger:Look.Quiet);
                if(l==null||l.Count==0){
                    float wave=.35f+.3f*(float)Math.Sin(clock.Elapsed.TotalSeconds*2.2);Look.Glow(g,712,236,64,Look.Light,.22f*wave+.05f);g.TranslateTransform(712,236);g.ScaleTransform(1.7f,1.7f);Plug(g,0,0,Look.Blend(Look.Quiet,Look.Light,wave));g.ScaleTransform(1/1.7f,1/1.7f);g.TranslateTransform(-712,-236);
                    Look.Text(g,l==null?"Sticks werden gesucht \u2026":"Steck einen USB-Stick ein","Segoe UI Semibold",16,Look.Ink,new RectangleF(520,292,384,26),StringAlignment.Center,false);if(l!=null)Look.Text(g,"Er erscheint hier von selbst.","Segoe UI",14,Look.Quiet,new RectangleF(520,318,384,24),StringAlignment.Center,false);
                }else for(int i=0;i<Math.Min(4,l.Count);i++){
                    var r=Area(Row+i);bool on=chosen!=null&&chosen.Number==l[i].Number,over=hover==Row+i;
                    Fill(g,r,12,on?Lit:over?Color.FromArgb(27,27,31):Card,on?Look.Blend(Edge,Look.Light,.6f):over?Edge:Color.Transparent);
                    Plug(g,r.X+28,r.Y+29,on?Look.Light:Look.Quiet);
                    Look.Text(g,l[i].Name,on?"Segoe UI Semibold":"Segoe UI",16,on?Look.Ink:Look.Soft,new RectangleF(r.X+56,r.Y+6,r.Width-150,24),StringAlignment.Near,false);
                    Look.Text(g,Units.Text(l[i].Size),"Segoe UI Semibold",15,on?Look.Light:Look.Soft,new RectangleF(r.Right-104,r.Y+6,88,24),StringAlignment.Far,false);
                    Look.Text(g,l[i].Note,"Segoe UI",13,Look.Quiet,new RectangleF(r.X+56,r.Y+28,r.Width-72,18),StringAlignment.Near,false);
                    Bar(g,r.X+56,r.Y+50,r.Width-72,l[i].Size>0?l[i].Used/(float)l[i].Size:0,on?Look.Light:Look.Quiet);
                }
                Line(g);Words(g,Pick,iso==null?"Eigene Windows-ISO verwenden":"Andere ISO-Datei w\u00E4hlen");
            }else if(page==1&&chosen!=null){
                Title2(g,"Dieser Stick wird gel\u00F6scht","Bitte noch einmal genau hinsehen.",Look.Quiet);Fill(g,new RectangleF(508,152,408,84),12,Color.FromArgb(38,26,24),Look.Blend(Edge,Look.Danger,.5f));
                g.TranslateTransform(544,195);g.ScaleTransform(1.3f,1.3f);Plug(g,0,0,Look.Danger);g.ScaleTransform(1/1.3f,1/1.3f);g.TranslateTransform(-544,-195);
                Look.Text(g,chosen.Name,"Segoe UI Semibold",19,Look.Ink,new RectangleF(580,166,320,28),StringAlignment.Near,false);Look.Text(g,Units.Text(chosen.Size)+"  \u00B7  "+chosen.Note,"Segoe UI",14,Look.Soft,new RectangleF(580,196,326,22),StringAlignment.Near,false);
                string[] t={"Der Stick startet danach jeden PC mit UEFI","Er richtet dort Crystal OS ein","Er hat ein Laufwerk mit h\u00F6chstens 32 GB"};
                for(int i=0;i<t.Length;i++){Look.Dot(g,528,270+i*34,3,Look.Light);Look.Text(g,t[i],"Segoe UI",15,Look.Soft,new RectangleF(546,256+i*34,360,28),StringAlignment.Near,false);}
            }else if(page==2){
                int step=writer==null?0:writer.Step,count=0;for(int i=0;i<Writer.Steps.Length;i++)if(writer==null||!writer.Skips(i))count++;
                int y=106;using(var pen=new Pen(Color.FromArgb(48,48,53),2))g.DrawLine(pen,532,y,532,y+(count-1)*44);bool first=true;
                for(int i=0;i<Writer.Steps.Length;i++){
                    if(writer!=null&&writer.Skips(i))continue;bool now=i==step,past=i<step;
                    if((past||now)&&!first)using(var pen=new Pen(Look.Blend(Card,Look.Light,.7f),2))g.DrawLine(pen,532,y-44,532,y);first=false;y+=44;
                }
                y=106;for(int i=0;i<Writer.Steps.Length;i++){
                    if(writer!=null&&writer.Skips(i))continue;bool now=i==step,past=i<step;
                    if(now){Look.Glow(g,532,y,24,Look.Light,.5f);Look.Dot(g,532,y,8,Look.Light);Look.Dot(g,532,y,4,Look.Spark);}
                    else if(past){Look.Dot(g,532,y,9,Look.Light);Tick(g,532,y,4,1.8f,Look.Back);}
                    else{Look.Dot(g,532,y,8,Color.FromArgb(48,48,53));Look.Dot(g,532,y,6,Card);}
                    Look.Text(g,Writer.Steps[i],now?"Segoe UI Semibold":"Segoe UI",now?17:15,now?Look.Ink:past?Look.Soft:Look.Quiet,new RectangleF(558,y-(now?17:14),250,28),StringAlignment.Near,false);
                    if(now&&writer!=null){Look.Text(g,(int)(writer.Part*100)+" %","Segoe UI Semibold",14,Look.Light,new RectangleF(804,y-17,100,28),StringAlignment.Far,false);Bar(g,558,y+13,346,writer.Part,Look.Light);}
                    y+=44;
                }
                Line(g);int min=(int)work.Elapsed.TotalMinutes;Look.Text(g,min<1?"gerade gestartet":"l\u00E4uft seit "+min+(min==1?" Minute":" Minuten"),"Segoe UI",13,Look.Quiet,new RectangleF(740,424,164,32),StringAlignment.Far,false);
            }else if(page==3){
                Title2(g,"So geht es weiter","Den Stick kannst du jetzt abziehen.",Look.Quiet);
                string[] t={"Stick in den PC stecken, der neu eingerichtet wird","Beim Einschalten F12, F11, F8 oder Esc dr\u00FCcken","Den USB-Stick ausw\u00E4hlen","Crystal OS f\u00FChrt durch den Rest"};
                for(int i=0;i<t.Length;i++){float y=176+i*58;Look.Dot(g,534,y,15,Lit);using(var pen=new Pen(Look.Blend(Edge,Look.Light,.5f),1))g.DrawEllipse(pen,519,y-15,30,30);Look.Text(g,(i+1).ToString(),"Segoe UI Semibold",14,Look.Light,new RectangleF(519,y-16,30,30),StringAlignment.Center,false);Look.Text(g,t[i],"Segoe UI",15,Look.Soft,new RectangleF(564,y-15,350,30),StringAlignment.Near,false);}
            }else if(page==4){
                Title2(g,"Was passiert ist","Genaueres steht im Protokoll.",Look.Quiet);
                Look.Text(g,writer==null?"Der Stick hat Daten falsch gespeichert (sources\\boot.wim). Er ist wahrscheinlich defekt.":writer.Error,"Segoe UI",15,Look.Soft,new RectangleF(520,156,384,250),StringAlignment.Near,true);
            }
            if(page>1){if(page!=2)Line(g);Words(g,Log,"Protokoll \u00F6ffnen");}
        }
        // Pictures and checks without touching any disk.
        public static void Picture(string file,int page){
            using(var w=new UsbWindow("",true))using(var b=new Bitmap(960,560)){
                w.sticks=new List<Stick>{new Stick{Number=3,Name="SanDisk Ultra",Id="a",Letters="F:",Size=61530439680,Used=26400000000},new Stick{Number=4,Name="Kingston DataTraveler",Id="b",Letters="G:",Size=31000000000}};
                w.chosen=w.sticks[0];w.latest="Version 2026-12-26  \u00B7  31 MB";w.reachable=true;w.extra="x";if(file.EndsWith("b.png"))w.iso="D:\\Win11_26H2_German_x64.iso";w.page=page;
                if(page==2){w.writer=new Writer("",null,"",w.chosen,"");w.writer.Step=5;w.writer.Sample(.46f);w.shown=w.writer.Whole;}
                if(file.EndsWith("leer.png")){w.sticks.Clear();w.chosen=null;}if(file.EndsWith("platz.png"))w.space="Auf Laufwerk C: fehlt Platz: 25 GB n\u00F6tig, 9,4 GB frei";
                using(var g=Graphics.FromImage(b))w.OnPaint(new PaintEventArgs(g,new Rectangle(0,0,960,560)));b.Save(file,ImageFormat.Png);
            }
        }
        public static string Test(){
            var bad=new List<string>();Action<bool,string> t=(ok,name)=>{if(!ok)bad.Add(name);};
            t(Sticks.Allowed(7,false,false,16000000000),"USB");t(!Sticks.Allowed(7,true,false,16000000000),"Systemlaufwerk");t(!Sticks.Allowed(7,false,true,16000000000),"Startlaufwerk");
            t(!Sticks.Allowed(11,false,false,2000000000000),"SATA");t(!Sticks.Allowed(17,false,false,1000000000000),"NVMe");t(!Sticks.Allowed(7,false,false,8000000000),"zu klein");
            t(Writer.Needed(Path.Combine(Path.GetTempPath(),"gibt-es-nicht"))==25000000000,"Platzbedarf");using(var i=Badge())t(i.Width>=32,"Symbol");
            t(Units.Text(9532342272)=="9,5 GB","Einheit "+Units.Text(9532342272));t(Units.Time(600)=="noch etwa 10 Minuten","Zeit");t(Units.Of(2345000000,6200000000)=="2,3 von 6,2 GB","Menge "+Units.Of(2345000000,6200000000));t(Units.Of(0,27500000)=="0,0 von 27,5 MB","Menge "+Units.Of(0,27500000));
            t(Writer.Signer("Valid|CN=Valve Corp., O=Valve Corp., L=Bellevue","Valve Corp."),"Unterschrift");t(!Writer.Signer("Valid|CN=Valve Corp. Fake, O=Nope","Valve Corp."),"falscher Name");t(!Writer.Signer("HashMismatch|O=Valve Corp.","Valve Corp."),"besch\u00E4digt");
            return bad.Count==0?"PASS":"FAIL "+string.Join(", ",bad);
        }
        public static string List(){return string.Join("\n",Sticks.Find().Select(s=>s.Number+" "+s.Text+" "+s.Note));}
    }
}
'@
        if(!('DarkCrystal.UsbWindow' -as [type])){Add-Type -TypeDefinition $code -ReferencedAssemblies System,System.Core,System.Drawing,System.Windows.Forms,System.Management,System.Web.Extensions,System.IO.Compression,System.IO.Compression.FileSystem}
        [DarkCrystal.UsbWindow]::Start('https://github.com/kislab/CrystalOS/releases')
    }catch{
        Add-Type -AssemblyName System.Windows.Forms
        [void][Windows.Forms.MessageBox]::Show($_.Exception.Message,'Crystal OS')
    }
}
& $crystalUsb $PSCommandPath