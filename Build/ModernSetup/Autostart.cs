using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace DarkCrystal {
    // Programs that start with Windows. Uses the same switch as the Task Manager, so nothing is ever deleted.
    sealed class StartItem {
        const string Cv="Software\\Microsoft\\Windows\\CurrentVersion\\",Approved=Cv+"Explorer\\StartupApproved\\";
        public string Name,Title,Note,Kind;public bool Machine,On; // Kind: Run, Run32 or StartupFolder
        public static List<StartItem> Read(){using(var pc=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))return Read(Registry.CurrentUser,pc,Environment.GetFolderPath(Environment.SpecialFolder.Startup),Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup));}
        public static List<StartItem> Read(RegistryKey user,RegistryKey pc,string userFolder,string pcFolder){
            var list=new List<StartItem>();
            AddKey(list,user,Cv+"Run","Run",false);AddKey(list,pc,Cv+"Run","Run",true);AddKey(list,pc,"Software\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Run","Run32",true);
            AddFolder(list,user,userFolder,false);AddFolder(list,pc,pcFolder,true);
            list.Sort(delegate(StartItem a,StartItem b){return string.Compare(a.Title,b.Title,StringComparison.CurrentCultureIgnoreCase);});return list;
        }
        static void AddKey(List<StartItem> list,RegistryKey root,string path,string kind,bool machine){
            using(var k=root.OpenSubKey(path)){
                if(k==null)return;
                foreach(string name in k.GetValueNames()){
                    if(name.Length==0||name=="SecurityHealth")continue; // the icon of the virus protection stays
                    list.Add(Make(root,name,Exe(Convert.ToString(k.GetValue(name))),kind,machine));
                }
            }
        }
        static void AddFolder(List<StartItem> list,RegistryKey root,string folder,bool machine){
            if(string.IsNullOrEmpty(folder)||!Directory.Exists(folder))return;
            foreach(string file in Directory.GetFiles(folder))if(!file.EndsWith("desktop.ini",StringComparison.OrdinalIgnoreCase))list.Add(Make(root,Path.GetFileName(file),"","StartupFolder",machine));
        }
        static StartItem Make(RegistryKey root,string name,string exe,string kind,bool machine){
            var i=new StartItem{Name=name,Kind=kind,Machine=machine,On=State(root,kind,name),Title=kind=="StartupFolder"?Path.GetFileNameWithoutExtension(name):name,Note=""};
            try{if(exe.Length>0&&File.Exists(exe)){var v=FileVersionInfo.GetVersionInfo(exe);string product=(v.ProductName??"").Trim();if((name.Length>28||name.IndexOf('_')>=0)&&product.Length>0)i.Title=product;i.Note=(v.CompanyName??"").Trim();}}catch(IOException){}catch(UnauthorizedAccessException){}
            if(name=="CrystalOS"){i.Title="Crystal OS";i.Note="Startton, leuchtender Ring, Widget, Suche und Lautstärke";}
            if(machine)i.Note=(i.Note.Length>0?i.Note+", ":"")+"für alle Benutzer";else if(i.Note.Length==0)i.Note="Startet mit deiner Anmeldung";
            return i;
        }
        public static string Exe(string command){
            command=Environment.ExpandEnvironmentVariables(command).Trim();if(command.StartsWith("\"")){int end=command.IndexOf('"',1);return end>1?command.Substring(1,end-1):"";}
            int at=command.IndexOf(".exe",StringComparison.OrdinalIgnoreCase);return at>0?command.Substring(0,at+4):"";
        }
        static bool State(RegistryKey root,string kind,string name){using(var k=root.OpenSubKey(Approved+kind)){var v=k==null?null:k.GetValue(name) as byte[];return v==null||v.Length==0||(v[0]&1)==0;}}
        public static void Set(RegistryKey root,string kind,string name,bool on){
            var v=new byte[12];v[0]=(byte)(on?2:3);if(!on)Array.Copy(BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()),0,v,4,8);
            using(var k=root.CreateSubKey(Approved+kind))k.SetValue(name,v,RegistryValueKind.Binary);
        }
        // Entries for all users need administrator rights: this program starts itself once with the question of Windows.
        public string Switch(bool on){
            try{
                if(!Machine){Set(Registry.CurrentUser,Kind,Name,on);return null;}
                var info=new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath,"--autostart "+Kind+" "+(on?"on":"off")+" "+Convert.ToBase64String(Encoding.UTF8.GetBytes(Name))){UseShellExecute=true,Verb="runas"};
                using(var p=Process.Start(info)){p.WaitForExit();return p.ExitCode==0?null:"Das ließ sich nicht umstellen (Code "+p.ExitCode+").";}
            }catch(Win32Exception ex){return ex.Message;}catch(UnauthorizedAccessException ex){return ex.Message;}
        }
        public static int Elevated(string[] args){
            if(args.Length!=4||args[2]!="on"&&args[2]!="off")return 2;string name;try{name=Encoding.UTF8.GetString(Convert.FromBase64String(args[3]));}catch(FormatException){return 2;}
            if(!Read().Exists(delegate(StartItem i){return i.Machine&&i.Kind==args[1]&&i.Name==name;}))return 3; // only entries that really exist
            try{using(var pc=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))Set(pc,args[1],name,args[2]=="on");return 0;}catch(UnauthorizedAccessException){return 5;}catch(System.Security.SecurityException){return 5;}
        }
        // Works on a throwaway key and folder.
        public static bool Test(string folder){
            string path="Software\\CrystalOS-Test-"+Guid.NewGuid().ToString("N");Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"Musik.lnk"),"x");File.WriteAllText(Path.Combine(folder,"desktop.ini"),"x");
            try{
                using(var user=Registry.CurrentUser.CreateSubKey(path+"\\User"))using(var pc=Registry.CurrentUser.CreateSubKey(path+"\\PC")){
                    using(var k=user.CreateSubKey(Cv+"Run"))k.SetValue("Steam","\"C:\\X Y\\steam.exe\" -silent");using(var k=pc.CreateSubKey(Cv+"Run")){k.SetValue("SecurityHealth","x");k.SetValue("Treiber","C:\\t.exe /b");}
                    Set(user,"Run","Steam",false);var a=Read(user,pc,folder,null);bool off=a.Count==3&&!a.Find(delegate(StartItem i){return i.Name=="Steam";}).On&&a.Find(delegate(StartItem i){return i.Name=="Musik.lnk";}).On&&a.Find(delegate(StartItem i){return i.Name=="Treiber";}).Machine;
                    Set(user,"Run","Steam",true);Set(user,"StartupFolder","Musik.lnk",false);var b=Read(user,pc,folder,null);
                    using(var k=user.OpenSubKey(Cv+"Run"))return off&&b.Find(delegate(StartItem i){return i.Name=="Steam";}).On&&!b.Find(delegate(StartItem i){return i.Name=="Musik.lnk";}).On&&k.GetValue("Steam")!=null&&Exe("\"C:\\X Y\\steam.exe\" -silent")=="C:\\X Y\\steam.exe"&&Exe("C:\\t.exe /b")=="C:\\t.exe";
                }
            }finally{Registry.CurrentUser.DeleteSubKeyTree(path,false);}
        }
    }
}
