using System;
using System.Collections.Generic;
using System.Drawing;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Windows.Devices.Radios;
using Windows.Foundation;

namespace DarkCrystal {
    // What the window "Einstellungen" reads and changes. Everything here belongs to the current user; what needs administrator
    // rights, or what Windows only keeps in undocumented data, stays in the settings of Windows.
    static class Pc {
        // ---- display
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] public struct Mode{
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Device;public ushort Spec,Driver,Size,Extra;public uint Fields;public int X,Y,Turn,Fixed;public short Color,Duplex,YRes,TrueType,Collate;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Form;public ushort LogPixels;public uint Bits,W,H,Flags,Hz,A,B,C,D,E,F,G,I;
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool EnumDisplaySettings(string device,int index,ref Mode mode);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string device,ref Mode mode,IntPtr window,uint flags,IntPtr data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string device,IntPtr mode,IntPtr window,uint flags,IntPtr data);
        static string First{get{return Screen.PrimaryScreen.DeviceName;}}
        static Mode Blank(){var m=new Mode();m.Size=(ushort)Marshal.SizeOf(typeof(Mode));return m;}
        public static Mode Now(){var m=Blank();if(!EnumDisplaySettings(First,-1,ref m))throw new InvalidOperationException("Der Bildschirm antwortet nicht");return m;}
        public static List<Mode> Modes(){var all=new List<Mode>();for(int i=0;;i++){var m=Blank();if(!EnumDisplaySettings(First,i,ref m))return all;if(m.Bits==32)all.Add(m);}}
        // The largest first. The size in use is always part of the list, even an unusual one.
        public static List<Size> Sizes(List<Mode> all,Size now){
            var list=new List<Size>{now};foreach(var m in all){var s=new Size((int)m.W,(int)m.H);if(s.Width>=1024&&s.Height>=720&&!list.Contains(s))list.Add(s);}
            list.Sort(delegate(Size a,Size b){int c=(b.Width*b.Height).CompareTo(a.Width*a.Height);return c!=0?c:b.Width.CompareTo(a.Width);});
            while(list.Count>14){int last=list.Count-1;if(list[last]==now)last--;list.RemoveAt(last);}return list;
        }
        public static List<int> Rates(List<Mode> all,Size size,int now){var list=new List<int>{now};foreach(var m in all)if(m.W==size.Width&&m.H==size.Height&&m.Hz>1&&!list.Contains((int)m.Hz))list.Add((int)m.Hz);list.Sort();list.Reverse();return list;}
        // Only for this moment. Keep() writes it down, Back() returns to what was written down before.
        public static void Try(Size size,int hz){
            var rates=Rates(Modes(),size,0);rates.Remove(0);if(rates.Count>0&&!rates.Contains(hz))hz=rates[0];var m=Now();m.W=(uint)size.Width;m.H=(uint)size.Height;m.Hz=(uint)hz;m.Fields=0x80000|0x100000|0x400000;
            if(!Fits(m)||ChangeDisplaySettingsEx(First,ref m,IntPtr.Zero,0,IntPtr.Zero)!=0)throw new InvalidOperationException("Das kann dieser Bildschirm nicht anzeigen");
        }
        // Only asks the driver, nothing changes.
        public static bool Fits(Mode m){m.Fields=0x80000|0x100000|0x400000;return ChangeDisplaySettingsEx(First,ref m,IntPtr.Zero,2,IntPtr.Zero)==0;}
        public static void Keep(){var m=Now();m.Fields=0x80000|0x100000|0x400000;ChangeDisplaySettingsEx(First,ref m,IntPtr.Zero,1,IntPtr.Zero);}
        public static void Back(){ChangeDisplaySettingsEx(First,IntPtr.Zero,IntPtr.Zero,0,IntPtr.Zero);}

