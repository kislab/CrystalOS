using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DarkCrystal {
    // Mouse pointer packs: readable names, small pictures, and choosing one for the own account.
    static class Pointers {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SystemParametersInfo(uint action,uint value,string text,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr LoadImage(IntPtr module,string name,uint type,int width,int height,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr LoadCursorFromFile(string name);
        [DllImport("user32.dll")] public static extern bool DestroyCursor(IntPtr cursor);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr target,int x,int y,IntPtr icon,int width,int height,uint step,IntPtr brush,uint flags);
        static readonly string[] roles={"Arrow","Help","AppStarting","Wait","Crosshair","IBeam","NWPen","No","SizeNS","SizeWE","SizeNWSE","SizeNESW","SizeAll","UpArrow","Hand","Pin","Person"};
        // Some packs carry the path of their description or unreadable characters in their name.
        public static string Show(string name){
            if(name.Contains("ÈÛÑÒ"))return "Lava";if(name.Contains("Ë®ÊÖ"))return "Matrose";
            int cut=name.IndexOf(" [",StringComparison.Ordinal);if(cut<1)return name.Replace('_',' ');
            string rest=name.Substring(cut);return name.Substring(0,cut)+(rest.Contains("_48.")?" 48":rest.Contains("HDPI")?" HD":" 2");
        }
        public static void Set(string name){
            string all;using(var k=Registry.CurrentUser.OpenSubKey("Control Panel\\Cursors\\Schemes"))all=k==null?null:k.GetValue(name) as string;
            if(all==null)throw new IOException("Mauszeiger-Paket ist nicht eingerichtet: "+name);string[] files=all.Split(',');
            using(var k=Registry.CurrentUser.CreateSubKey("Control Panel\\Cursors")){for(int i=0;i<roles.Length;i++)k.SetValue(roles[i],i<files.Length?files[i]:"",RegistryValueKind.ExpandString);k.SetValue("",name);k.SetValue("Scheme Source",1,RegistryValueKind.DWord);}
            if(!SystemParametersInfo(0x57,0,null,0))SystemParametersInfo(0x57,0,null,3);
        }
        // The files of a pack that is set up for this account: arrow, hand, waiting and text.
        public static string[] Sample(string name){
            string all;using(var k=Registry.CurrentUser.OpenSubKey("Control Panel\\Cursors\\Schemes"))all=k==null?null:k.GetValue(name) as string;
            var files=(all??"").Split(',');var some=new string[4];int[] at={0,14,3,5};for(int i=0;i<4;i++)if(at[i]<files.Length&&files[at[i]].Trim().Length>0)some[i]=Environment.ExpandEnvironmentVariables(files[at[i]].Trim().Trim('"'));return some;
        }
        // Several pointers side by side on the given ground; a missing one leaves its place empty.
        public static Bitmap Row(string[] files,int size,int gap,Color ground){
            var picture=new Bitmap(files.Length*(size+gap),size);
            using(var g=Graphics.FromImage(picture)){
                g.Clear(ground);IntPtr target=g.GetHdc();
                try{for(int i=0;i<files.Length;i++){if(files[i]==null||!File.Exists(files[i]))continue;IntPtr c=LoadImage(IntPtr.Zero,files[i],2,size,size,0x10);if(c==IntPtr.Zero)continue;DrawIconEx(target,i*(size+gap),0,c,size,size,0,IntPtr.Zero,3);DestroyCursor(c);}}
                finally{g.ReleaseHdc(target);}
            }
            return picture;
        }
        public static IntPtr Open(string file){return file!=null&&File.Exists(file)?LoadCursorFromFile(file):IntPtr.Zero;}
    }
}
