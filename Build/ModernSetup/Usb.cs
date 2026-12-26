using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace DarkCrystal {
    // Tells when writing to a USB drive has ended; a click ejects it properly. Says "can be unplugged" only after Windows has released it.
    sealed class UsbSign : Overlay {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr security,uint mode,uint flags,IntPtr template);
        [DllImport("kernel32.dll",SetLastError=true)] static extern bool DeviceIoControl(SafeFileHandle file,uint code,byte[] input,int inputSize,byte[] output,int outputSize,out int got,IntPtr overlapped);
        [DllImport("kernel32.dll")] static extern uint GetLogicalDrives();
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr SetupDiGetClassDevs(ref Guid kind,string filter,IntPtr window,uint flags);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr list);
        [DllImport("setupapi.dll",SetLastError=true)] static extern bool SetupDiEnumDeviceInterfaces(IntPtr list,IntPtr device,ref Guid kind,uint index,ref Face face);
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr list,ref Face face,IntPtr detail,uint size,out uint needed,ref Info info);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_Parent(out uint parent,uint device,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern int CM_Get_Device_ID(uint device,StringBuilder id,int size,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern int CM_Locate_DevNode(out uint device,string id,uint flags);
        [DllImport("cfgmgr32.dll")] static extern int CM_Get_DevNode_Status(out uint status,out uint problem,uint device,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,EntryPoint="CM_Request_Device_EjectW")] static extern int CM_Request_Device_Eject(uint device,out int veto,StringBuilder name,int size,uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,EntryPoint="CM_Get_DevNode_PropertyW")] static extern int CM_Get_DevNode_Property(uint device,ref Key key,out uint type,byte[] data,ref uint size,uint flags);
        [StructLayout(LayoutKind.Sequential)] struct Face{public int Size;public Guid Kind;public int Flags;public IntPtr Reserved;}
        [StructLayout(LayoutKind.Sequential)] struct Info{public int Size;public Guid Kind;public uint Device;public IntPtr Reserved;}
        [StructLayout(LayoutKind.Sequential)] struct Key{public Guid Kind;public uint Id;}
        static readonly Guid diskFace=new Guid("53F56307-B6BF-11D0-94F2-00A0C91EFB8B"),inside=new Guid("00000000-0000-0000-FFFF-FFFFFFFFFFFF");

        // Many small writes of Windows itself do not count; the pause tells that nothing more follows.
        public sealed class Judge{
            long start=-1,last=-1;DateTime moved;public const long Enough=1<<20;
            public bool Writing(DateTime now){return last>start&&(now-moved).TotalSeconds<3;}
            public bool Ask(long written,int queue,DateTime now){
                if(last<0||written<last){start=last=written;moved=now;return false;}if(written>last||queue>0){if(written>last&&last==start)moved=now;if(written>last||last>start)moved=now;last=written;return false;}
                if(last==start||(now-moved).TotalSeconds<4)return false;bool much=last-start>=Enough;start=last;return much;
            }
        }
        sealed class Stick{public string Drive,Name,Id;public readonly Judge Judge=new Judge();}
        sealed class Gone{public string Id,Name;public bool Writing;public int Tries;}
        sealed class Word{public string Text,Id,Name;public bool Bad;}
        readonly Dictionary<string,Stick> sticks=new Dictionary<string,Stick>();readonly List<Gone> gone=new List<Gone>();readonly Queue<Word> news=new Queue<Word>();
        uint mask=0;int busy=0;Word shown=null;readonly Stopwatch since=new Stopwatch();
        public UsbSign(){Text="CrystalOS USB";IntPtr force=Handle;}
        protected override CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle&=~0x20;return p;}} // unlike the other signs this one takes clicks

        static SafeFileHandle Open(string path){return CreateFile(path,0,3,IntPtr.Zero,3,0,IntPtr.Zero);}
        static int Number(string path){using(var h=Open(path)){var b=new byte[12];int n;return !h.IsInvalid&&DeviceIoControl(h,0x2D1080,null,0,b,12,out n,IntPtr.Zero)&&BitConverter.ToInt32(b,0)==7?BitConverter.ToInt32(b,4):-1;}}
        static int Bus(string path){using(var h=Open(path)){var b=new byte[1024];int n;return !h.IsInvalid&&DeviceIoControl(h,0x2D1400,new byte[12],12,b,b.Length,out n,IntPtr.Zero)&&n>=32?BitConverter.ToInt32(b,28):-1;}}
        public static bool Written(string drive,out long bytes,out int queue){bytes=0;queue=0;using(var h=Open("\\\\.\\"+drive)){var b=new byte[88];int n;if(h.IsInvalid||!DeviceIoControl(h,0x70020,null,0,b,88,out n,IntPtr.Zero)||n<56)return false;bytes=BitConverter.ToInt64(b,8);queue=BitConverter.ToInt32(b,48);return true;}}
        // The device in the USB socket that carries this drive. Built-in card readers are left out.
        public static string Device(string drive){
            if(Bus("\\\\.\\"+drive)!=7)return null;int number=Number("\\\\.\\"+drive);if(number<0)return null;Guid kind=diskFace;IntPtr list=SetupDiGetClassDevs(ref kind,null,IntPtr.Zero,0x12);if(list==new IntPtr(-1))return null;
            try{
                var face=new Face();face.Size=Marshal.SizeOf(typeof(Face));
                for(uint i=0;SetupDiEnumDeviceInterfaces(list,IntPtr.Zero,ref kind,i,ref face);i++){
                    var info=new Info();info.Size=Marshal.SizeOf(typeof(Info));uint need;IntPtr m=Marshal.AllocHGlobal(2048);
                    try{Marshal.WriteInt32(m,8);if(!SetupDiGetDeviceInterfaceDetail(list,ref face,m,2048,out need,ref info)||Number(Marshal.PtrToStringUni(IntPtr.Add(m,4)))!=number)continue;}finally{Marshal.FreeHGlobal(m);}
                    uint parent;if(CM_Get_Parent(out parent,info.Device,0)!=0)return null;var key=new Key{Kind=new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"),Id=2};var data=new byte[16];uint size=16,type;if(CM_Get_DevNode_Property(info.Device,ref key,out type,data,ref size,0)==0&&new Guid(data)==inside)return null;
                    var id=new StringBuilder(512);return CM_Get_Device_ID(parent,id,512,0)==0&&id.ToString().StartsWith("USB",StringComparison.OrdinalIgnoreCase)?id.ToString():null;
                }
            }finally{SetupDiDestroyDeviceInfoList(list);}
            return null;
        }
        static string NameOf(string drive){try{string l=new DriveInfo(drive).VolumeLabel.Trim();return l.Length==0?"USB-Laufwerk "+drive:l+" ("+drive+")";}catch(IOException){}catch(UnauthorizedAccessException){}return "USB-Laufwerk "+drive;}
        void Say(string text,bool bad,string id,string name){lock(news)news.Enqueue(new Word{Text=text,Bad=bad,Id=id,Name=name});}
        // Runs outside the thread of the window. Without a USB drive it only compares the list of letters.
        void Watch(){
            uint now=GetLogicalDrives();var time=DateTime.UtcNow;
            if(now!=mask){for(int i=0;i<26;i++){string d=(char)('A'+i)+":";bool was=(mask>>i&1)==1,ist=(now>>i&1)==1;Stick s;
                if(was&&!ist&&sticks.TryGetValue(d,out s)){sticks.Remove(d);if(!gone.Exists(delegate(Gone g){return g.Id==s.Id;}))gone.Add(new Gone{Id=s.Id,Name=s.Name,Writing=s.Judge.Writing(time)});}
                if(ist&&!was){string id=Device(d);if(id!=null)sticks[d]=new Stick{Drive=d,Name=NameOf(d),Id=id};}}mask=now;}
            foreach(var s in sticks.Values){long bytes;int queue;if(Written(s.Drive,out bytes,out queue)&&s.Judge.Ask(bytes,queue,time)){s.Name=NameOf(s.Drive);Say(s.Name+" ist fertig beschrieben. Klick wirft aus",false,s.Id,s.Name);}}
            for(int i=gone.Count-1;i>=0;i--){var g=gone[i];uint device,status,problem;bool here=CM_Locate_DevNode(out device,g.Id,0)==0&&CM_Get_DevNode_Status(out status,out problem,device,0)==0;problem=0;if(here)CM_Get_DevNode_Status(out status,out problem,device,0);
                if(here&&problem==47)Say(g.Name+" kann jetzt abgezogen werden",false,null,null);else if(!here&&g.Writing)Say(g.Name+" wurde beim Schreiben abgezogen. Prüfe die Dateien",true,null,null);else if(here&&g.Tries++<4)continue;gone.RemoveAt(i);}
        }
        public void Check(){
            if(Interlocked.Exchange(ref busy,1)==0)ThreadPool.QueueUserWorkItem(delegate{try{Watch();}catch(Exception ex){Note.Log("USB: "+ex.Message);}finally{Interlocked.Exchange(ref busy,0);}});
            Word next=null;lock(news)while(news.Count>0)next=news.Dequeue();if(next!=null){shown=next;since.Restart();Cursor=next.Id!=null?Cursors.Hand:Cursors.Default;var s=Screen.PrimaryScreen.Bounds;float z=s.Height/900f;if(!Visible)Show();using(var b=Eye.Draw(next.Text,false,z,next.Bad?Look.Danger:Look.Light))Put(b,s.X+(s.Width-b.Width)/2,s.Y+(int)(70*z),255);Raise();}
            else if(shown!=null){if(since.Elapsed.TotalSeconds>(shown.Id!=null?12:8)){shown=null;Hide();}else Raise();}
        }
        protected override void OnMouseClick(MouseEventArgs e){
            var w=shown;shown=null;Hide();if(w==null||w.Id==null||e.Button!=MouseButtons.Left)return;
            ThreadPool.QueueUserWorkItem(delegate{uint device;int veto;var name=new StringBuilder(512);if(CM_Locate_DevNode(out device,w.Id,0)!=0)return;if(CM_Request_Device_Eject(device,out veto,name,512,0)!=0||veto!=0)Say(w.Name+" wird noch benutzt. Schließe geöffnete Dateien",true,null,null);}); // success is reported by Watch
        }
        public static bool Test(){
            var t=new DateTime(2026,1,1);var j=new Judge();int said=0;Action<long,int,int> go=delegate(long w,int q,int times){for(int i=0;i<times;i++){t=t.AddSeconds(1);if(j.Ask(w,q,t))said++;}};
            go(500,0,9);go(9000,0,9);bool small=said==0;go(9000+Judge.Enough,0,1);go(9000+3*Judge.Enough,0,1);bool writing=j.Writing(t);go(9000+3*Judge.Enough,1,6);bool waits=said==0;go(9000+3*Judge.Enough,0,3);waits&=said==0;go(9000+3*Judge.Enough,0,20);bool once=said==1&&!j.Writing(t);go(9000+9*Judge.Enough,0,8);bool again=said==2;go(0,0,9);
            string home=Path.GetPathRoot(Environment.SystemDirectory).TrimEnd('\\');long a,b;int q1;bool read=Written(home,out a,out q1)&&a>0;string file=Path.GetTempFileName();try{using(var f=new FileStream(file,FileMode.Create,FileAccess.Write,FileShare.None,4096,FileOptions.WriteThrough))f.Write(new byte[2<<20],0,2<<20);read&=Path.GetPathRoot(file).TrimEnd('\\')!=home||Written(home,out b,out q1)&&b-a>=2<<20;}finally{File.Delete(file);}
            return small&&writing&&waits&&once&&again&&said==2&&read&&Device(home)==null;
        }
        public static string Found(){var list=new List<string>();foreach(var d in DriveInfo.GetDrives()){string id=Device(d.Name.TrimEnd('\\'));list.Add(d.Name.Substring(0,2)+(id==null?" fest":" USB"));}return string.Join(", ",list.ToArray());}
    }
}