        // Scaling and HDR: the first display path of Windows, addressed by adapter and number.
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags,out uint paths,out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags,ref uint paths,byte[] path,ref uint modes,byte[] mode,IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte[] packet);
        [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(byte[] packet);
        static byte[] Packet(int type,int size,byte[] path,int at){var p=new byte[size];BitConverter.GetBytes(type).CopyTo(p,0);BitConverter.GetBytes(size).CopyTo(p,4);Array.Copy(path,at,p,8,12);return p;}
        static byte[] Path(){
            uint n,m;if(GetDisplayConfigBufferSizes(2,out n,out m)!=0)return null;var paths=new byte[n*72];var modes=new byte[m*64];if(QueryDisplayConfig(2,ref n,paths,ref m,modes,IntPtr.Zero)!=0)return null;
            for(int i=0;i<n;i++){var one=new byte[72];Array.Copy(paths,i*72,one,0,72);var name=Packet(1,84,one,0);if(DisplayConfigGetDeviceInfo(name)==0&&Encoding.Unicode.GetString(name,20,64).TrimEnd('\0')==First)return one;}return null;
        }
        static readonly int[] scales={100,125,150,175,200,225,250,300,350,400,450,500};
        // Returns the possible values, the one in use and the one Windows recommends; null when Windows does not say.
        public static int[] Scales(out int now,out int best){
            now=best=0;var path=Path();if(path==null)return null;var p=Packet(-3,32,path,0);if(DisplayConfigGetDeviceInfo(p)!=0)return null;return Scales(BitConverter.ToInt32(p,20),BitConverter.ToInt32(p,24),BitConverter.ToInt32(p,28),out now,out best);
        }
        static int[] Scales(int low,int at,int high,out int now,out int best){
            now=best=0;int rec=-low;at=Math.Max(low,Math.Min(high,at));if(rec<0||rec+high>=scales.Length||rec+at<0)return null;best=scales[rec];now=scales[rec+at];var list=new int[rec+high+1];Array.Copy(scales,list,list.Length);return list;
        }
        public static void Scale(int percent){
            int now,best;var path=Path();if(path==null||Scales(out now,out best)==null)throw new InvalidOperationException("Die Größe lässt sich hier nicht ändern");
            var p=Packet(-4,24,path,0);BitConverter.GetBytes(Array.IndexOf(scales,percent)-Array.IndexOf(scales,best)).CopyTo(p,20);if(DisplayConfigSetDeviceInfo(p)!=0)throw new InvalidOperationException("Windows hat die Größe nicht angenommen");
        }
        // -1 the screen has none, 0 off, 1 on. Newer versions of Windows separate HDR from the other wide colours.
        public static int Hdr(){
            var path=Path();if(path==null)return -1;var p=Packet(15,36,path,20);if(DisplayConfigGetDeviceInfo(p)==0){int v=BitConverter.ToInt32(p,20);return (v&16)==0?-1:(v&32)!=0?1:0;}
            p=Packet(9,32,path,20);if(DisplayConfigGetDeviceInfo(p)!=0)return -1;int old=BitConverter.ToInt32(p,20);return (old&1)==0?-1:(old&2)!=0?1:0;
        }
        public static void Hdr(bool on){var path=Path();if(path==null)return;var p=Packet(16,24,path,20);p[20]=(byte)(on?1:0);if(DisplayConfigSetDeviceInfo(p)==0)return;p=Packet(10,24,path,20);p[20]=(byte)(on?1:0);if(DisplayConfigSetDeviceInfo(p)!=0)throw new InvalidOperationException("Windows hat HDR nicht umgestellt");}

        // Brightness: built-in screens answer through Windows, others through their cable (DDC/CI).
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode,Pack=1)] struct Physical{public IntPtr Handle;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string Name;}
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p,uint flags);
        [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor,out uint count);
        [DllImport("dxva2.dll",CharSet=CharSet.Unicode)] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor,uint count,[Out] Physical[] list);
        [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(IntPtr monitor,out uint low,out uint now,out uint high);
        [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(IntPtr monitor,uint value);
        [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitor(IntPtr monitor);
        static readonly object screenLock=new object();
        // Returns the level from 0 to 1, or -1 when the screen can only be set with its own buttons. value<0 only reads.
        public static float Bright(float value){
            lock(screenLock){
                try{
                    if(value<0)using(var list=new ManagementObjectSearcher("root\\WMI","SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE"))foreach(ManagementBaseObject o in list.Get())using(o)return Convert.ToInt32(o["CurrentBrightness"])/100f;
                    if(value>=0)using(var list=new ManagementObjectSearcher("root\\WMI","SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE"))foreach(ManagementObject o in list.Get())using(o){o.InvokeMethod("WmiSetBrightness",new object[]{1u,(byte)Math.Round(value*100)});return value;}
                }catch(ManagementException){}catch(COMException){}catch(UnauthorizedAccessException){}
                uint n;IntPtr screen=MonitorFromPoint(Point.Empty,1);if(!GetNumberOfPhysicalMonitorsFromHMONITOR(screen,out n)||n==0)return -1;var all=new Physical[n];if(!GetPhysicalMonitorsFromHMONITOR(screen,n,all))return -1;
                try{foreach(var p in all){uint low,now,high;if(!GetMonitorBrightness(p.Handle,out low,out now,out high)||high<=low)continue;if(value<0)return (now-low)/(float)(high-low);return SetMonitorBrightness(p.Handle,low+(uint)Math.Round(value*(high-low)))?value:-1;}}
                finally{foreach(var p in all)DestroyPhysicalMonitor(p.Handle);}return -1;
            }
        }
        // Only read: Windows keeps the night light in data without a description. null: never used.
        public static bool? Night(){
            using(var k=Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\CloudStore\\Store\\DefaultAccount\\Current\\default$windows.data.bluelightreduction.bluelightreductionstate\\windows.data.bluelightreduction.bluelightreductionstate")){
                var d=k==null?null:k.GetValue("Data") as byte[];if(d==null||d.Length<19||d[17]!=0x0E)return null;return d[18]==0x15?true:d[18]==0x13?(bool?)false:null;
            }
        }

        // ---- sound devices
        [ComImport,Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class Policy{}
        [ComImport,Guid("f8679f50-850a-41cf-9c72-430f290290c8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IPolicy{int A();int B();int C();int D();int E();int F();int G();int H();int I();int J();[PreserveSig] int SetDefault([MarshalAs(UnmanagedType.LPWStr)] string id,int role);}
        public sealed class Sounder{public string Id,Name;}
        // The names stand in the registry; only devices that are plugged in count.
        public static List<Sounder> Sounders(bool input,out int now){
            var list=new List<Sounder>();now=-1;string id=Volume.DefaultId(input);
            using(var pc=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))using(var all=pc.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\MMDevices\\Audio\\"+(input?"Capture":"Render"))){
                if(all==null)return list;
                foreach(string key in all.GetSubKeyNames())using(var k=all.OpenSubKey(key))using(var p=k.OpenSubKey("Properties")){
                    object state=k.GetValue("DeviceState");if(p==null||!(state is int)||(int)state!=1)continue;string name=Convert.ToString(p.GetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2")),card=Convert.ToString(p.GetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6"));
                    var s=new Sounder{Id="{0.0."+(input?"1":"0")+".00000000}."+key,Name=name.Length==0?card:card.Length==0?name:name+" ("+card+")"};if(string.Equals(s.Id,id,StringComparison.OrdinalIgnoreCase))now=list.Count;list.Add(s);
                }
            }
            return list;
        }
        public static void Sound(string id){var p=(IPolicy)new Policy();try{for(int role=0;role<3;role++){int r=p.SetDefault(id,role);if(r!=0)Marshal.ThrowExceptionForHR(r);}}finally{Marshal.ReleaseComObject(p);}}

        // ---- WLAN and Bluetooth: null when the PC has none
        static T Wait<T>(IAsyncOperation<T> work){for(int i=0;i<500&&work.Status==AsyncStatus.Started;i++)Thread.Sleep(10);if(work.Status!=AsyncStatus.Completed)throw new InvalidOperationException("Windows antwortet nicht");return work.GetResults();}
        static Radio Find(bool blue){Wait(Radio.RequestAccessAsync());foreach(var r in Wait(Radio.GetRadiosAsync()))if(r.Kind==(blue?RadioKind.Bluetooth:RadioKind.WiFi))return r;return null;}
        public static bool? Air(bool blue){var r=Find(blue);if(r==null)return null;return r.State==RadioState.On;}
        public static void Air(bool blue,bool on){var r=Find(blue);if(r!=null&&Wait(r.SetStateAsync(on?RadioState.On:RadioState.Off))!=RadioAccessStatus.Allowed)throw new InvalidOperationException("Windows lässt das Umschalten nicht zu");}

        // ---- energy
        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root,out IntPtr scheme);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root,ref Guid scheme);
        [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root,ref Guid scheme,ref Guid group,ref Guid item,out uint value);
        [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root,ref Guid scheme,ref Guid group,ref Guid item,out uint value);
        [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root,ref Guid scheme,ref Guid group,ref Guid item,uint value);
        [DllImport("powrprof.dll")] static extern uint PowerWriteDCValueIndex(IntPtr root,ref Guid scheme,ref Guid group,ref Guid item,uint value);
        [DllImport("powrprof.dll")] static extern uint PowerGetEffectiveOverlayScheme(out Guid mode);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveOverlayScheme(Guid mode);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);
        static Guid Plan(){IntPtr p;if(PowerGetActiveScheme(IntPtr.Zero,out p)!=0)throw new InvalidOperationException("Kein Energieplan");try{return (Guid)Marshal.PtrToStructure(p,typeof(Guid));}finally{LocalFree(p);}}
        public static bool Battery{get{return SystemInformation.PowerStatus.PowerLineStatus==PowerLineStatus.Offline;}}
        static void Item(bool sleep,out Guid group,out Guid item){group=new Guid(sleep?"238c9fa8-0aad-41ed-83f4-97be242c8f20":"7516b95f-f776-4464-8c53-06167f40cc99");item=new Guid(sleep?"29f6c1db-86da-48c5-9fdb-f2b67b1f44da":"3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");}
        // Minutes until the screen or the PC goes to sleep, 0 never. It counts for the power source in use.
        public static int Idle(bool sleep){Guid plan=Plan(),group,item;Item(sleep,out group,out item);uint v;if((Battery?PowerReadDCValueIndex(IntPtr.Zero,ref plan,ref group,ref item,out v):PowerReadACValueIndex(IntPtr.Zero,ref plan,ref group,ref item,out v))!=0)throw new InvalidOperationException("Kein Wert");return (int)Math.Min(int.MaxValue,Math.Ceiling(v/60.0));}
        public static void Idle(bool sleep,int minutes){Guid plan=Plan(),group,item;Item(sleep,out group,out item);uint v=(uint)minutes*60;if((Battery?PowerWriteDCValueIndex(IntPtr.Zero,ref plan,ref group,ref item,v):PowerWriteACValueIndex(IntPtr.Zero,ref plan,ref group,ref item,v))!=0||PowerSetActiveScheme(IntPtr.Zero,ref plan)!=0)throw new InvalidOperationException("Windows hat den Wert nicht angenommen");}
        static readonly Guid[] speeds={new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a"),Guid.Empty,new Guid("ded574b5-45a0-4f42-8737-46345c09c238")};
        // 0 saves, 1 balanced, 2 fast; -1 when the plan in use has no such choice.
        public static int Pace(){try{Guid g,plan=Plan();if(plan!=new Guid("381b4222-f694-41f0-9685-ff5bb260df2e")||PowerGetEffectiveOverlayScheme(out g)!=0)return -1;return Array.IndexOf(speeds,g);}catch(EntryPointNotFoundException){return -1;}}
        public static void Pace(int value){if(PowerSetActiveOverlayScheme(speeds[value])!=0)throw new InvalidOperationException("Windows hat den Energiemodus nicht angenommen");}

        // ---- mouse and keyboard
        [DllImport("user32.dll",SetLastError=true)] static extern bool SystemParametersInfo(uint action,uint value,ref int data,uint flags);
        [DllImport("user32.dll",SetLastError=true)] static extern bool SystemParametersInfo(uint action,uint value,int[] data,uint flags);
        [DllImport("user32.dll",SetLastError=true)] static extern bool SystemParametersInfo(uint action,uint value,IntPtr data,uint flags);
        static void Say(uint action,uint value,IntPtr data){if(!SystemParametersInfo(action,value,data,3))throw new System.ComponentModel.Win32Exception();}
        static int Ask(uint action){int v=0;if(!SystemParametersInfo(action,0,ref v,0))throw new System.ComponentModel.Win32Exception();return v;}
        public static int MouseSpeed{get{return Ask(0x70);}set{Say(0x71,0,new IntPtr(Math.Max(1,Math.Min(20,value))));}}
        public static int Wheel{get{return Ask(0x68);}set{Say(0x69,(uint)value,IntPtr.Zero);}}
        public static int KeySpeed{get{return Ask(0x0A);}set{Say(0x0B,(uint)Math.Max(0,Math.Min(31,value)),IntPtr.Zero);}}
        public static bool LeftHand{get{return SystemInformation.MouseButtonsSwapped;}set{Say(0x21,value?1u:0u,IntPtr.Zero);}}
        public static bool Boost{get{var v=new int[3];SystemParametersInfo(3,0,v,0);return v[2]!=0;}set{if(!SystemParametersInfo(4,0,value?new[]{6,10,1}:new[]{0,0,0},3))throw new System.ComponentModel.Win32Exception();}}
        public static bool Motion{get{return Ask(0x1042)!=0;}set{Say(0x1043,0,new IntPtr(value?1:0));}}

        [StructLayout(LayoutKind.Sequential)] struct Device{public IntPtr Handle;public uint Type;}
        [DllImport("user32.dll",SetLastError=true)] static extern int GetRawInputDeviceList([Out] Device[] list,ref uint count,uint size);
        [DllImport("user32.dll",SetLastError=true)] static extern int GetRawInputDeviceInfo(IntPtr device,uint what,byte[] data,ref uint size);
        // Whether a touchpad is there: input device of the group "digitizer", kind 5.
        public static bool Pad(){
            uint n=0,one=(uint)Marshal.SizeOf(typeof(Device));GetRawInputDeviceList(null,ref n,one);var all=new Device[n];if(n==0||GetRawInputDeviceList(all,ref n,one)<0)return false;
            foreach(var d in all){var info=new byte[32];uint size=32;info[0]=32;if(d.Type==2&&GetRawInputDeviceInfo(d.Handle,0x2000000B,info,ref size)>0&&BitConverter.ToUInt16(info,20)==0x0D&&BitConverter.ToUInt16(info,22)==5)return true;}return false;
        }
        // ---- appearance
        const string Style="Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize";
        static int Theme(string name){using(var k=Registry.CurrentUser.OpenSubKey(Style)){object v=k==null?null:k.GetValue(name);return v is int?(int)v:1;}}
        static void Theme(string name,bool on){using(var k=Registry.CurrentUser.CreateSubKey(Style))k.SetValue(name,on?1:0,RegistryValueKind.DWord);}
        // The taskbar stays dark: it lets the dark background through, and black signs on it could not be read.
        public static bool Dark{get{return Theme("AppsUseLightTheme")==0;}set{Theme("AppsUseLightTheme",!value);Theme("SystemUsesLightTheme",false);Desk.Refresh();}}
        public static bool Clear{get{return Theme("EnableTransparency")==1;}set{Theme("EnableTransparency",value);Desk.Refresh();}}

        // ---- safety and updates, only read
        static object Call(object o,string name,BindingFlags how,params object[] values){return o.GetType().InvokeMember(name,how,null,o,values);}
        public static string Guard(out bool on){
            on=false;string name=null;using(var list=new ManagementObjectSearcher("root\\SecurityCenter2","SELECT displayName,productState FROM AntiVirusProduct"))foreach(ManagementBaseObject o in list.Get())using(o){bool lit=(Convert.ToInt64(o["productState"])>>12&15)==1;if(name==null||lit&&!on){name=Convert.ToString(o["displayName"]);on=lit;}}return name;
        }
        public static bool Wall(){object f=Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2"));try{int now=Convert.ToInt32(Call(f,"CurrentProfileTypes",BindingFlags.GetProperty));foreach(int p in new[]{1,2,4})if((now&p)!=0&&!Convert.ToBoolean(Call(f,"FirewallEnabled",BindingFlags.GetProperty,p)))return false;return true;}finally{Marshal.ReleaseComObject(f);}}
        public static DateTime Searched(){object u=Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.AutoUpdate"));try{object r=Call(u,"Results",BindingFlags.GetProperty),t=r==null?null:Call(r,"LastSearchSuccessDate",BindingFlags.GetProperty);return t is DateTime?DateTime.SpecifyKind((DateTime)t,DateTimeKind.Utc).ToLocalTime():DateTime.MinValue;}finally{Marshal.ReleaseComObject(u);}}
        public static bool Restart(){using(var pc=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))using(var k=pc.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\WindowsUpdate\\Auto Update\\RebootRequired"))return k!=null;}
        public static string Windows(){using(var pc=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))using(var k=pc.OpenSubKey("SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion"))return k==null?"":k.GetValue("DisplayVersion")+", Build "+k.GetValue("CurrentBuild")+"."+k.GetValue("UBR");}

        // Only reads, so it can run on every PC.
        public static string Test(){
            var bad=new List<string>();if(Marshal.SizeOf(typeof(Mode))!=220)bad.Add("Bildschirm-Daten "+Marshal.SizeOf(typeof(Mode)));if(IntPtr.Size==8&&Marshal.SizeOf(typeof(Physical))!=264)bad.Add("Monitor-Daten "+Marshal.SizeOf(typeof(Physical)));
            int now,best;var list=Scales(-1,0,2,out now,out best);if(list==null||now!=125||best!=125||list.Length!=4||list[3]!=175)bad.Add("Größen");list=Scales(0,1,3,out now,out best);if(list==null||now!=125||best!=100||list.Length!=4)bad.Add("Größen ab 100");if(Scales(-20,0,2,out now,out best)!=null)bad.Add("Größen unsinnig");
            var all=new List<Mode>();foreach(string s in "1920 1080 60,1920 1080 144,1280 720 60,800 600 60,2560 1440 60".Split(',')){var p=s.Split(' ');all.Add(new Mode{W=uint.Parse(p[0]),H=uint.Parse(p[1]),Hz=uint.Parse(p[2]),Bits=32});}
            var sizes=Sizes(all,new Size(1920,1080));if(sizes.Count!=3||sizes[0].Width!=2560||sizes[2].Width!=1280)bad.Add("Auflösungen");var rates=Rates(all,new Size(1920,1080),60);if(rates.Count!=2||rates[0]!=144)bad.Add("Bildraten");
            var real=Modes();if(real.Count==0||!Fits(Now())||!Fits(real[0])||!Fits(real[real.Count/2]))bad.Add("Treiber nimmt Bildmodus nicht an");var odd=Now();odd.W=12345;if(Fits(odd))bad.Add("unmöglicher Bildmodus");
            for(int i=0;i<30;i++)all.Add(new Mode{W=(uint)(3000+i),H=2000,Hz=60,Bits=32});sizes=Sizes(all,new Size(1024,768));if(sizes.Count!=14||!sizes.Contains(new Size(1024,768)))bad.Add("lange Liste");return string.Join("; ",bad.ToArray());
        }
    }
}
