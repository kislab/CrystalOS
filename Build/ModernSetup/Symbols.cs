using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace DarkCrystal {
    // Own icons for drives, folders and the navigation of the Explorer. The part for the whole PC needs administrator rights,
    // the personal folders belong to the user. Values that were there before are kept and come back when it is switched off.
    static class Symbols {
        const string Known="SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\FolderDescriptions\\",Bin="Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CLSID\\{645FF040-5081-101B-9F08-00AA002F954E}\\DefaultIcon",Icons="SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Shell Icons",Drives="SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\DriveIcons\\",Own="Software\\CrystalOS",Keep=Own+"\\OldIcons",Class="Software\\Classes\\CLSID\\",Chosen="Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CLSID\\{20D04FE0-3AEA-1069-A2D8-08002B30309D}\\DefaultIcon";
        // Numbers of the icons in Windows. Set-Extras.ps1 calls this program for them.
        static readonly string[] pc={"3|Ordner.ico","4|Ordner.ico","7|Symbole\\USB.ico","8|Symbole\\Festplatte.ico","9|Symbole\\Netzwerk.ico","10|Symbole\\Getrennt.ico","11|Symbole\\CD.ico","15|Symbole\\PC.ico"};
        static readonly string[] places={"{20D04FE0-3AEA-1069-A2D8-08002B30309D}|PC","{f874310e-b6b7-47dc-bc84-b9e6b38f5903}|Start","{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}|Galerie","{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}|Netzwerk"};
        static readonly string[] folders={"{B4BFCC3A-DB2C-424C-B029-7FE99A87C641}|Desktop","{374DE290-123F-4565-9164-39C4925E467B}|Downloads","{FDD39AD0-238F-46AF-ADB4-6C85480369C7}|Dokumente","{33E28130-4E1E-4676-835A-98395C3BC3BB}|Bilder","{4BD8D571-6D19-48D3-BE97-422220080E43}|Musik","{18989B1D-99B5-455B-841C-AB7C74E4DDFC}|Videos","{B7BEDE81-DF94-4682-A7D8-57A52620B86F}|Screenshots","{1777F761-68AD-4D8A-87BD-30B759FA33DD}|Favoriten|Ordner.ico","{4C5C32FF-BB9D-43B0-B5B4-2D72E54EAAA4}|Spiele|Ordner.ico","{56784854-C6CB-462B-8169-88E350ACB882}|Kontakte|Ordner.ico","{BFB9D5E0-C6A9-404C-B2B2-AE6DB6AF4968}|Links|Ordner.ico","{7D1D3A04-DEBB-4115-95CF-2F29DA2920DA}|Suchen|Ordner.ico"};
        static RegistryKey Pc(){return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64);}
        static string Extras{get{return Path.Combine(Desk.Folder,"Extras");}}
        public static bool Ready{get{return File.Exists(Path.Combine(Extras,"Symbole\\PC.ico"));}}
        public static bool On(){using(var root=Pc())return On(root);}
        static bool On(RegistryKey root){using(var k=root.OpenSubKey(Icons))return k!=null&&Convert.ToString(k.GetValue("8")).IndexOf("Symbole\\Festplatte.ico",StringComparison.OrdinalIgnoreCase)>=0;}
        static string SystemDrive{get{return Environment.GetFolderPath(Environment.SpecialFolder.Windows).Substring(0,1);}}
        public static void SetPc(RegistryKey root,string extras,string drive,bool on){
            using(var k=root.CreateSubKey(Icons))foreach(string line in pc){var p=line.Split('|');string file=Path.Combine(extras,p[1])+",0";
                if(on)k.SetValue(p[0],file);else if(string.Equals(Convert.ToString(k.GetValue(p[0])),file,StringComparison.OrdinalIgnoreCase))k.DeleteValue(p[0],false);}
            string path=Drives+drive+"\\DefaultIcon",own=Path.Combine(extras,"Symbole\\System.ico")+",0";
            if(on)using(var k=root.CreateSubKey(path))k.SetValue("",own);
            else{bool mine;using(var k=root.OpenSubKey(path))mine=k!=null&&string.Equals(Convert.ToString(k.GetValue("")),own,StringComparison.OrdinalIgnoreCase);if(mine)root.DeleteSubKey(path,false);}
        }
        // The navigation asks this list first; it counts for the whole PC. "ax" itself, the folder of the user, is in here, too.
        static void SetKnown(RegistryKey root,string extras,bool on){
            var all=new List<string>(folders);all.Add("{5E6C858F-0E22-4760-9AFE-EA3317B67173}|Profil|Ordner.ico");
            foreach(string line in all){var p=line.Split('|');string icon=IconOf(extras,p);using(var k=root.OpenSubKey(Known+p[0],true)){if(k==null)continue;
                string now=Convert.ToString(k.GetValue("Icon",null,RegistryValueOptions.DoNotExpandEnvironmentNames));bool mine=string.Equals(now,icon,StringComparison.OrdinalIgnoreCase);if(on==mine)continue;
                using(var keep=root.CreateSubKey(Keep))if(on){keep.SetValue(p[1],now);k.SetValue("Icon",icon,RegistryValueKind.ExpandString);}
                    else{string old=Convert.ToString(keep.GetValue(p[1]));if(old.Length>0)k.SetValue("Icon",old,RegistryValueKind.ExpandString);else k.DeleteValue("Icon",false);}}}
        }
        static string IconOf(string extras,string[] p){return Path.Combine(extras,p.Length>2?p[2]:"Symbole\\"+p[1]+".ico")+",0";}
        // Windows itself changes the first value whenever the bin fills up or is emptied.
        static void SetBin(RegistryKey user,string extras,bool on){
            string empty=Path.Combine(extras,"Symbole\\Papierkorb.ico")+",0",full=Path.Combine(extras,"Symbole\\Papierkorb-voll.ico")+",0";
            using(var k=user.CreateSubKey(Bin)){
                const RegistryValueOptions raw=RegistryValueOptions.DoNotExpandEnvironmentNames;string a=Convert.ToString(k.GetValue("empty",null,raw)),b=Convert.ToString(k.GetValue("full",null,raw)),now=Convert.ToString(k.GetValue("",null,raw));
                bool mine=string.Equals(a,empty,StringComparison.OrdinalIgnoreCase);if(on==mine)return;bool isFull=now.Length>0&&string.Equals(now,b,StringComparison.OrdinalIgnoreCase)||now.EndsWith(",-54");
                using(var keep=user.CreateSubKey(Keep))if(on){keep.SetValue("Leer",a);keep.SetValue("Voll",b);}
                    else{empty=Convert.ToString(keep.GetValue("Leer"));full=Convert.ToString(keep.GetValue("Voll"));if(empty.Length==0)empty="%SystemRoot%\\System32\\imageres.dll,-55";if(full.Length==0)full="%SystemRoot%\\System32\\imageres.dll,-54";}
                k.SetValue("empty",empty,RegistryValueKind.ExpandString);k.SetValue("full",full,RegistryValueKind.ExpandString);k.SetValue("",isFull?full:empty,RegistryValueKind.ExpandString);
            }
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool WritePrivateProfileString(string section,string key,string value,string file);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern int GetPrivateProfileString(string section,string key,string fallback,StringBuilder value,int size,string file);
        [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr path);
        [DllImport("shell32.dll")] static extern void SHChangeNotify(int what,uint flags,IntPtr a,IntPtr b);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern void SHChangeNotify(int what,uint flags,string a,IntPtr b);
        static string Folder(string id){var g=new Guid(id);IntPtr p;if(SHGetKnownFolderPath(ref g,0x4000,IntPtr.Zero,out p)!=0)return "";try{return Marshal.PtrToStringUni(p);}finally{Marshal.FreeCoTaskMem(p);}}
        static string Read(string file){var b=new StringBuilder(1024);GetPrivateProfileString(".ShellClassInfo","IconResource","",b,b.Capacity,file);return b.ToString();}
        // Changes one line in desktop.ini; name, language and everything else in the file stays.
        static void SetFolder(RegistryKey user,string folder,string name,string icon,bool on){
            if(folder.Length==0||!Directory.Exists(folder))return;
            // The cloud would carry the path to other PCs, where the icon does not exist.
            string cloud=Environment.GetEnvironmentVariable("OneDrive");if(on&&!string.IsNullOrEmpty(cloud)&&(folder+"\\").StartsWith(cloud+"\\",StringComparison.OrdinalIgnoreCase))return;
            string file=Path.Combine(folder,"desktop.ini"),now=Read(file);bool mine=string.Equals(now,icon,StringComparison.OrdinalIgnoreCase);if(on==mine)return;
            string put=icon;
            using(var keep=user.CreateSubKey(Keep)){if(on)keep.SetValue(name,now);else{put=Convert.ToString(keep.GetValue(name));if(put.Length==0)put=null;}}
            if(!File.Exists(file))File.WriteAllText(file,"[.ShellClassInfo]\r\n",Encoding.Unicode);
            FileAttributes look=File.GetAttributes(file);File.SetAttributes(file,FileAttributes.Normal);
            try{if(!WritePrivateProfileString(".ShellClassInfo","IconResource",put,file))throw new Win32Exception();WritePrivateProfileString(null,null,null,file);}
            finally{File.SetAttributes(file,look|FileAttributes.Hidden|FileAttributes.System);}
            if(on)File.SetAttributes(folder,File.GetAttributes(folder)|FileAttributes.ReadOnly); // tells the Explorer to read desktop.ini
            SHChangeNotify(0x1000,0x1005,folder,IntPtr.Zero);
        }
        public static void SetUser(RegistryKey user,string extras,bool on,Func<string,string> where){
            foreach(string line in places){var p=line.Split('|');string path=Class+p[0]+"\\DefaultIcon",icon=Path.Combine(extras,"Symbole\\"+p[1]+".ico")+",0";
                if(on)using(var k=user.CreateSubKey(path))k.SetValue("",icon);
                else{bool mine;using(var k=user.OpenSubKey(path))mine=k!=null&&string.Equals(Convert.ToString(k.GetValue("")),icon,StringComparison.OrdinalIgnoreCase);if(mine)user.DeleteSubKey(path,false);}}
            SetBin(user,extras,on);
            // "Dieser PC" has a second place, the one of the desktop icon settings, and that one wins.
            string mark=Path.Combine(extras,"Symbole\\PC.ico")+",0";
            using(var k=user.OpenSubKey(Chosen,true))if(k!=null){string now=Convert.ToString(k.GetValue("",null,RegistryValueOptions.DoNotExpandEnvironmentNames));bool mine=string.Equals(now,mark,StringComparison.OrdinalIgnoreCase);
                if(on&&!mine){using(var keep=user.CreateSubKey(Keep))keep.SetValue("PC",now);k.SetValue("",mark);}
                else if(!on&&mine){string old;using(var keep=user.CreateSubKey(Keep))old=Convert.ToString(keep.GetValue("PC"));k.SetValue("",old.Length>0?old:"%SystemRoot%\\System32\\imageres.dll,-109",RegistryValueKind.ExpandString);}}
            foreach(string line in folders){var p=line.Split('|');try{SetFolder(user,where(p[0]),p[1],IconOf(extras,p),on);}catch(IOException){}catch(UnauthorizedAccessException){}catch(Win32Exception){}}
            using(var k=user.CreateSubKey(Own))k.SetValue("Symbols",on?1:0,RegistryValueKind.DWord);
        }
        static object Do(object o,string name,BindingFlags kind,params object[] values){return o.GetType().InvokeMember(name,kind,null,o,values);}
        static List<string> Pinned(object shell,Dictionary<string,object> items){
            var list=new List<string>();object all=Do(Do(shell,"NameSpace",BindingFlags.InvokeMethod,"shell:::{679f85cb-0220-4080-b29b-5540cc05aab6}"),"Items",BindingFlags.InvokeMethod);int n=(int)Do(all,"Count",BindingFlags.GetProperty);
            for(int i=0;i<n;i++){object item=Do(all,"Item",BindingFlags.InvokeMethod,i),pin=Do(item,"ExtendedProperty",BindingFlags.InvokeMethod,"System.Home.IsPinned");if(pin is bool&&(bool)pin){string path=(string)Do(item,"Path",BindingFlags.GetProperty);list.Add(path);if(items!=null)items[path]=item;}}
            return list;
        }
        // Pinned folders on the left keep the icon they had when they were pinned. So they are pinned again, in the same order.
        static void Repin(){
            var thread=new Thread(delegate(){try{
                object shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));var items=new Dictionary<string,object>();var list=Pinned(shell,items);
                var own=new List<string>();foreach(string line in folders)own.Add(Folder(line.Split('|')[0]));int first=list.FindIndex(delegate(string p){return own.Contains(p);});if(first<0)return;
                foreach(string path in list)if(!Directory.Exists(path))return; // a drive that is away could not be pinned again
                for(int i=first;i<list.Count;i++)Do(items[list[i]],"InvokeVerb",BindingFlags.InvokeMethod,"unpinfromhome");Thread.Sleep(500);
                for(int round=0;round<3;round++){
                    var now=Pinned(shell,null);bool all=true;
                    for(int i=first;i<list.Count;i++)if(!now.Contains(list[i])){all=false;Do(Do(Do(shell,"NameSpace",BindingFlags.InvokeMethod,list[i]),"Self",BindingFlags.GetProperty),"InvokeVerb",BindingFlags.InvokeMethod,"pintohome");Thread.Sleep(150);}
                    if(all)break;Thread.Sleep(700);
                }
            }catch(Exception ex){Note.Log("Schnellzugriff: "+ex.Message);}});
            thread.SetApartmentState(ApartmentState.STA);thread.IsBackground=true;thread.Start();thread.Join(30000);
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string kind,string title);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,uint message,IntPtr a,IntPtr b);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
        static string Store{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft\\Windows\\Explorer");}}
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string kind,string title);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        // Windows keeps the window of a finished copy for a while, but hidden.
        public static bool Copying{get{for(IntPtr w=IntPtr.Zero;(w=FindWindowEx(IntPtr.Zero,w,"OperationStatusWindow",null))!=IntPtr.Zero;)if(IsWindowVisible(w))return true;return false;}}
        static List<string> Folders(){
            var open=new List<string>();
            try{object windows=Do(Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")),"Windows",BindingFlags.InvokeMethod);int n=(int)Do(windows,"Count",BindingFlags.GetProperty);
                for(int i=0;i<n;i++)try{object w=Do(windows,"Item",BindingFlags.InvokeMethod,i);string path=(string)Do(Do(Do(Do(w,"Document",BindingFlags.GetProperty),"Folder",BindingFlags.GetProperty),"Self",BindingFlags.GetProperty),"Path",BindingFlags.GetProperty);if(path.Length>0)open.Add(path.StartsWith("::")?"shell:"+path:path);}catch(Exception){}}catch(Exception){}
            return open;
        }
        static void Stop(){
            int session;using(var me=Process.GetCurrentProcess())session=me.SessionId;var all=Process.GetProcessesByName("explorer");foreach(var p in all)try{if(p.SessionId==session)p.Kill();}catch(Win32Exception){}catch(InvalidOperationException){}foreach(var p in all)using(p)try{if(p.SessionId==session)p.WaitForExit(3000);}catch(Win32Exception){}catch(InvalidOperationException){}
        }
        // An Explorer mod must never be exchanged or switched while folders are open: taking it out can bring them down with
        // "0xc0000005". So the Explorer is ended first, without a chance to run code of the mod, and comes back with the folders.
        public static bool Without(Action change){
            if(Copying)return false;var open=Folders();Stop();
            // Windows starts the taskbar again by itself. If it does not, this start gives it the normal rights of the user.
            try{change();}finally{string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                for(int i=0;i<12&&FindWindow("Shell_TrayWnd",null)==IntPtr.Zero;i++){if(i==5)Process.Start(new ProcessStartInfo(exe){UseShellExecute=false});Thread.Sleep(1000);}
                if(open.Count>0)Thread.Sleep(1500);foreach(string path in open)try{Process.Start(new ProcessStartInfo(exe,"\""+path+"\""){UseShellExecute=false});Thread.Sleep(300);}catch(Win32Exception){}}
            return true;
        }
        // The Explorer keeps finished pictures in a store that is only free while it does not run. Open folders come back afterwards.
        // Never while files are copied, that would stop the copy; the new icons then come with the next sign-in.
        static bool Restart(){
            if(Copying)return false;IntPtr bar=FindWindow("Shell_TrayWnd",null);uint id;if(bar==IntPtr.Zero||GetWindowThreadProcessId(bar,out id)==0)return false;
            var open=Folders();
            try{using(var shell=Process.GetProcessById((int)id)){
                PostMessage(bar,0x5B4,IntPtr.Zero,IntPtr.Zero); // the way out that the Explorer offers itself
                if(!shell.WaitForExit(8000)){shell.Kill();shell.WaitForExit(4000);}}
                // Folder windows can run in processes of their own and hold the store, too.
                Stop();
            }catch(ArgumentException){}catch(InvalidOperationException){}catch(Win32Exception){}
            foreach(string kind in new[]{"iconcache_*.db","thumbcache_*.db"})try{foreach(string file in Directory.GetFiles(Store,kind))try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}}catch(IOException){}
            string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
            for(int i=0;i<10&&FindWindow("Shell_TrayWnd",null)==IntPtr.Zero;i++){if(i==0||i==6)Process.Start(new ProcessStartInfo(exe){UseShellExecute=false});Thread.Sleep(1000);}
            foreach(string path in open)try{Process.Start(new ProcessStartInfo(exe,"\""+path+"\""){UseShellExecute=false});Thread.Sleep(300);}catch(Win32Exception){}
            return true;
        }
        public static void Refresh(bool restart){
            if(restart&&Restart())return;
            try{using(var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"ie4uinit.exe"),"-show"){UseShellExecute=false,CreateNoWindow=true}))p.WaitForExit(10000);}catch(Win32Exception){}
            SHChangeNotify(0x08000000,0x1000,IntPtr.Zero,IntPtr.Zero);
        }
        // At sign-in: brings the personal folders in line with the PC, for new users and after an update.
        public static void Follow(){
            if(!Ready)return;bool on=On();if(Desk.Get("Symbols",0)==(on?1:0))return;SetUser(Registry.CurrentUser,Extras,on,Folder);Repin();
            // A new user has no old pictures yet.
            bool old=false;try{string file=Path.Combine(Store,"iconcache_16.db");old=File.Exists(file)&&(DateTime.Now-File.GetCreationTime(file)).TotalHours>1;}catch(IOException){}Refresh(old);
        }
        public static string Switch(){
            if(!Ready)return "Die Symbole fehlen.";bool on=!On();
            try{using(var p=Process.Start(new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath,"--icons "+(on?"on":"off")){UseShellExecute=true,Verb="runas"})){p.WaitForExit();if(p.ExitCode!=0)return "Das ließ sich nicht umstellen.";}}
            catch(Win32Exception ex){return ex.Message;}
            SetUser(Registry.CurrentUser,Extras,on,Folder);Repin();Refresh(true);return null;
        }
        public static int Elevated(string[] args){
            if(args.Length!=2||args[1]!="on"&&args[1]!="off")return 2;try{using(var root=Pc()){SetPc(root,Extras,SystemDrive,args[1]=="on");SetKnown(root,Extras,args[1]=="on");using(var k=root.CreateSubKey(Own))k.SetValue("Symbols",1,RegistryValueKind.DWord);}return 0;}catch(UnauthorizedAccessException){return 5;}catch(System.Security.SecurityException){return 5;}
        }
        static string One(RegistryKey root,string path,string name){using(var k=root.OpenSubKey(path))return Convert.ToString(k.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames));}
        static string Icon(RegistryKey root){using(var k=root.OpenSubKey(Chosen))return Convert.ToString(k.GetValue(""));}
        public static bool Test(string place){
            string path="Software\\CrystalOS-Test-"+Guid.NewGuid().ToString("N"),ini=Path.Combine(place,"desktop.ini"),extras="C:\\Test\\Extras";Directory.CreateDirectory(place);
            File.WriteAllText(ini,"[.ShellClassInfo]\r\nLocalizedResourceName=Übung\r\nIconResource=%SystemRoot%\\x.dll,-1\r\n",Encoding.Unicode);
            Func<string,string> where=delegate(string id){return id==folders[0].Split('|')[0]?place:"";};
            try{using(var root=Registry.CurrentUser.CreateSubKey(path)){
                using(var k=root.CreateSubKey(Icons))k.SetValue("29","fremd");using(var k=root.CreateSubKey(Chosen))k.SetValue("","alt.dll,-1");bool off=!On(root);string music=Known+folders[4].Split('|')[0];using(var k=root.CreateSubKey(music))k.SetValue("Icon","%SystemRoot%\\m.dll,-1",RegistryValueKind.ExpandString);using(var k=root.CreateSubKey(Bin)){k.SetValue("empty","leer");k.SetValue("full","voll");k.SetValue("","voll");}
                SetPc(root,extras,"C",true);SetKnown(root,extras,true);SetKnown(root,extras,true);SetUser(root,extras,true,where);SetUser(root,extras,true,where);
                bool on=On(root)&&Read(ini)==extras+"\\Symbole\\Desktop.ico,0"&&Icon(root).EndsWith("PC.ico,0")&&One(root,music,"Icon").EndsWith("Musik.ico,0")&&One(root,Bin,"").EndsWith("-voll.ico,0")&&root.OpenSubKey(Drives+"C\\DefaultIcon")!=null;
                SetPc(root,extras,"C",false);SetKnown(root,extras,false);SetUser(root,extras,false,where);bool other;using(var k=root.OpenSubKey(Icons))other=k.ValueCount==1;
                return off&&on&&other&&One(root,music,"Icon")=="%SystemRoot%\\m.dll,-1"&&One(root,Bin,"")=="voll"&&One(root,Bin,"empty")=="leer"&&Icon(root)=="alt.dll,-1"&&!On(root)&&Read(ini)=="%SystemRoot%\\x.dll,-1"&&File.ReadAllText(ini).Contains("LocalizedResourceName=Übung")&&root.OpenSubKey(Class+places[0].Split('|')[0]+"\\DefaultIcon")==null&&root.OpenSubKey(Drives+"C\\DefaultIcon")==null;
            }}finally{Registry.CurrentUser.DeleteSubKeyTree(path,false);if(File.Exists(ini))File.SetAttributes(ini,FileAttributes.Normal);File.SetAttributes(place,FileAttributes.Directory);}
        }
    }
}