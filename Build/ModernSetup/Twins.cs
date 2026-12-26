using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DarkCrystal {
    // Own sound scheme "Crystal OS". It also appears in the sound settings of Windows; the sounds of Windows stay stored there.
    static class Sounds {
        const string Base="AppEvents\\Schemes",Scheme="CrystalOS";
        static readonly string[] map=("SystemAsterisk|Hinweis|SystemNotification|Hinweis|.Default|Hinweis|SystemExclamation|Warnung|LowBatteryAlarm|Warnung|SystemHand|Fehler|CriticalBatteryAlarm|Fehler|DeviceFail|Fehler|WindowsUAC|Frage|SystemQuestion|Frage|DeviceConnect|An|DeviceDisconnect|Ab|MailBeep|Meldung|Notification.Default|Meldung|Notification.Mail|Meldung|Notification.Reminder|Meldung|Notification.Proximity|Meldung|Notification.IM|Nachricht|Notification.SMS|Nachricht|MessageNudge|Nachricht|EmptyRecycleBin|Papierkorb").Split('|');
        public static string Folder{get{return Path.Combine(Desk.Folder,"Extras\\Klang");}}
        static string File(string name){int i=Array.IndexOf(map,name);return i<0||i%2!=0?null:Path.Combine(Folder,map[i+1]+".wav");}
        public static bool On(RegistryKey user){using(var k=user.OpenSubKey(Base))return k!=null&&Convert.ToString(k.GetValue(""))==Scheme;}
        static string Text(RegistryKey k,string sub){using(var s=k.OpenSubKey(sub))return s==null?"":Convert.ToString(s.GetValue("",null,RegistryValueOptions.DoNotExpandEnvironmentNames));}
        static void Put(RegistryKey k,string sub,string value){using(var s=k.CreateSubKey(sub))s.SetValue("",value,value.IndexOf('%')>=0?RegistryValueKind.ExpandString:RegistryValueKind.String);}
        // Off returns only the events that still play an own sound; sounds chosen by the user in Windows stay.
        public static void Set(RegistryKey user,bool on){
            using(var root=user.CreateSubKey(Base)){
                if(on)Put(root,"Names\\"+Scheme,"Crystal OS");
                foreach(string app in new[]{".Default","Explorer"})using(var events=root.CreateSubKey("Apps\\"+app)){
                    var names=new List<string>(events.GetSubKeyNames());
                    if(on)for(int i=0;i<map.Length;i+=2)if((map[i]=="EmptyRecycleBin")==(app=="Explorer")&&!names.Contains(map[i]))names.Add(map[i]);
                    foreach(string name in names)using(var e=events.CreateSubKey(name)){
                        string own=(name=="EmptyRecycleBin")==(app=="Explorer")?File(name):null;
                        if(on){Put(e,Scheme,own??Text(e,".Default"));if(own!=null)Put(e,".Current",own);}
                        else if(Text(e,".Current").StartsWith(Folder,StringComparison.OrdinalIgnoreCase))Put(e,".Current",Text(e,".Default"));
                    }
                }
                root.SetValue("",on?Scheme:".Default");
            }
        }
        public static void Play(string name){string file=Path.Combine(Folder,name+".wav");if(System.IO.File.Exists(file))using(var p=new System.Media.SoundPlayer(file))p.Play();}
        public static bool Test(){
            string path="Software\\CrystalOS-Test-"+Guid.NewGuid().ToString("N");
            try{
                using(var user=Registry.CurrentUser.CreateSubKey(path)){
                    foreach(string e in new[]{".Default\\SystemHand","Explorer\\EmptyRecycleBin",".Default\\WindowsUnlock",".Default\\MailBeep"})foreach(string s in new[]{".Default",".Current"})using(var k=user.CreateSubKey(Base+"\\Apps\\"+e+"\\"+s))k.SetValue("","C:\\alt\\"+e.Replace('\\','_')+".wav");
                    Set(user,true);using(var a=user.OpenSubKey(Base+"\\Apps")){
                        bool on=On(user)&&Text(a,".Default\\SystemHand\\.Current").EndsWith("Klang\\Fehler.wav")&&Text(a,"Explorer\\EmptyRecycleBin\\.Current").EndsWith("Papierkorb.wav")&&Text(a,".Default\\WindowsUnlock\\.Current")=="C:\\alt\\.Default_WindowsUnlock.wav"&&Text(a,".Default\\WindowsUnlock\\CrystalOS")=="C:\\alt\\.Default_WindowsUnlock.wav";
                        using(var k=user.CreateSubKey(Base+"\\Apps\\.Default\\MailBeep\\.Current"))k.SetValue("","D:\\eigen.wav");
                        Set(user,false);return on&&!On(user)&&Text(a,".Default\\SystemHand\\.Current")=="C:\\alt\\.Default_SystemHand.wav"&&Text(a,".Default\\MailBeep\\.Current")=="D:\\eigen.wav";
                    }
                }
            }finally{Registry.CurrentUser.DeleteSubKeyTree(path,false);}
        }
    }

    // Files with exactly the same content. Compared by size, then by the beginning, then completely.
    sealed class Twin {
        public string Path;public long Size;public DateTime Made,Written;public bool Remove;
        public sealed class Group{public List<Twin> Files=new List<Twin>();public long Size{get{return Files[0].Size;}}}
        [StructLayout(LayoutKind.Sequential)] struct Info{public uint Attributes;public long A,B,C;public uint Volume,SizeHigh,SizeLow,Links,High,Low;}
        [DllImport("kernel32.dll")] static extern bool GetFileInformationByHandle(IntPtr file,out Info info);
        // Programs and games need their copies, so their folders are never searched.
        static readonly Regex skip=new Regex(@"^(\..*|\$.*|windows|program files.*|programme|programdata|appdata|node_modules|steamapps|steamlibrary|epic games|xboxgames|windowsapps|battle\.net|ubisoft game launcher|ea games|system volume information|customsetup)$",RegexOptions.IgnoreCase);
        const int Cloud=0x1000|0x40000|0x400000; // only in the cloud: reading would download them
        public static List<string> Own(){
            var list=new List<string>();string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach(string f in new[]{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),System.IO.Path.Combine(home,"Downloads"),System.IO.Path.Combine(home,"Screenshots")})if(f.Length>3&&Directory.Exists(f))list.Add(f);
            return list;
        }
        public static bool Allowed(string folder){foreach(string part in folder.Split('\\'))if(part.Length>0&&skip.IsMatch(part))return false;return true;}
        static List<Twin> Walk(List<string> folders,Func<bool> stop,Action<int> tell){
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var files=new List<Twin>();var open=new Stack<string>(folders);
            while(open.Count>0&&!stop()){
                string folder=open.Pop();if(!seen.Add(folder.TrimEnd('\\')))continue;FileSystemInfo[] all;
                try{all=new DirectoryInfo(folder).GetFileSystemInfos();}catch(IOException){continue;}catch(UnauthorizedAccessException){continue;}catch(System.Security.SecurityException){continue;}
                foreach(var e in all)try{
                    int a=(int)e.Attributes;if((a&(int)(FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System))!=0)continue;
                    if(e is DirectoryInfo){if(!skip.IsMatch(e.Name))open.Push(e.FullName);continue;}
                    var f=(FileInfo)e;if((a&Cloud)!=0||f.Length<1024)continue;files.Add(new Twin{Path=f.FullName,Size=f.Length,Made=f.CreationTimeUtc,Written=f.LastWriteTimeUtc});if(files.Count%500==0)tell(files.Count);
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return files;
        }
        // Null when the file cannot be read. "whole" false reads only the first 64 KB.
        static string Hash(Twin t,bool whole,Func<bool> stop,Action<long> read){
            try{
                using(var s=new FileStream(t.Path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,1<<16,FileOptions.SequentialScan))using(var sha=SHA256.Create()){
                    var data=new byte[whole?1<<20:1<<16];int n;string id="";
                    if(whole){Info i;if(GetFileInformationByHandle(s.SafeFileHandle.DangerousGetHandle(),out i)&&i.Links>1)id="|"+i.Volume+"-"+i.High+"-"+i.Low;}
                    do{n=s.Read(data,0,data.Length);sha.TransformBlock(data,0,n,null,0);read(n);if(stop())return null;}while(whole&&n>0);
                    sha.TransformFinalBlock(data,0,0);return BitConverter.ToString(sha.Hash)+id;
                }
            }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
        }
        static List<List<Twin>> Split(List<Twin> files,Func<Twin,string> key){
            var map=new Dictionary<string,List<Twin>>();foreach(var f in files){string k=key(f);if(k==null)continue;List<Twin> l;if(!map.TryGetValue(k,out l))map[k]=l=new List<Twin>();l.Add(f);}
            var result=new List<List<Twin>>();foreach(var l in map.Values)if(l.Count>1)result.Add(l);return result;
        }
        public static List<Group> Find(List<string> folders,Func<bool> stop,Action<string,float> tell){
            var files=Walk(folders,stop,delegate(int n){tell(n.ToString("#,0")+" Dateien gesehen",0);});var same=new List<List<Twin>>();int done=0,all=0;var sizes=Split(files,delegate(Twin f){return f.Size.ToString();});foreach(var l in sizes)all+=l.Count;
            foreach(var l in sizes){if(stop())return null;same.AddRange(Split(l,delegate(Twin f){if(++done%50==0)tell("Anfänge werden verglichen",.1f*done/Math.Max(1,all));return Hash(f,false,stop,delegate{});}));}
            long bytes=0,total=0;foreach(var l in same)total+=l.Count*l[0].Size;var watch=Stopwatch.StartNew();var groups=new List<Group>();
            foreach(var l in same)foreach(var twins in Split(l,delegate(Twin f){
                string h=Hash(f,true,stop,delegate(long n){bytes+=n;if(watch.ElapsedMilliseconds>120){watch.Restart();tell(System.IO.Path.GetFileName(f.Path),.1f+.9f*bytes/Math.Max(1f,total));}});
                if(h==null)return null;int cut=h.IndexOf('|');if(cut>0){f.Link=h.Substring(cut);h=h.Substring(0,cut);}return h;
            })){
                // Two names of one file on the disk take no additional space.
                var g=new Group();var links=new HashSet<string>();foreach(var t in twins)if(t.Link==null||links.Add(t.Link))g.Files.Add(t);if(g.Files.Count<2)continue;
                g.Files.Sort(delegate(Twin a,Twin b){int c=Copy(a).CompareTo(Copy(b));return c!=0?c:a.Made!=b.Made?a.Made.CompareTo(b.Made):string.Compare(a.Path,b.Path,StringComparison.OrdinalIgnoreCase);});
                for(int i=1;i<g.Files.Count;i++)g.Files[i].Remove=true;groups.Add(g);
            }
            if(stop())return null;groups.Sort(delegate(Group a,Group b){return ((b.Files.Count-1)*b.Size).CompareTo((a.Files.Count-1)*a.Size);});return groups;
        }
        string Link;
        // The one that looks like the original stays: no "Kopie" or "(1)" in the name, then not in the downloads, then the oldest.
        static int Copy(Twin t){return (Regex.IsMatch(System.IO.Path.GetFileNameWithoutExtension(t.Path),@"( - Kopie| - Copy|\(\d+\))( \(\d+\))?$",RegexOptions.IgnoreCase)?2:0)+(t.Path.IndexOf("\\Downloads\\",StringComparison.OrdinalIgnoreCase)>=0?1:0);}
        bool Unchanged(){try{var f=new FileInfo(Path);return f.Exists&&f.Length==Size&&f.LastWriteTimeUtc==Written;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}}
        // Only files that have not changed since the search, and only while an unchanged copy stays.
        public static List<Twin> Ready(List<Group> groups){
            var list=new List<Twin>();foreach(var g in groups){if(!g.Files.Exists(delegate(Twin t){return !t.Remove&&t.Unchanged();}))continue;foreach(var t in g.Files)if(t.Remove&&t.Unchanged())list.Add(t);}return list;
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Work{public IntPtr Window;public uint Kind;public string From,To;public ushort Flags;[MarshalAs(UnmanagedType.Bool)] public bool Aborted;public IntPtr Map;public string Title;}
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SHFileOperation(ref Work work);
        // Recycle bin; where a drive has none, Windows asks before it deletes for good.
        public static int Bin(IntPtr window,List<Twin> list){
            var names=new System.Text.StringBuilder();foreach(var t in list)names.Append(t.Path).Append('\0');var w=new Work{Window=window,Kind=3,From=names.Append('\0').ToString(),Flags=0x40|0x10|0x4000};int code=SHFileOperation(ref w);return code!=0?code:w.Aborted?-1:0;
        }
    }

    sealed class TwinWindow : Form {
        enum Step{Choose,Search,Result}
        Step step=Step.Choose;List<Twin.Group> groups=new List<Twin.Group>();readonly List<object> rows=new List<object>();int first=0,hover=-1,runs=0;float part=0,shown=0,zoom;string status="";volatile bool stop=false;
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=40};readonly Stopwatch clock=Stopwatch.StartNew();const int Rows=14;const float High=30;
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);int dark=1;DwmSetWindowAttribute(Handle,20,ref dark,4);}
        public TwinWindow(){
            Text="Doppelte Dateien";BackColor=Look.Back;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;KeyPreview=true;StartPosition=FormStartPosition.CenterScreen;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))zoom=Math.Min(g.DpiX/96f*1.15f,Screen.PrimaryScreen.WorkingArea.Height/660f);ClientSize=new Size((int)(960*zoom),(int)(580*zoom));
            try{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch(ArgumentException){}
            timer.Tick+=delegate{if(step!=Step.Result||hover>=0)Invalidate(new Rectangle(0,0,(int)(340*zoom),ClientSize.Height));};timer.Start();FormClosed+=delegate{stop=true;timer.Dispose();};KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Escape)Close();};
        }
        public void Sample(){groups.Clear();foreach(string s in "Urlaub 2025.mp4|1.4|Videos\\Urlaub 2025.mp4|Downloads\\Urlaub 2025 (1).mp4;Projekt.zip|0.35|Dokumente\\Projekt.zip|Desktop\\Projekt - Kopie.zip|Downloads\\Projekt.zip;Foto.jpg|0.004|Bilder\\Foto.jpg|Desktop\\Foto.jpg".Split(';')){var p=s.Split('|');var g=new Twin.Group();for(int i=2;i<p.Length;i++)g.Files.Add(new Twin{Path=p[i],Size=(long)(double.Parse(p[1],System.Globalization.CultureInfo.InvariantCulture)*(1<<30)),Remove=i>2});groups.Add(g);}Fill();}
        void Fill(){rows.Clear();foreach(var g in groups){rows.Add(g);foreach(var t in g.Files)rows.Add(t);}first=0;step=Step.Result;Invalidate();}
        long Marked(out int count){long n=0;count=0;foreach(var g in groups)foreach(var t in g.Files)if(t.Remove){n+=t.Size;count++;}return n;}
        void Search(List<string> folders){
            stop=false;int run=++runs;step=Step.Search;status="Dateien werden gesucht";part=shown=0;Invalidate();
            ThreadPool.QueueUserWorkItem(delegate{
                List<Twin.Group> found=null;string error=null;try{found=Twin.Find(folders,delegate{return stop;},delegate(string s,float p){status=s;part=p;});}catch(Exception ex){error=ex.Message;Note.Log("Doppelte Dateien: "+ex);}
                try{BeginInvoke(new Action(delegate{if(run!=runs)return;if(found==null){step=Step.Choose;status=error==null?"Abgebrochen":"Die Suche ist fehlgeschlagen: "+error;Invalidate();return;}groups=found;Fill();}));}catch(InvalidOperationException){}
            });
        }
        // 0 and 1 are the two words at the bottom, 100+ rows
        RectangleF Place(int id){return id<2?new RectangleF(id==0?372:640,528,id==0?250:200,34):new RectangleF(360,62+(id-100-first)*High,572,High);}
        int At(Point p){float x=p.X/zoom,y=p.Y/zoom;for(int i=0;i<2;i++)if(Label(i).Length>0&&Place(i).Contains(x,y))return i;if(step==Step.Result)for(int i=first;i<Math.Min(rows.Count,first+Rows);i++)if(rows[i] is Twin&&Place(100+i).Contains(x,y))return 100+i;return -1;}
        string Label(int i){
            if(step==Step.Choose)return i==0?"Eigene Dateien durchsuchen":"Ordner wählen …";if(step==Step.Search)return i==0?"Abbrechen":"";int n;long size=Marked(out n);
            return i==1?"Neue Suche":n==0?"":"In den Papierkorb ("+Freshen.Plain(size)+")";
        }
        protected override void OnMouseMove(MouseEventArgs e){int id=At(e.Location);if(id!=hover){hover=id;Cursor=id>=0?Cursors.Hand:Cursors.Default;Invalidate();}}
        protected override void OnMouseWheel(MouseEventArgs e){first=Math.Max(0,Math.Min(rows.Count-Rows,first-Math.Sign(e.Delta)*3));Invalidate();}
        protected override void OnMouseClick(MouseEventArgs e){
            int id=At(e.Location);if(id<0)return;
            if(id>=100){var t=(Twin)rows[id-100];if(e.Button==MouseButtons.Right){Process.Start(new ProcessStartInfo("explorer.exe","/select,\""+t.Path+"\""){UseShellExecute=false});return;}Turn(t);Invalidate();return;}
            if(e.Button!=MouseButtons.Left)return;
            if(step==Step.Search){stop=true;return;}if(step==Step.Result){if(id==1){step=Step.Choose;status="";Invalidate();}else Move();return;}
            if(id==0){Search(Twin.Own());return;}
            using(var pick=new FolderBrowserDialog{Description="In welchem Ordner sollen doppelte Dateien gesucht werden?",ShowNewFolderButton=false}){
                if(pick.ShowDialog(this)!=DialogResult.OK)return;if(!Twin.Allowed(pick.SelectedPath)){status="Ordner von Windows, Programmen und Spielen werden nicht durchsucht.";Invalidate();return;}Search(new List<string>{pick.SelectedPath});
            }
        }
        // One file of every group always stays.
        public void Turn(Twin t){var g=groups.Find(delegate(Twin.Group x){return x.Files.Contains(t);});if(!t.Remove&&g.Files.FindAll(delegate(Twin x){return !x.Remove;}).Count<2){status="Ein Exemplar bleibt immer erhalten.";return;}t.Remove=!t.Remove;status="";}
        public static bool Test(string folder){
            var w=new TwinWindow();w.Sample();var g=w.groups[1];w.Turn(g.Files[0]);bool one=!g.Files[0].Remove;w.Turn(g.Files[1]);w.Turn(g.Files[0]);bool two=!g.Files[1].Remove&&g.Files[0].Remove;w.Dispose();
            Directory.CreateDirectory(folder+"\\Downloads");Directory.CreateDirectory(folder+"\\steamapps");var data=new byte[200000];new Random(5).NextBytes(data);Action<string,byte[]> put=delegate(string n,byte[] d){File.WriteAllBytes(folder+"\\"+n,d);};
            put("Bild.jpg",data);put("Bild - Kopie.jpg",data);put("Downloads\\Bild.jpg",data);put("steamapps\\Bild.jpg",data);var other=(byte[])data.Clone();other[199999]^=1;put("Fast gleich.jpg",other);put("klein1.txt",new byte[20]);put("klein2.txt",new byte[20]);
            var found=Twin.Find(new List<string>{folder,folder+"\\Downloads"},delegate{return false;},delegate{});bool three=found.Count==1&&found[0].Files.Count==3&&found[0].Files[0].Path.EndsWith("\\Bild.jpg")&&!found[0].Files[0].Path.Contains("Downloads")&&!found[0].Files[0].Remove&&Twin.Ready(found).Count==2;
            File.AppendAllText(folder+"\\Downloads\\Bild.jpg","x");bool four=Twin.Ready(found).Count==1;File.Delete(folder+"\\Bild.jpg");bool five=Twin.Ready(found).Count==0;
            return one&&two&&three&&four&&five&&!Twin.Allowed("C:\\Windows\\Fonts")&&!Twin.Allowed("D:\\SteamLibrary")&&Twin.Allowed("D:\\Fotos");
        }
        new void Move(){
            var list=Twin.Ready(groups);if(list.Count==0){status="Diese Dateien haben sich inzwischen geändert. Bitte neu suchen.";Invalidate();return;}
            long size=0;foreach(var t in list)size+=t.Size;var ask=new Note(list.Count.ToString(),list.Count==1?"Diese Kopie in den Papierkorb legen?":"Diese Kopien in den Papierkorb legen?",new List<string>{"Das sind "+Freshen.Plain(size)+". Von jeder Datei bleibt ein Exemplar.","Aus dem Papierkorb kannst du sie zurückholen."},"In Papierkorb",null,false);
            if(ask.ShowDialog(this)!=DialogResult.OK)return;int code=Twin.Bin(Handle,list);
            foreach(var g in groups)g.Files.RemoveAll(delegate(Twin t){return t.Remove&&!File.Exists(t.Path);});groups.RemoveAll(delegate(Twin.Group g){return g.Files.Count<2;});int keep=first;Fill();first=Math.Max(0,Math.Min(keep,rows.Count-Rows));
            status=code==0?"Erledigt. Die Kopien liegen im Papierkorb.":code==-1?"Abgebrochen, ein Teil kann schon im Papierkorb liegen.":"Windows konnte nicht alles verschieben (Code "+code+").";
        }
        static void Line(Graphics g,string text,Color color,RectangleF area){using(var font=new Font("Segoe UI",14.5f,FontStyle.Regular,GraphicsUnit.Pixel))using(var brush=new SolidBrush(color))using(var f=new StringFormat(StringFormat.GenericTypographic){LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisPath}){f.FormatFlags=StringFormatFlags.NoWrap;g.DrawString(text,font,brush,area,f);}}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.Clear(Look.Back);g.ScaleTransform(zoom,zoom);
            float pulse=.5f+.5f*(float)Math.Sin(clock.ElapsedMilliseconds%3600/3600.0*2*Math.PI);shown+=(part-shown)*.2f;int count;long size=Marked(out count);string centre,text=status;bool none=step==Step.Result&&groups.Count==0;
            if(step==Step.Search){float turn=part>0?shown:clock.ElapsedMilliseconds%4200/4200f;Look.SparkRing(g,170,200,112,turn,part>0?shown:.34f,Look.Light,pulse);centre=part>0?Math.Floor(part*100)+" %":"Suche";}
            else{Look.SparkRing(g,170,200,112,.12f,1,Look.Light,step==Step.Choose?pulse:0);centre=step==Step.Choose?"Doppelt?":none?"Sauber":Freshen.Plain(size);if(text.Length==0)text=step==Step.Choose?"Findet Dateien mit genau gleichem Inhalt. Es wird nichts ohne Nachfrage bewegt.":none?"Hier gibt es keine doppelten Dateien.":count+(count==1?" Kopie ist":" Kopien sind")+" zum Aufräumen markiert. Ein Klick ändert das, die rechte Taste zeigt die Datei im Ordner.";}
            Look.Text(g,centre,"Segoe UI Light",centre.Length>7?32:38,Look.Ink,new RectangleF(58,140,224,120),StringAlignment.Center,false);Look.Text(g,text,"Segoe UI",14,Look.Quiet,new RectangleF(34,362,272,120),StringAlignment.Center,true);
            Look.Text(g,step==Step.Result&&!none?"Gleicher Inhalt":"Doppelte Dateien","Segoe UI Semibold",16,Look.Ink,new RectangleF(372,28,500,26),StringAlignment.Near,false);
            if(step!=Step.Result){string[] info={"Eigene Dateien: Desktop, Dokumente, Bilder, Musik, Videos, Downloads","Mit „Ordner wählen“ auch andere Ordner und Festplatten","Windows, Programme, Spiele und versteckte Ordner werden ausgelassen","Dateien, die nur in der Cloud liegen, werden nicht heruntergeladen","Kopien kommen in den Papierkorb, ein Exemplar bleibt immer"};for(int i=0;i<info.Length;i++){Look.Dot(g,379,92+i*40,3,Look.Light);Look.Text(g,info[i],"Segoe UI",15,Look.Soft,new RectangleF(396,78+i*40,536,28),StringAlignment.Near,false);}}
            else for(int i=first;i<Math.Min(rows.Count,first+Rows);i++){
                var r=Place(100+i);var group=rows[i] as Twin.Group;
                if(group!=null){Look.Text(g,Path.GetFileName(group.Files[0].Path),"Segoe UI Semibold",15,Look.Ink,new RectangleF(372,r.Y+2,400,High),StringAlignment.Near,false);Look.Text(g,group.Files.Count+" × "+Freshen.Plain(group.Size),"Segoe UI",13,Look.Quiet,new RectangleF(780,r.Y+2,142,High),StringAlignment.Far,false);continue;}
                var t=(Twin)rows[i];bool lit=hover==100+i;if(!t.Remove)Look.Glow(g,392,r.Y+High/2,15,Look.Light,.45f);Look.Dot(g,392,r.Y+High/2,t.Remove?3:4.5f,t.Remove?Color.FromArgb(94,94,101):Look.Spark);
                string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)+"\\",path=t.Path.StartsWith(home,StringComparison.OrdinalIgnoreCase)?t.Path.Substring(home.Length):t.Path;
                Line(g,path,lit?Look.Light:t.Remove?Look.Quiet:Look.Soft,new RectangleF(410,r.Y,400,High));Look.Text(g,t.Remove?"Papierkorb":"bleibt","Segoe UI",13,t.Remove?Look.Quiet:Look.Light,new RectangleF(820,r.Y,102,High),StringAlignment.Far,false);
            }
            if(step==Step.Result&&rows.Count>Rows){float h=Rows*High,bar=Math.Max(20,h*Rows/rows.Count);using(var pen=new Pen(Color.FromArgb(80,80,87),3){StartCap=LineCap.Round,EndCap=LineCap.Round}){float y=64+(h-bar)*first/(rows.Count-Rows);g.DrawLine(pen,940,y,940,y+bar-4);}}
            for(int i=0;i<2;i++)Look.Text(g,Label(i),"Segoe UI Semibold",15,hover==i?Look.Spark:Look.Light,Place(i),StringAlignment.Near,false);
        }
    }
}
