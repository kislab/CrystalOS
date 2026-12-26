using System;
using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;

namespace DarkCrystal {
    // Switch for the own Windhawk mod "Crystal OS Explorer". It changes the same value as the switch in Windhawk,
    // so both always show the same. Windhawk applies it at once; nothing is installed or removed.
    static class ExplorerStyle {
        const string Mods="SOFTWARE\\Windhawk\\Engine\\Mods\\",Own="local@crystal-os-explorer";
        // These two style the same parts, so switching the own one on switches them off.
        static readonly string[] others={"windows-11-file-explorer-styler","translucent-windows"};
        static RegistryKey Pc(){return RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64);}
        // 1 on, 0 off, -1 not installed
        public static int State(){using(var pc=Pc())return State(pc);}
        public static int State(RegistryKey root){
            using(var k=root.OpenSubKey(Mods+Own)){if(k==null||Convert.ToString(k.GetValue("LibraryFileName")).Length==0)return -1;object off=k.GetValue("Disabled");return off is int&&(int)off!=0?0:1;}
        }
        static void Put(RegistryKey root,string id,bool on){using(var k=root.OpenSubKey(Mods+id,true))if(k!=null)k.SetValue("Disabled",on?0:1,RegistryValueKind.DWord);}
        public static void Set(RegistryKey root,bool on){if(on)foreach(string id in others)Put(root,id,false);Put(root,Own,on);}
        public static string Switch(){
            int now=State();if(now<0)return "Windhawk ist nicht eingerichtet.";
            try{using(var p=Process.Start(new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath,"--explorer "+(now==1?"off":"on")){UseShellExecute=true,Verb="runas"})){p.WaitForExit();return p.ExitCode==0?null:"Das ließ sich nicht umstellen.";}}
            catch(Win32Exception ex){return ex.Message;}
        }
        public static int Elevated(string[] args){
            if(args.Length!=2||args[1]!="on"&&args[1]!="off")return 2;try{using(var pc=Pc()){if(State(pc)<0)return 3;Set(pc,args[1]=="on");return 0;}}catch(UnauthorizedAccessException){return 5;}catch(System.Security.SecurityException){return 5;}
        }
        public static bool Test(){
            string path="Software\\CrystalOS-Test-"+Guid.NewGuid().ToString("N");
            try{using(var root=Registry.CurrentUser.CreateSubKey(path)){
                bool none=State(root)==-1;foreach(string id in new[]{Own,others[0],others[1]})using(var k=root.CreateSubKey(Mods+id)){k.SetValue("LibraryFileName","x.dll");k.SetValue("Disabled",0);}
                bool on=State(root)==1;Set(root,false);bool off=State(root)==0;Set(root,true);bool alone=true;foreach(string id in others)using(var k=root.OpenSubKey(Mods+id))alone&=(int)k.GetValue("Disabled")==1;
                return none&&on&&off&&alone&&State(root)==1;
            }}finally{Registry.CurrentUser.DeleteSubKeyTree(path,false);}
        }
    }
}
