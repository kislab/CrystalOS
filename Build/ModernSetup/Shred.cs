using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace DarkCrystal {
    // Overwrites the content before deleting. There is no way back, so only what the user has chosen himself gets here.
    static class Shredder {
        [StructLayout(LayoutKind.Sequential,Pack=4)] struct Data{public uint Attributes;public long A,B,C;public uint Volume,SizeHigh,SizeLow,Links,IndexHigh,IndexLow;}
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool GetFileInformationByHandle(SafeFileHandle file,out Data data);
        public sealed class Item{public string Path;public bool Folder;public readonly List<string> Files=new List<string>();public long Size;public string Problem;}
        static bool Inside(string path,string parent){return parent.Length>0&&(path.TrimEnd('\\')+"\\").StartsWith(parent.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);}
        // Null when the path may be destroyed, otherwise the reason why not.
        public static string Refuse(string path){
            if(path.Length<4||!Path.IsPathRooted(path)||path.StartsWith("\\\\")||string.Equals(Path.GetPathRoot(path),path,StringComparison.OrdinalIgnoreCase))return "ganze Laufwerke und Netzwerk gehen nicht";
            foreach(var s in new[]{Environment.SpecialFolder.Windows,Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.CommonApplicationData}){string f=Environment.GetFolderPath(s);if(f.Length>0&&(Inside(path,f)||Inside(f,path)))return "gehört zu Windows oder Programmen";}
            string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);var own=new List<string>{home,Path.Combine(home,"Downloads"),Path.Combine(home,"OneDrive"),Path.Combine(home,"AppData")};foreach(var s in new[]{Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.MyDocuments,Environment.SpecialFolder.MyPictures,Environment.SpecialFolder.MyMusic,Environment.SpecialFolder.MyVideos,Environment.SpecialFolder.ApplicationData,Environment.SpecialFolder.LocalApplicationData})own.Add(Environment.GetFolderPath(s));
            foreach(string f in own)if(f.Length>0&&Inside(f,path))return "ganzer Benutzerordner";return null;
        }
        public static Item Look(string path){
            var i=new Item{Path=path.Length>3?path.TrimEnd('\\'):path};i.Problem=Refuse(i.Path);if(i.Problem!=null)return i;
            try{i.Folder=Directory.Exists(i.Path);if(!i.Folder&&!File.Exists(i.Path)){i.Problem="nicht mehr da";return i;}if((File.GetAttributes(i.Path)&FileAttributes.ReparsePoint)!=0){i.Problem="nur eine Verknüpfung";return i;}
                if(i.Folder)Collect(new DirectoryInfo(i.Path),i,0);else{i.Files.Add(i.Path);i.Size=new FileInfo(i.Path).Length;}}
            catch(IOException){i.Problem="nicht lesbar";}catch(UnauthorizedAccessException){i.Problem="kein Zugriff";}return i;
        }
        static void Collect(DirectoryInfo folder,Item item,int depth){if(depth>60)throw new IOException();foreach(var e in folder.GetFileSystemInfos()){if((e.Attributes&FileAttributes.ReparsePoint)!=0)continue;var f=e as FileInfo;if(f!=null){item.Files.Add(f.FullName);item.Size+=f.Length;}else Collect((DirectoryInfo)e,item,depth+1);}}
        // One pass of random data is enough on today's disks. Returns null or the reason why the file has stayed.
        public static string Destroy(string file,Action<long> done){
            try{
                var a=File.GetAttributes(file);if((a&FileAttributes.ReparsePoint)!=0)return "nur eine Verknüpfung";if(((int)a&0x401000)!=0)return "liegt nur in der Cloud";if((a&FileAttributes.ReadOnly)!=0)File.SetAttributes(file,a&~FileAttributes.ReadOnly);
                using(var f=new FileStream(file,FileMode.Open,FileAccess.ReadWrite,FileShare.None,4096,FileOptions.WriteThrough))using(var random=new RNGCryptoServiceProvider()){
                    Data d;if(!GetFileInformationByHandle(f.SafeFileHandle,out d))return "nicht lesbar";if(d.Links>1)return "hat einen zweiten Platz auf der Platte"; // a hard link shares the content with another file
                    long size=f.Length;Fill(f,random,size,done);long whole=(size+4095)/4096*4096;if(whole>size)Fill(f,random,whole-size,null); // also the unused end of the last block
                    f.SetLength(0);f.Flush(true);
                }
                string free=Rename(file,false);var past=new DateTime(2000,1,1);File.SetCreationTime(free,past);File.SetLastWriteTime(free,past);File.Delete(free);return null;
            }catch(IOException){return "wird gerade benutzt";}catch(UnauthorizedAccessException){return "kein Zugriff";}
        }
        static void Fill(FileStream f,RNGCryptoServiceProvider random,long count,Action<long> done){var b=new byte[1<<20];while(count>0){random.GetBytes(b);int n=(int)Math.Min(b.Length,count);f.Write(b,0,n);count-=n;if(done!=null)done(n);}f.Flush(true);}
        static string Rename(string path,bool folder){string to=Path.Combine(Path.GetDirectoryName(path),Guid.NewGuid().ToString("N"));if(folder)Directory.Move(path,to);else File.Move(path,to);return to;}
        static void Fold(string folder){foreach(string d in Directory.GetDirectories(folder))if((File.GetAttributes(d)&FileAttributes.ReparsePoint)==0)Fold(d);if(Directory.GetFileSystemEntries(folder).Length==0)Directory.Delete(Rename(folder,true));}
        // Removes what worked from the list and keeps the rest with its reason.
        public static void Run(Item item,Action<long> done){
            string first=null;var left=new List<string>();foreach(string f in item.Files){string p=Destroy(f,done);if(p!=null){left.Add(f);first=first??p;}}
            item.Files.Clear();item.Files.AddRange(left);if(left.Count==0&&item.Folder)try{Fold(item.Path);if(Directory.Exists(item.Path))first="nicht leer, der Rest bleibt";}catch(IOException){first="Ordner wird benutzt";}catch(UnauthorizedAccessException){first="kein Zugriff";}
            item.Problem=first;
        }
        public static string Test(string folder){
            Directory.CreateDirectory(folder+"\\Ordner\\tief");string one=folder+"\\eins.txt",two=folder+"\\Ordner\\tief\\zwei.bin",stay=folder+"\\bleibt.txt",used=folder+"\\offen.txt",twin=folder+"\\doppelt.txt";
            File.WriteAllText(one,"geheim");File.SetAttributes(one,FileAttributes.ReadOnly);File.WriteAllBytes(two,new byte[3000001]);File.WriteAllText(folder+"\\Ordner\\leer.txt","");File.WriteAllText(stay,"bleibt");File.WriteAllText(used,"offen");File.WriteAllText(twin,"doppelt");bool linked=CreateHardLink(folder+"\\zweiter.txt",twin,IntPtr.Zero);
            // What is in the file at the moment of deletion must no longer be the old content.
            string probe=folder+"\\probe.bin";File.WriteAllBytes(probe,new byte[100000]);bool wiped;using(var f=new FileStream(probe,FileMode.Open,FileAccess.ReadWrite))using(var r=new RNGCryptoServiceProvider()){Fill(f,r,100000,null);f.Position=0;int zero=0;for(int i=0;i<100000;i++)if(f.ReadByte()==0)zero++;wiped=f.Length==100000&&zero<1000;}
            long bytes=0;var a=Look(one);var b=Look(folder+"\\Ordner");bool look=a.Problem==null&&a.Size==6&&b.Files.Count==2&&b.Size==3000001;Run(a,delegate(long n){bytes+=n;});Run(b,delegate(long n){bytes+=n;});bool gone=a.Problem==null&&b.Problem==null&&!File.Exists(one)&&!Directory.Exists(folder+"\\Ordner")&&bytes==3000007;
            string locked;using(File.Open(used,FileMode.Open,FileAccess.Read,FileShare.Read))locked=Destroy(used,null);bool keeps=locked!=null&&File.ReadAllText(used)=="offen"&&(!linked||Destroy(twin,null)!=null&&File.ReadAllText(folder+"\\zweiter.txt")=="doppelt")&&File.ReadAllText(stay)=="bleibt"&&Directory.GetFiles(folder).Length==(linked?5:4);
            string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),win=Environment.GetFolderPath(Environment.SpecialFolder.Windows);bool safe=Refuse("C:\\")!=null&&Refuse(home)!=null&&Refuse(Path.GetDirectoryName(home))!=null&&Refuse(win)!=null&&Refuse(win+"\\notepad.exe")!=null&&Refuse(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments))!=null&&Refuse("\\\\server\\a")!=null&&Refuse(home+"\\Downloads\\a.txt")==null;
            return (wiped?"":"überschreiben ")+(look?"":"lesen ")+(gone?"":"löschen "+a.Problem+"/"+b.Problem+" ")+(keeps?"":"behalten ")+(safe?"":"Schutz ");
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool CreateHardLink(string name,string old,IntPtr security);
    }

    sealed class ShredWindow : ListForm {
        readonly List<Shredder.Item> items=new List<Shredder.Item>();readonly bool sample;bool busy=false,finished=false;long all=0,did=0;
        public ShredWindow(string[] paths):this(paths,false){}
        public ShredWindow(string[] paths,bool sample):base("Dateien sicher löschen"){
            this.sample=sample;AllowDrop=true;DragEnter+=delegate(object s,DragEventArgs e){e.Effect=!busy&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Link:DragDropEffects.None;};DragDrop+=delegate(object s,DragEventArgs e){Add(e.Data.GetData(DataFormats.FileDrop) as string[]);};
            FormClosing+=delegate(object s,FormClosingEventArgs e){if(busy&&e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
            if(sample){items.Add(new Shredder.Item{Path="C:\\Users\\Name\\Downloads\\Kontoauszug.pdf",Size=812000});items.Add(new Shredder.Item{Path="C:\\Users\\Name\\Desktop\\Alte Steuer",Folder=true,Size=48L<<20});items[0].Files.Add("x");for(int i=0;i<37;i++)items[1].Files.Add("x");items.Add(new Shredder.Item{Path="C:\\Windows",Problem="gehört zu Windows oder Programmen"});}
            else if(paths!=null)Shown+=delegate{Add(paths);};
        }
        void Add(string[] paths){
            if(paths==null||busy||sample)return;busy=true;finished=false;all=0;Invalidate();
            ThreadPool.QueueUserWorkItem(delegate{var found=new List<Shredder.Item>();foreach(string p in paths)found.Add(Shredder.Look(p));Back(delegate{foreach(var i in found)if(!items.Exists(delegate(Shredder.Item x){return string.Equals(x.Path,i.Path,StringComparison.OrdinalIgnoreCase);}))items.Add(i);busy=false;});});
        }
        void Back(Action work){try{BeginInvoke(new Action(delegate{work();Invalidate();}));}catch(InvalidOperationException){}}
        List<Shredder.Item> Ready(){return items.FindAll(delegate(Shredder.Item i){return i.Problem==null;});}
        protected override int Count{get{return items.Count;}}protected override bool Busy{get{return busy;}}
        protected override string Centre{get{if(busy)return all>0?Math.Min(100,Interlocked.Read(ref did)*100/all)+" %":"Suche";long n=0;foreach(var i in Ready())n+=i.Size;return items.Count==0?finished?"Weg":"Leer":Freshen.Plain(n);}}
        protected override string Heading{get{return items.Count==0?"Dateien oder Ordner hierher ziehen":finished?"Das ist geblieben":"Wird endgültig gelöscht";}}
        protected override string Info{get{return busy&&all>0?"Der Inhalt wird überschrieben. Bitte nicht ausschalten.":finished&&items.Count==0?"Überschrieben und gelöscht. Kopien in Sicherungen oder in der Cloud gibt es möglicherweise noch.":"Überschreibt den Inhalt einmal mit Zufallsdaten und löscht dann ohne Papierkorb. Auf SSDs und USB-Sticks können trotzdem Reste bleiben, dort hilft nur Verschlüsselung ganz sicher.";}}
        protected override void DrawRow(Graphics g,int i,RectangleF r,bool lit){
            var x=items[i];Mark(g,r,x.Problem==null);string name=System.IO.Path.GetFileName(x.Path);Look.Text(g,name.Length==0?x.Path:name,"Segoe UI",15.5f,lit?Look.Light:x.Problem==null?Look.Ink:Look.Quiet,new RectangleF(410,r.Y,250,r.Height),StringAlignment.Near,false);
            Look.Text(g,x.Problem??(x.Folder?x.Files.Count+(x.Files.Count==1?" Datei, ":" Dateien, "):"")+Freshen.Plain(x.Size),"Segoe UI",13,x.Problem!=null?Look.Danger:Look.Quiet,new RectangleF(664,r.Y,260,r.Height),StringAlignment.Far,false);
        }
        protected override void Pick(int i,MouseButtons b){if(!busy&&!sample)items.RemoveAt(i);First=Math.Max(0,Math.Min(First,items.Count-Rows));}
        protected override string Word(int i){return busy?"":i==0?"Dateien wählen …":Ready().Count>0?"Endgültig löschen":"";}
        protected override void Act(int i){
            if(sample||busy)return;if(i==0){using(var d=new OpenFileDialog{Title="Dateien endgültig löschen",Multiselect=true,DereferenceLinks=false})if(d.ShowDialog(this)==DialogResult.OK)Add(d.FileNames);return;}
            var list=Ready();int n=0;long size=0;foreach(var x in list){n+=x.Files.Count;size+=x.Size;}
            if(new Note("Sicher?",n==1?"Eine Datei endgültig löschen?":n+" Dateien endgültig löschen?",new List<string>{Freshen.Plain(size)+" werden überschrieben und gelöscht.","Das lässt sich nicht rückgängig machen."},"Löschen",null,true).ShowDialog(this)!=DialogResult.OK)return;
            busy=true;all=Math.Max(1,size);did=0;Invalidate();
            ThreadPool.QueueUserWorkItem(delegate{foreach(var x in list)try{Shredder.Run(x,delegate(long b){Interlocked.Add(ref did,b);});}catch(Exception ex){x.Problem="Fehler, nicht gelöscht";Note.Log("Sicher löschen: "+ex);}Back(delegate{items.RemoveAll(delegate(Shredder.Item x){return x.Problem==null&&list.Contains(x);});busy=false;finished=true;First=0;});});
        }
    }
}
