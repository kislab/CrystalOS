using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;

namespace DarkCrystal {
    // Load of the graphics card and what the network card transfers right now. Only counters of Windows are read, nothing is sent.
    static class Flow {
        [StructLayout(LayoutKind.Sequential)] struct Item{public IntPtr Name;public uint Status;uint pad;public double Value;}
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhOpenQuery(string source,IntPtr user,out IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhAddEnglishCounter(IntPtr query,string path,IntPtr user,out IntPtr counter);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(IntPtr counter,uint format,ref uint size,out uint count,IntPtr buffer);
        [DllImport("iphlpapi.dll")] static extern int GetBestInterface(uint address,out int index);
        static IntPtr query,counter;static int graphics=0,busy=0,turn=0; // graphics: 0 unknown, 1 there, -1 not reported
        static NetworkInterface card;static long lastDown,lastUp;static readonly Stopwatch clock=new Stopwatch();
        static int gpu=-1;static double down=-1,up=-1;
        public static int Gpu{get{return Volatile.Read(ref gpu);}}public static double Down{get{return Volatile.Read(ref down);}}public static double Up{get{return Volatile.Read(ref up);}}
        public static void Refresh(){if(Interlocked.Exchange(ref busy,1)==1)return;ThreadPool.QueueUserWorkItem(delegate{try{Read();}catch(Exception){Volatile.Write(ref down,-1);Volatile.Write(ref up,-1);card=null;}finally{Interlocked.Exchange(ref busy,0);}});}
        public static void Read(){Volatile.Write(ref gpu,ReadGpu());ReadNet();}
        // The same sum as in the Task Manager: all programs of one engine together, then the busiest engine.
        public static int Busiest(IEnumerable<KeyValuePair<string,double>> list){
            var sums=new Dictionary<string,double>();double best=-1;
            foreach(var one in list){int at=one.Key.IndexOf("luid",StringComparison.OrdinalIgnoreCase);if(at<0||double.IsNaN(one.Value))continue;string engine=one.Key.Substring(at);double sum;sums.TryGetValue(engine,out sum);sums[engine]=sum+=one.Value;best=Math.Max(best,sum);}
            return best<0?-1:(int)Math.Round(Math.Min(100,best));
        }
        // Every engine with the program that uses it, for the Task Manager.
        public static volatile List<KeyValuePair<string,double>> Engines;
        public static int Process(string engine){int id,end;if(!engine.StartsWith("pid_",StringComparison.OrdinalIgnoreCase)||(end=engine.IndexOf('_',4))<0||!int.TryParse(engine.Substring(4,end-4),out id))return 0;return id;}
        static int ReadGpu(){
            if(graphics<0)return -1;
            if(graphics==0){graphics=PdhOpenQuery(null,IntPtr.Zero,out query)==0&&PdhAddEnglishCounter(query,"\\GPU Engine(*)\\Utilization Percentage",IntPtr.Zero,out counter)==0?1:-1;if(graphics==1)PdhCollectQueryData(query);return -1;}
            if(PdhCollectQueryData(query)!=0)return -1;
            uint size=0,count;PdhGetFormattedCounterArray(counter,0x8200,ref size,out count,IntPtr.Zero);if(size==0||size>1<<24)return -1; // values above 100 stay as they are
            IntPtr memory=Marshal.AllocHGlobal((int)size);
            try{
                if(PdhGetFormattedCounterArray(counter,0x8200,ref size,out count,memory)!=0)return -1;
                var list=new List<KeyValuePair<string,double>>();int step=Marshal.SizeOf(typeof(Item));
                for(int i=0;i<count;i++){var item=(Item)Marshal.PtrToStructure(new IntPtr(memory.ToInt64()+i*step),typeof(Item));if(item.Status<=1)list.Add(new KeyValuePair<string,double>(Marshal.PtrToStringUni(item.Name),item.Value));}
                Engines=list;return Busiest(list);
            }finally{Marshal.FreeHGlobal(memory);}
        }
        // Only the card that leads to the internet. Virtual cards would count the same data twice.
        static NetworkInterface Card(){
            int index;if(GetBestInterface(0x08080808,out index)!=0)index=-1;NetworkInterface other=null;
            foreach(var n in NetworkInterface.GetAllNetworkInterfaces()){
                if(n.OperationalStatus!=OperationalStatus.Up||n.NetworkInterfaceType==NetworkInterfaceType.Loopback)continue;var p=n.GetIPProperties();
                if(index>=0&&n.Supports(NetworkInterfaceComponent.IPv4)&&p.GetIPv4Properties()!=null&&p.GetIPv4Properties().Index==index)return n;
                if(other==null&&p.GatewayAddresses.Count>0)other=n;
            }
            return other;
        }
        static void ReadNet(){
            if(card==null||turn++%10==0){var now=Card();if(now==null){card=null;Volatile.Write(ref down,-1);Volatile.Write(ref up,-1);return;}if(card==null||card.Id!=now.Id)clock.Reset();card=now;}
            var s=card.GetIPStatistics();long d=s.BytesReceived,u=s.BytesSent;double time=clock.Elapsed.TotalSeconds;
            if(clock.IsRunning&&time>.2&&d>=lastDown&&u>=lastUp){Volatile.Write(ref down,(d-lastDown)/time);Volatile.Write(ref up,(u-lastUp)/time);}
            else if(!clock.IsRunning){Volatile.Write(ref down,0);Volatile.Write(ref up,0);}
            lastDown=d;lastUp=u;clock.Restart();
        }
        public static string Text(double bytes){
            if(bytes<0)return "–";var german=CultureInfo.GetCultureInfo("de-DE");double k=bytes/1024;
            if(k<999.5)return Math.Round(k).ToString("0",german)+" KB/s";k/=1024;return k<999.5?k.ToString(k<99.95?"0.0":"0",german)+" MB/s":(k/1024).ToString("0.0",german)+" GB/s";
        }
    }
}