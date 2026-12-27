using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace DarkCrystal {
    // New versions of the own functions from GitHub. The window only asks; an own process with administrator rights
    // loads the package itself, from the address in Version.json, which only administrators can change.
    static class Updates {
        public enum State {Unknown,Asking,Current,Ready,Working,Failed}
        public static volatile State Now=State.Unknown;public static volatile string Latest="",Error="";
        static string File1(string name){return Path.Combine(Desk.Folder,name);}
        static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
        static Dictionary<string,object> Read(string text){return Json.DeserializeObject(text) as Dictionary<string,object>;}
        static string Get(Dictionary<string,object> d,string key){object o;return d!=null&&d.TryGetValue(key,out o)?Convert.ToString(o):"";}
        static Dictionary<string,object> Own(){try{return Read(File.ReadAllText(File1("Version.json"),Encoding.UTF8));}catch(IOException){return null;}catch(ArgumentException){return null;}}
        public static string Installed{get{return Get(Own(),"version");}}
        public static bool Newer(string there,string here){Version a,b;return Version.TryParse(there,out a)&&(!Version.TryParse(here,out b)||a>b);}
        static HttpWebRequest Ask(string url){ServicePointManager.SecurityProtocol|=(SecurityProtocolType)3072;var r=(HttpWebRequest)WebRequest.Create(url);r.UserAgent="CrystalOS";r.Timeout=15000;r.ReadWriteTimeout=30000;return r;}
        static Dictionary<string,object> Manifest(string source){using(var a=Ask(source+"/latest/download/CrystalOS-Update.json").GetResponse())using(var r=new StreamReader(a.GetResponseStream(),Encoding.UTF8))return Read(r.ReadToEnd());}
        // Asked when the window opens.
        public static void Look1(){
            if(Now==State.Asking||Now==State.Working)return;string source=Get(Own(),"source");if(source.Length==0)return;Now=State.Asking;
            ThreadPool.QueueUserWorkItem(delegate{try{Latest=Get(Manifest(source),"version");Now=Newer(Latest,Installed)?State.Ready:State.Current;}catch(Exception){Now=State.Unknown;}});
        }
        static string Progress{get{return File1("State\\Update.txt");}}
        public static string Text{get{
            if(Now==State.Working)try{return "Update "+File.ReadAllText(Progress)+" %";}catch(IOException){return "Update läuft …";}
            return Now==State.Ready?"Update laden":Now==State.Current?"Aktuell":Now==State.Failed?"Update misslungen":Now==State.Asking?"Suche Updates …":"";
        }}
        // In the window: starts the work and afterwards the new programs with the normal rights of the user.
        public static void Start(Action done){
            if(Now==State.Working)return;Now=State.Working;
            ThreadPool.QueueUserWorkItem(delegate{
                try{
                    using(var p=Process.Start(new ProcessStartInfo(File1("CrystalPanel.exe"),"--update"){UseShellExecute=true,Verb="runas"})){p.WaitForExit();if(p.ExitCode!=0){Error=p.ExitCode==1?Last():"Das Update wurde nicht gestartet.";Now=State.Failed;return;}}
                    int me=Process.GetCurrentProcess().Id;foreach(var p in Process.GetProcessesByName("CrystalPanel"))using(p)if(p.Id!=me)try{p.Kill();p.WaitForExit(3000);}catch(Exception){}
                    Process.Start(new ProcessStartInfo(File1("CrystalPanel.exe"),"--background --silent"){UseShellExecute=false});Process.Start(new ProcessStartInfo(File1("CrystalPanel.exe")){UseShellExecute=false});done();
                }catch(System.ComponentModel.Win32Exception e){Error=e.Message;Now=State.Failed;}
            });
        }
        static string Last(){try{return File.ReadAllText(File1("Logs\\Update.txt"),Encoding.UTF8);}catch(IOException){return "Das Update ist misslungen.";}}
        static void Say(int part){try{File.WriteAllText(Progress,part.ToString());}catch(IOException){}}
        static void Drop(string f){if(!Directory.Exists(f))return;foreach(string x in Directory.GetFiles(f,"*",SearchOption.AllDirectories))File.SetAttributes(x,FileAttributes.Normal);Directory.Delete(f,true);}
        // Goes on where it stopped when the connection breaks, up to five times in a row.
        internal static void Fetch(Func<long,HttpWebRequest> ask,string file,long size,int wait){
            using(var to=File.Create(file))for(int failed=0;to.Length<size;){
                try{
                    using(var a=(HttpWebResponse)ask(to.Length).GetResponse())using(var from=a.GetResponseStream()){
                        if(to.Length>0&&a.StatusCode!=HttpStatusCode.PartialContent)to.SetLength(0); // the server started over
                        to.Seek(0,SeekOrigin.End);var b=new byte[1<<17];int n;while(to.Length<=size&&(n=from.Read(b,0,b.Length))>0){to.Write(b,0,n);failed=0;Say((int)Math.Min(80,to.Length*80/size));}
                    }
                    if(to.Length<size)throw new IOException("Die Verbindung wurde getrennt.");
                }catch(Exception e){if(!(e is WebException||e is IOException)||++failed>5)throw;Thread.Sleep(failed*wait);}
            }
        }
        // The service that draws the ring keeps running from the folder with the previous files until the next restart. Then a new folder is used.
        static string Room(string old){
            string parent=Path.GetDirectoryName(old);if(Directory.Exists(parent))foreach(string f in Directory.GetDirectories(parent,Path.GetFileName(old)+"*"))try{Drop(f);}catch(IOException){}catch(UnauthorizedAccessException){}
            return Directory.Exists(old)?old+"-"+DateTime.Now.ToString("yyyyMMddHHmmss"):old;
        }
        public static int Elevated(){
            try{
                Directory.CreateDirectory(File1("Logs"));Directory.CreateDirectory(File1("State"));Say(0);var own=Own();string source=Get(own,"source");var m=Manifest(source);
                string version=Get(m,"version"),tag=Get(m,"tag"),name=Get(m,"name"),sum=Get(m,"sha256");long size=Convert.ToInt64(m["size"]);
                if(!Newer(version,Get(own,"version")))return 0;
                foreach(string s in new[]{tag,name})if(!Regex.IsMatch(s,"^[A-Za-z0-9._-]{1,80}$"))throw new InvalidDataException("Die Angaben zum Update sind unvollständig.");
                string place=File1("State\\Update"),zip=Path.Combine(place,"Paket.zip"),fresh=Path.Combine(place,"Neu");Drop(place);Directory.CreateDirectory(fresh);
                Fetch(delegate(long at){var r=Ask(source+"/download/"+tag+"/"+name);if(at>0)r.AddRange(at);return r;},zip,size,1000);
                using(var sha=SHA256.Create())using(var s=File.OpenRead(zip))if(!string.Equals(BitConverter.ToString(sha.ComputeHash(s)).Replace("-",""),sum,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Die geladene Datei ist beschädigt. Es wurde nichts geändert.");
                Unpack(zip,fresh);Say(90);Swap(fresh,Desk.Folder,File1("State\\Vorher"));
                string after=File1("Scripts\\Nach-Update.ps1");if(File.Exists(after))using(var p=Process.Start(new ProcessStartInfo("powershell.exe","-NoProfile -ExecutionPolicy Bypass -File \""+after+"\""){UseShellExecute=false,CreateNoWindow=true}))p.WaitForExit(120000);
                Drop(place);Say(100);return 0;
            }catch(Exception e){try{File.WriteAllText(File1("Logs\\Update.txt"),e.Message,Encoding.UTF8);}catch(IOException){}return 1;}
        }
        internal static void Unpack(string zip,string into){
            string start=Path.GetFullPath(into)+"\\";
            using(var z=ZipFile.OpenRead(zip))foreach(var e in z.Entries){
                if(e.FullName.EndsWith("/")||e.FullName.EndsWith("\\"))continue;string file=Path.GetFullPath(Path.Combine(into,e.FullName.Replace('/','\\')));
                if(!file.StartsWith(start,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Im Update steht ein unerlaubter Pfad.");Directory.CreateDirectory(Path.GetDirectoryName(file));e.ExtractToFile(file,true);
            }
        }
        // A running program cannot be overwritten, but moved away. If one file fails, everything goes back.
        internal static void Swap(string fresh,string target,string old){
            old=Room(old);var moved=new List<string>();var made=new List<string>();var files=Directory.GetFiles(fresh,"*",SearchOption.AllDirectories);
            // The version comes last: an interrupted update is offered again.
            Array.Sort(files,delegate(string a,string b){bool x=a.EndsWith("Version.json"),y=b.EndsWith("Version.json");return x!=y?(x?1:-1):string.CompareOrdinal(a,b);});
            try{
                foreach(string f in files){
                    string part=f.Substring(fresh.Length+1),to=Path.Combine(target,part),keep=Path.Combine(old,part);Directory.CreateDirectory(Path.GetDirectoryName(to));
                    if(File.Exists(to)){Directory.CreateDirectory(Path.GetDirectoryName(keep));File.SetAttributes(to,FileAttributes.Normal);File.Move(to,keep);moved.Add(part);}
                    made.Add(part);File.Copy(f,to);
                }
            }catch(Exception){
                foreach(string part in made)if(File.Exists(Path.Combine(target,part)))File.Delete(Path.Combine(target,part));
                foreach(string part in moved)File.Move(Path.Combine(old,part),Path.Combine(target,part));throw;
            }
        }
        // A small server of its own on this PC that cuts the connection twice.
        static string Broken(string place){
            var data=new byte[300000];new Random(5).NextBytes(data);var server=new System.Net.Sockets.TcpListener(IPAddress.Loopback,0);server.Start();int port=((IPEndPoint)server.LocalEndpoint).Port;
            var run=new Thread(delegate(){try{for(int i=0;i<3;i++)using(var c=server.AcceptTcpClient())using(var s=c.GetStream()){
                var head=new StringBuilder();int x;while(!head.ToString().EndsWith("\r\n\r\n")&&(x=s.ReadByte())>=0)head.Append((char)x);
                var m=Regex.Match(head.ToString(),"bytes=(\\d+)-");int at=m.Success?int.Parse(m.Groups[1].Value):0,left=data.Length-at;
                var top=Encoding.ASCII.GetBytes("HTTP/1.1 "+(at>0?"206 Partial Content":"200 OK")+"\r\nContent-Length: "+left+"\r\n"+(at>0?"Content-Range: bytes "+at+"-"+(data.Length-1)+"/"+data.Length+"\r\n":"")+"Connection: close\r\n\r\n");
                s.Write(top,0,top.Length);s.Write(data,at,i<2?Math.Min(left,100000):left);
            }}catch(Exception){}}){IsBackground=true};run.Start();
            try{string file=Path.Combine(place,"laden.bin");Fetch(delegate(long at){var r=Ask("http://127.0.0.1:"+port+"/");r.Proxy=null;if(at>0)r.AddRange(at);return r;},file,data.Length,20);
                var got=File.ReadAllBytes(file);if(got.Length!=data.Length)return "Weiterladen, Größe";for(int i=0;i<got.Length;i++)if(got[i]!=data[i])return "Weiterladen, Inhalt";return null;
            }catch(Exception e){return "Weiterladen: "+e.Message;}finally{server.Stop();}
        }
        internal static string Test(string place){
            string a=Path.Combine(place,"neu"),b=Path.Combine(place,"ziel"),c=Path.Combine(place,"alt");foreach(string d in new[]{a+"\\Scripts",b})Directory.CreateDirectory(d);
            File.WriteAllText(a+"\\eins.txt","neu");File.WriteAllText(a+"\\Scripts\\zwei.txt","neu");File.WriteAllText(a+"\\Version.json","2");File.WriteAllText(b+"\\eins.txt","alt");File.WriteAllText(b+"\\Version.json","1");File.SetAttributes(b+"\\eins.txt",FileAttributes.ReadOnly);
            using(File.Open(a+"\\Version.json",FileMode.Open,FileAccess.Read,FileShare.None))try{Swap(a,b,c);return "gesperrte Datei";}catch(IOException){}
            if(File.ReadAllText(b+"\\eins.txt")!="alt"||File.Exists(b+"\\Scripts\\zwei.txt")||File.ReadAllText(b+"\\Version.json")!="1")return "Zurücknehmen";
            Swap(a,b,c);if(File.ReadAllText(b+"\\eins.txt")!="neu"||File.ReadAllText(b+"\\Version.json")!="2"||File.ReadAllText(c+"\\eins.txt")!="alt")return "Austauschen";
            using(File.Open(c+"\\eins.txt",FileMode.Open,FileAccess.Read,FileShare.None)){File.WriteAllText(a+"\\eins.txt","neuer");Swap(a,b,c);if(File.ReadAllText(b+"\\eins.txt")!="neuer"||Directory.GetDirectories(place,"alt-*").Length!=1)return "zweites Update ohne Neustart";}
            Swap(a,b,c);if(Directory.GetDirectories(place,"alt-*").Length!=0)return "Aufräumen der alten Ordner";
            string broken=Broken(place);if(broken!=null)return broken;
            return Newer("2026.12.26.2","2026.12.26.1")&&!Newer("2026.12.26.1","2026.12.26.1")&&!Newer("","1.0")&&Newer("2027.1.1.1","2026.12.31.9")?null:"Versionen";
        }
    }
}