using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DarkCrystal {
    // Installed programs, their own uninstallers, and what these leave behind. Only things that carry exactly
    // the name of the program are proposed; nothing is removed without a question.
    sealed class Installed {
        public string Name,Publisher,Command,Place,Key;public bool User,Old;public long Size;
        const string List="SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall";
        RegistryKey Open(){using(var hive=RegistryKey.OpenBaseKey(User?RegistryHive.CurrentUser:RegistryHive.LocalMachine,Old?RegistryView.Registry32:RegistryView.Registry64))return hive.OpenSubKey(List+"\\"+Key);}
        public bool Gone{get{using(var k=Open())return k==null;}}
        public static List<Installed> Read(){
            var all=new List<Installed>();
            for(int part=0;part<3;part++)using(var hive=RegistryKey.OpenBaseKey(part==2?RegistryHive.CurrentUser:RegistryHive.LocalMachine,part==1?RegistryView.Registry32:RegistryView.Registry64))using(var root=hive.OpenSubKey(List))if(root!=null)foreach(string key in root.GetSubKeyNames())using(var k=root.OpenSubKey(key)){
                if(k==null)continue;string name=Convert.ToString(k.GetValue("DisplayName")).Trim(),command=Convert.ToString(k.GetValue("UninstallString")).Trim();object system=k.GetValue("SystemComponent"),size=k.GetValue("EstimatedSize"),fix=k.GetValue("NoRemove");
                if(name.Length==0||command.Length==0||system is int&&(int)system==1||fix is int&&(int)fix==1||k.GetValue("ParentKeyName")!=null||all.Exists(delegate(Installed i){return i.Name==name&&i.Command==command;}))continue;
                all.Add(new Installed{Name=name,Publisher=Convert.ToString(k.GetValue("Publisher")).Trim(),Command=command,Place=Convert.ToString(k.GetValue("InstallLocation")).Trim().Trim('"').TrimEnd('\\'),Key=key,User=part==2,Old=part==1,Size=size is int?(long)(uint)(int)size*1024:0});
            }
            all.Sort(delegate(Installed a,Installed b){return string.Compare(a.Name,b.Name,StringComparison.CurrentCultureIgnoreCase);});return all;
        }
        // Program and arguments of an uninstall command; Windows Installer entries often say "change" instead of "remove".
        public static string[] Split(string command){
            command=Environment.ExpandEnvironmentVariables(command);string file,rest;
            if(command.StartsWith("\"")){int e=command.IndexOf('"',1);if(e<0)return null;file=command.Substring(1,e-1);rest=command.Substring(e+1).Trim();}
            else{var m=Regex.Match(command,@"^(.+?\.(exe|cmd|bat))(\s+(.*))?$",RegexOptions.IgnoreCase);if(!m.Success)m=Regex.Match(command,@"^(msiexec)()(\s+(.*))?$",RegexOptions.IgnoreCase);if(!m.Success)return null;file=m.Groups[1].Value;rest=m.Groups[4].Value.Trim();}
            if(Regex.IsMatch(Path.GetFileName(file),@"^msiexec(\.exe)?$",RegexOptions.IgnoreCase)){file=Path.Combine(Environment.SystemDirectory,"msiexec.exe");rest=Regex.Replace(rest,@"(^|\s)/I\s*(?=\{)","$1/X",RegexOptions.IgnoreCase);}
            return new[]{file,rest};
        }
        public void Start(){var c=Split(Command);if(c==null)throw new InvalidOperationException("Dieser Eintrag enthält keinen gültigen Befehl.");Remember();own=Own(c);using(var p=Process.Start(new ProcessStartInfo(c[0],c[1]){UseShellExecute=true}))if(p!=null&&c[0].EndsWith("msiexec.exe",StringComparison.OrdinalIgnoreCase))installer=p.Id;}
        // Many uninstallers take the program off the list first and delete its files afterwards, often as a copy with a name of its own.
        readonly HashSet<int> before=new HashSet<int>();int installer=-1;string own=""; // 0 would be the idle process
        public void Remember(){before.Clear();foreach(var p in Process.GetProcesses())using(p)before.Add(p.Id);installer=-1;}
        // The program named in the entry itself, unless it is only asked to pass the wish on, as Steam does for games.
        public static string Own(string[] command){string name=Path.GetFileNameWithoutExtension(command[0]);return command[1].Contains("://")||string.Equals(name,"msiexec",StringComparison.OrdinalIgnoreCase)?"":name;}
        public static bool Uninstaller(string process){return Regex.IsMatch(process,@"unin|unst|^_iu|^un$|^un_|^au_|\.tmp$",RegexOptions.IgnoreCase);}
        public bool Working{get{bool found=false;foreach(var p in Process.GetProcesses())using(p)try{if(p.Id==installer||!before.Contains(p.Id)&&(Uninstaller(p.ProcessName)||own.Length>0&&string.Equals(p.ProcessName,own,StringComparison.OrdinalIgnoreCase)))found=true;}catch(InvalidOperationException){}return found;}}

        public sealed class Rest{public string Path,Label;public RegistryKey Root;public string Sub,Full;public bool Machine,Remove=true;public long Size;public bool Key{get{return Sub!=null;}}}
        // "Name 2.4 (64-bit)" becomes "Name". Folders are never named after the version.
        public static string Plain(string name){string s=Regex.Replace(name,@"\s*\([^)]*\)","");s=Regex.Replace(s,@"\s+(v(ersion)?\s*)?\d+(\.\d+)+.*$","",RegexOptions.IgnoreCase);return s.Trim(' ','-');}
        static readonly HashSet<string> common=new HashSet<string>("microsoft|windows|common files|google|adobe|intel|nvidia|nvidia corporation|amd|games|spiele|programs|programme|program files|apps|tools|temp|packages|classes|policies|wow6432node|clients|desktop|downloads|documents|dokumente|data|update|setup|driver|drivers|mozilla|oracle|java|java soft|javasoft|python|dotnet|steam library|steamlibrary|crystalos|crystal os|windhawk|system|software|users|benutzer|public|default".Split('|'),StringComparer.OrdinalIgnoreCase);
        public static bool Safe(string name){return name.Length>=4&&name.Length<=80&&!common.Contains(name)&&Regex.IsMatch(name,@"^[\p{L}\d][\p{L}\d .,+&'_\-!]*[\p{L}\d+!]$");}
        static bool Inside(string path,string parent){return path.Length>0&&parent.Length>0&&(path.TrimEnd('\\')+"\\").StartsWith(parent.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);}
        static bool Link(string folder){return (File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0;}
        static long Weigh(string folder,int depth){long n=0;if(depth>24)return 0;try{foreach(var e in new DirectoryInfo(folder).GetFileSystemInfos()){if((e.Attributes&FileAttributes.ReparsePoint)!=0)continue;var f=e as FileInfo;n+=f!=null?f.Length:Weigh(e.FullName,depth+1);}}catch(IOException){}catch(UnauthorizedAccessException){}return n;}
        // "others" are the programs that are still installed. A folder or key that could belong to one of them is left alone.
        public static List<Rest> Find(Installed gone,List<Installed> others,string[] roots,string[] menus,List<Rest> softwareRoots){
            var list=new List<Rest>();string name=Plain(gone.Name);
            bool safe=Safe(name)&&!others.Exists(delegate(Installed o){return string.Equals(Plain(o.Name),name,StringComparison.OrdinalIgnoreCase)||o.Publisher.StartsWith(name,StringComparison.OrdinalIgnoreCase);});if(!safe)return list;
            var folders=new List<string>();foreach(string r in roots)if(r.Length>3)folders.Add(Path.Combine(r,name));
            if(gone.Place.Length>3&&string.Equals(Path.GetFileName(gone.Place),name,StringComparison.OrdinalIgnoreCase)&&Path.IsPathRooted(gone.Place))folders.Add(gone.Place);
            foreach(string f in folders){
                if(!Directory.Exists(f)||Link(f)||list.Exists(delegate(Rest r){return string.Equals(r.Path,f,StringComparison.OrdinalIgnoreCase);})||others.Exists(delegate(Installed o){return Inside(o.Place,f)||Inside(f,o.Place);}))continue;
                list.Add(new Rest{Path=f,Label=f,Size=Weigh(f,0)});
            }
            foreach(string m in menus){string file=Path.Combine(m,name+".lnk"),folder=Path.Combine(m,name);if(File.Exists(file)&&!File.Exists(Target(file)))list.Add(new Rest{Path=file,Label=file});if(Directory.Exists(folder)&&!Link(folder)&&Dead(folder))list.Add(new Rest{Path=folder,Label=folder});}
            foreach(var s in softwareRoots)using(var k=s.Root.OpenSubKey(s.Sub+"\\"+name))if(k!=null)list.Add(new Rest{Root=s.Root,Sub=s.Sub+"\\"+name,Full=s.Full+"\\"+name,Machine=s.Machine,Label="Registrierung: "+s.Full+"\\"+name});
            return list;
        }
        static string Target(string link){try{object shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")),l=shell.GetType().InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{link});string t=Convert.ToString(l.GetType().InvokeMember("TargetPath",System.Reflection.BindingFlags.GetProperty,null,l,null));return t.Length>0?t:link;}catch(Exception){return link;}}
        // A folder of the start menu counts only when each of its links leads nowhere.
        static bool Dead(string folder){try{var files=Directory.GetFiles(folder,"*",SearchOption.AllDirectories);foreach(string f in files)if(!f.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)||File.Exists(Target(f))||Directory.Exists(Target(f)))return false;return true;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}}
        public static List<Rest> Find(Installed gone){
            Func<Environment.SpecialFolder,string> f=Environment.GetFolderPath;string local=f(Environment.SpecialFolder.LocalApplicationData);
            var user=RegistryKey.OpenBaseKey(RegistryHive.CurrentUser,RegistryView.Registry64);var pc=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64);
            return Find(gone,Read(),new[]{f(Environment.SpecialFolder.ProgramFiles),f(Environment.SpecialFolder.ProgramFilesX86),f(Environment.SpecialFolder.CommonApplicationData),f(Environment.SpecialFolder.ApplicationData),local,local.Length>0?Path.Combine(local,"Programs"):""},new[]{f(Environment.SpecialFolder.Programs),f(Environment.SpecialFolder.CommonPrograms),f(Environment.SpecialFolder.DesktopDirectory),f(Environment.SpecialFolder.CommonDesktopDirectory)},
                new List<Rest>{new Rest{Root=user,Sub="Software",Full="HKCU\\Software"},new Rest{Root=pc,Sub="SOFTWARE",Full="HKLM\\SOFTWARE",Machine=true},new Rest{Root=pc,Sub="SOFTWARE\\WOW6432Node",Full="HKLM\\SOFTWARE\\WOW6432Node",Machine=true}});
        }
        static int Reg(string arguments,bool admin){using(var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"reg.exe"),arguments){UseShellExecute=admin,Verb=admin?"runas":"",CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden})){p.WaitForExit();return p.ExitCode;}}
        // Files go to the recycle bin, registry keys are saved as a file first. A key that cannot be saved stays.
        public static int Remove(IntPtr window,List<Rest> list,string backup){
            int failed=0;var files=new List<Twin>();foreach(var r in list)if(r.Remove&&!r.Key)files.Add(new Twin{Path=r.Path});if(files.Count>0){Twin.Bin(window,files);foreach(var f in files)if(File.Exists(f.Path)||Directory.Exists(f.Path))failed++;}
            foreach(var r in list){if(!r.Remove||!r.Key)continue;
                try{Directory.CreateDirectory(backup);string file=Path.Combine(backup,DateTime.Now.ToString("yyyy-MM-dd HHmmss ")+Regex.Replace(r.Full,@"[\\/:*?""<>|]","-")+".reg");if(Reg("export \""+r.Full+"\" \""+file+"\" /y /reg:64",false)!=0||!File.Exists(file)){failed++;continue;}
                    if(r.Machine){if(Reg("delete \""+r.Full+"\" /f /reg:64",true)!=0)failed++;}else r.Root.DeleteSubKeyTree(r.Sub,false);
                }catch(System.ComponentModel.Win32Exception){failed++;}catch(IOException){failed++;}catch(UnauthorizedAccessException){failed++;}catch(System.Security.SecurityException){failed++;}
            }
            return failed;
        }
        public static string Backup{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CrystalOS\\Sicherung");}}

        public static bool Test(string folder){
            string key="Software\\CrystalOS-Test-"+Guid.NewGuid().ToString("N");
            try{using(var root=Registry.CurrentUser.CreateSubKey(key)){
                var a=Split("\"C:\\Program Files\\Ding\\weg.exe\" /S");var b=Split("MsiExec.exe /I{12345678-0000-0000-0000-000000000000}");var c=Split("C:\\Program Files\\Ding\\unins000.exe /SILENT");bool split=a[0].EndsWith("weg.exe")&&a[1]=="/S"&&b[1].StartsWith("/X{")&&c[0]=="C:\\Program Files\\Ding\\unins000.exe"&&c[1]=="/SILENT"&&Split("nur Text")==null;
                bool names=Plain("Musikspieler 2.4.1 (64-bit)")=="Musikspieler"&&Plain("7-Zip 24.09 (x64)")=="7-Zip"&&!Safe("Microsoft")&&!Safe("Spiele")&&!Safe("..\\x")&&!Safe("abc")&&Safe("Musikspieler");
                string one=folder+"\\eins",two=folder+"\\zwei",menu=folder+"\\menu";foreach(string d in new[]{one+"\\Musikspieler",two+"\\Musikspieler Extra",two+"\\Firma",menu})Directory.CreateDirectory(d);File.WriteAllText(one+"\\Musikspieler\\rest.dat","12345");
                using(root.CreateSubKey("Musikspieler\\Fenster"))using(root.CreateSubKey("Firma")){}
                var software=new List<Rest>{new Rest{Root=Registry.CurrentUser,Sub=key,Full="HKCU\\"+key}};var gone=new Installed{Name="Musikspieler 2.4.1",Publisher="Firma",Place=two+"\\Firma"};var others=new List<Installed>{new Installed{Name="Anderes",Publisher="Firma",Place=two+"\\Firma\\Anderes"}};
                var found=Find(gone,others,new[]{one,two},new[]{menu},software);bool find=found.Count==2&&found[0].Path==one+"\\Musikspieler"&&found[0].Size==5&&found[1].Key;
                others.Add(new Installed{Name="Musikspieler 3.0",Publisher="",Place=""});bool still=Find(gone,others,new[]{one,two},new[]{menu},software).Count==0;others.RemoveAt(1);others.Add(new Installed{Name="Zusatz",Publisher="",Place=one+"\\Musikspieler\\Zusatz"});bool shared=Find(gone,others,new[]{one,two},new[]{menu},software).Count==1;
                found[0].Remove=false;bool removed=Remove(IntPtr.Zero,found,folder+"\\sicher")==0&&Directory.Exists(one+"\\Musikspieler")&&Directory.GetFiles(folder+"\\sicher","*.reg").Length==1;using(var k=root.OpenSubKey("Musikspieler"))using(var f=root.OpenSubKey("Firma"))removed&=k==null&&f!=null;
                return split&&names&&find&&still&&shared&&removed;
            }}finally{Registry.CurrentUser.DeleteSubKeyTree(key,false);}
        }
    }

    sealed class UninstallWindow : ListForm {
        enum Step{Choose,Wait,Search,Result,Done}
        Step step=Step.Choose;List<Installed> all=new List<Installed>(),shown=new List<Installed>();List<Installed.Rest> rests=new List<Installed.Rest>();Installed now;string filter="",text=null;readonly bool sample;readonly System.Windows.Forms.Timer watch=new System.Windows.Forms.Timer{Interval=1000};
        public UninstallWindow(int sample):base("Programme deinstallieren"){
            this.sample=sample>=0;if(sample>=0){foreach(string s in "Bildbearbeitung|Beispiel GmbH|620,Fotoalbum 3.1|Beispiel GmbH|214,Musikspieler|Klangwerk|96,Rennspiel|Studio Nord|48200,Texteditor 8.6|Offene Software|18,Videoschnitt|Klangwerk|1480".Split(',')){var p=s.Split('|');all.Add(new Installed{Name=p[0],Publisher=p[1],Size=long.Parse(p[2])<<20});}}else all=Installed.Read();
            if(sample==1){now=all[2];step=Step.Result;rests.Add(new Installed.Rest{Label="C:\\Program Files\\Musikspieler",Path="x",Size=31L<<20});rests.Add(new Installed.Rest{Label="C:\\Users\\Name\\AppData\\Local\\Musikspieler",Path="x",Size=212L<<20});rests.Add(new Installed.Rest{Label="Registrierung: HKCU\\Software\\Musikspieler",Sub="x"});}
            Filter();watch.Tick+=delegate{if(step!=Step.Wait||!now.Gone||now.Working)return;step=Step.Search;Invalidate();ThreadPool.QueueUserWorkItem(delegate{
                List<Installed.Rest> found=null;string error=null;Thread.Sleep(1500);try{found=Installed.Find(now);}catch(Exception ex){error=ex.Message;Note.Log("Reste: "+ex);}
                try{BeginInvoke(new Action(delegate{rests=found??new List<Installed.Rest>();text=error==null?null:"Die Suche nach Resten ist fehlgeschlagen: "+error;step=rests.Count>0?Step.Result:Step.Done;First=0;Invalidate();}));}catch(InvalidOperationException){}
            });};watch.Start();FormClosed+=delegate{watch.Dispose();};
        }
        void Filter(){shown=all.FindAll(delegate(Installed i){return i.Name.IndexOf(filter,StringComparison.CurrentCultureIgnoreCase)>=0;});First=0;Invalidate();}
        protected override void OnKeyPress(KeyPressEventArgs e){if(step!=Step.Choose||sample)return;if(e.KeyChar=='\b'){if(filter.Length>0)filter=filter.Substring(0,filter.Length-1);}else if(!char.IsControl(e.KeyChar)&&filter.Length<40)filter+=e.KeyChar;Filter();}
        protected override int Count{get{return step==Step.Choose?shown.Count:step==Step.Result?rests.Count:0;}}protected override bool Busy{get{return step==Step.Wait||step==Step.Search;}}
        protected override string Centre{get{return step==Step.Choose?all.Count.ToString():step==Step.Wait?"Läuft":step==Step.Search?"Suche":step==Step.Result?Freshen.Plain(Sum()):"Sauber";}}
        protected override string Heading{get{return step==Step.Choose?filter.Length>0?"Gefiltert nach: "+filter:"Installierte Programme":step==Step.Result?"Reste von "+Installed.Plain(now.Name):now.Name;}}
        long Sum(){long n=0;foreach(var r in rests)if(r.Remove)n+=r.Size;return n;}
        protected override string Info{get{
            if(text!=null)return text;if(step==Step.Choose)return "Wähle ein Programm. Tippen filtert die Liste. Nach dem Deinstallieren sucht Crystal OS nach Überbleibseln.";if(step==Step.Wait)return "Das Deinstallationsprogramm von "+Installed.Plain(now.Name)+" ist geöffnet. Führe es zu Ende, danach geht es hier von selbst weiter.";
            if(step==Step.Search)return "Überbleibsel werden gesucht.";if(step==Step.Done)return "Das Programm ist entfernt, es sind keine Reste zu finden.";return "Diese Reste tragen genau den Namen des Programms. Sie können Spielstände oder Einstellungen enthalten, ein Klick behält sie. Dateien kommen in den Papierkorb, Einträge der Registrierung werden vorher gesichert.";}}
        protected override void DrawRow(Graphics g,int i,RectangleF r,bool lit){
            if(step==Step.Choose){var p=shown[i];Mark(g,r,lit);Look.Text(g,p.Name,"Segoe UI",15.5f,lit?Look.Light:Look.Ink,new RectangleF(410,r.Y,290,r.Height),StringAlignment.Near,false);Look.Text(g,p.Publisher,"Segoe UI",13,Look.Quiet,new RectangleF(706,r.Y,136,r.Height),StringAlignment.Near,false);Look.Text(g,p.Size>0?Freshen.Plain(p.Size):"","Segoe UI",13,Look.Quiet,new RectangleF(842,r.Y,82,r.Height),StringAlignment.Far,false);return;}
            var x=rests[i];Mark(g,r,x.Remove);Look.Text(g,x.Label,"Segoe UI",14,lit?Look.Light:x.Remove?Look.Ink:Look.Quiet,new RectangleF(410,r.Y,430,r.Height),StringAlignment.Near,false);Look.Text(g,!x.Remove?"bleibt":x.Size>0?Freshen.Plain(x.Size):"entfernen","Segoe UI",13,Look.Quiet,new RectangleF(842,r.Y,82,r.Height),StringAlignment.Far,false);
        }
        protected override void Pick(int i,MouseButtons button){
            if(sample)return;if(step==Step.Result){var r=rests[i];if(button==MouseButtons.Right&&!r.Key)Process.Start(new ProcessStartInfo("explorer.exe","/select,\""+r.Path+"\""){UseShellExecute=false});else r.Remove=!r.Remove;return;}
            now=shown[i];text=null;if(new Note("Weg?",Installed.Plain(now.Name)+" deinstallieren?",new List<string>{"Es öffnet sich das Deinstallationsprogramm des Herstellers.","Danach zeigt dir Crystal OS, was übrig geblieben ist."},"Deinstallieren",null,false).ShowDialog(this)!=DialogResult.OK)return;
            try{now.Start();step=Step.Wait;First=0;}catch(System.ComponentModel.Win32Exception ex){text=ex.Message;}catch(InvalidOperationException ex){text=ex.Message;}
        }
        protected override string Word(int i){if(step==Step.Choose)return i==0?"Store-Apps in Windows":"";if(step==Step.Result&&i==0)return rests.Exists(delegate(Installed.Rest r){return r.Remove;})?"Reste entfernen":"";return i==1&&step!=Step.Search?"Zur Liste":"";}
        protected override void Act(int i){
            if(sample)return;if(step==Step.Choose){Process.Start(new ProcessStartInfo("ms-settings:appsfeatures"){UseShellExecute=true});return;}
            if(i==1){text=null;step=Step.Choose;all=Installed.Read();Filter();return;}
            int n=rests.FindAll(delegate(Installed.Rest r){return r.Remove;}).Count;if(new Note(n.ToString(),n==1?"Diesen Rest entfernen?":"Diese Reste entfernen?",new List<string>{"Dateien, auch Spielstände, kommen in den Papierkorb.","Einträge der Registrierung liegen danach als Datei in","%LOCALAPPDATA%\\CrystalOS\\Sicherung"},"Entfernen",null,false).ShowDialog(this)!=DialogResult.OK)return;
            Cursor=Cursors.WaitCursor;int failed=Installed.Remove(Handle,rests,Installed.Backup);Cursor=Cursors.Default;step=Step.Done;First=0;text=failed==0?"Fertig. Die Reste sind entfernt.":failed==1?"Ein Rest ließ sich nicht entfernen, vielleicht wird er noch benutzt.":failed+" Reste ließen sich nicht entfernen, vielleicht werden sie noch benutzt.";
        }
    }
}
