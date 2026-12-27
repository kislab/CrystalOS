using System;
using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;

namespace DarkCrystal {
    // Switch for the own Windhawk mod "Crystal OS Explorer". It changes the same value as the switch in Windhawk,
    // so both always show the same. The Explorer restarts for it, see Symbols.Without; nothing is installed or removed.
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
        public static void Renew(RegistryKey root,string library,string version){
            using(var k=root.OpenSubKey(Mods+Own,true)){k.SetValue("LibraryFileName",library);k.SetValue("Version",version);k.SetValue("SettingsChangeTime",(int)(DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds,RegistryValueKind.DWord);}
        }
        // The look belongs to the window of Windows 11. StartAllBack would show the old ribbon there.
        public static void Frame(RegistryKey user){using(var k=user.OpenSubKey("Software\\StartIsBack",true))if(k!=null)k.SetValue("FrameStyle",0,RegistryValueKind.DWord);}
        public static string Switch(){
            int now=State();if(now<0)return "Windhawk ist nicht eingerichtet.";
            try{using(var p=Process.Start(new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath,"--explorer "+(now==1?"off":"on")){UseShellExecute=true,Verb="runas"})){p.WaitForExit();if(p.ExitCode==4)return "Es wird gerade kopiert. Bitte danach noch einmal.";if(p.ExitCode!=0)return "Das ließ sich nicht umstellen.";if(now==0)Frame(Registry.CurrentUser);return null;}}
            catch(Win32Exception ex){return ex.Message;}
        }
        public static int Elevated(string[] args){
            bool renew=args.Length==4&&args[1]=="renew";if(!renew&&(args.Length!=2||args[1]!="on"&&args[1]!="off"))return 2;
            try{using(var pc=Pc()){
                if(State(pc)<0)return 3;
                // After an update: the new file of the mod, already copied by Install-WindhawkMods.ps1.
                Action change=delegate{if(renew)Renew(pc,args[2],args[3]);else Set(pc,args[1]=="on");};
                if(renew&&State(pc)==0){change();return 0;} // switched off, so it is not in the Explorer
                for(int i=0;renew&&i<60&&Symbols.Copying;i++)System.Threading.Thread.Sleep(1000);
                return Symbols.Without(change)?0:4;
            }}catch(UnauthorizedAccessException){return 5;}catch(System.Security.SecurityException){return 5;}
        }
        public static bool Test(){
            string path="Software\\CrystalOS-Test-"+Guid.NewGuid().ToString("N");
            try{using(var root=Registry.CurrentUser.CreateSubKey(path)){
                bool none=State(root)==-1;foreach(string id in new[]{Own,others[0],others[1]})using(var k=root.CreateSubKey(Mods+id)){k.SetValue("LibraryFileName","x.dll");k.SetValue("Disabled",0);}
                bool on=State(root)==1;Set(root,false);bool off=State(root)==0;Set(root,true);bool alone=true;foreach(string id in others)using(var k=root.OpenSubKey(Mods+id))alone&=(int)k.GetValue("Disabled")==1;
                Frame(root);bool missing=root.OpenSubKey("Software\\StartIsBack")==null;using(var k=root.CreateSubKey("Software\\StartIsBack"))k.SetValue("FrameStyle",1);Frame(root);bool frame;using(var k=root.OpenSubKey("Software\\StartIsBack"))frame=(int)k.GetValue("FrameStyle")==0;
                Renew(root,"y.dll","9.9");bool fresh;using(var k=root.OpenSubKey(Mods+Own))fresh=(string)k.GetValue("LibraryFileName")=="y.dll"&&(string)k.GetValue("Version")=="9.9";return none&&on&&off&&alone&&State(root)==1&&missing&&frame&&fresh;
            }}finally{Registry.CurrentUser.DeleteSubKeyTree(path,false);}
        }
    }
}
