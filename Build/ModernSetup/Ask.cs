using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace DarkCrystal {
    // Questions that the quick search answers itself: time in other places, dates, translations, commands.
    static class Ask {
        static readonly CultureInfo german=CultureInfo.GetCultureInfo("de-DE");
        public static List<Search.Hit> All(string text,DateTime now){
            var list=new List<Search.Hit>();foreach(var h in new[]{Clock(text,now.ToUniversalTime()),Date(text,now),Talk.Answer(text)})if(h!=null)list.Add(h);list.AddRange(Commands.Find(text));return list;
        }
        static Search.Hit Copy(string name,string kind,string value){return new Search.Hit{Name=name,Kind=kind,Target="copy:"+value,Score=200};}

        const string places="tokio,japan=Tokyo;seoul,südkorea=Korea;peking,shanghai,hongkong,china=China;singapur,manila=Singapore;bangkok,thailand,hanoi,vietnam,jakarta=SE Asia;delhi,neu-delhi,mumbai,indien=India;dubai,abu dhabi=Arabian;istanbul,ankara,antalya,türkei=Turkey;moskau=Russian;kiew,ukraine,helsinki=FLE;athen,griechenland,bukarest=GTB;kairo,ägypten=Egypt;johannesburg,kapstadt,südafrika=South Africa;nairobi,kenia=E. Africa;lagos,nigeria=W. Central Africa;casablanca,marokko=Morocco;london,england,dublin,irland,lissabon,portugal=GMT;reykjavik,island=Greenwich;berlin,deutschland,wien,österreich,zürich,schweiz,rom,italien,amsterdam,stockholm=W. Europe;paris,frankreich,madrid,spanien,mallorca,brüssel=Romance;warschau,polen,zagreb,kroatien=Central European;prag,budapest,belgrad=Central Europe;new york,washington,miami,florida,boston,toronto,atlanta=Eastern;chicago,houston,dallas,texas=Central;denver=Mountain;phoenix=US Mountain;los angeles,san francisco,las vegas,seattle,kalifornien=Pacific;anchorage,alaska=Alaskan;honolulu,hawaii=Hawaiian;bogota,kolumbien,lima,peru=SA Pacific;santiago,chile=Pacific SA;buenos aires,argentinien=Argentina;sao paulo,rio,rio de janeiro=E. South America;sydney,melbourne,canberra=AUS Eastern;brisbane=E. Australia;perth=W. Australia;adelaide=Cen. Australia;auckland,neuseeland=New Zealand;tel aviv,jerusalem,israel=Israel;riad,saudi-arabien,bagdad=Arab;teheran,iran=Iran;karatschi,pakistan=Pakistan;dhaka,bangladesch=Bangladesh;kathmandu,nepal=Nepal";
        static readonly Dictionary<string,string> zones=Zones();
        static Dictionary<string,string> Zones(){var d=new Dictionary<string,string>();foreach(string p in places.Split(';')){var s=p.Split('=');foreach(string n in s[0].Split(','))d[n]=s[1]+" Standard Time";}return d;}
        public static Search.Hit Clock(string text,DateTime utc){
            text=text.Trim().ToLowerInvariant();var m=Regex.Match(text,@"^(?:uhrzeit|zeit|wie sp(?:ä|ae)t(?: ist es)?|wie viel uhr(?: ist es)?)\s+(?:in\s+)?(.{3,})$");if(!m.Success)m=Regex.Match(text,@"^(.{3,}?)\s+(?:uhrzeit|zeit)$");if(!m.Success)return null;
            string name=m.Groups[1].Value.TrimEnd('?',' '),zone;if(!zones.TryGetValue(name,out zone)){name=null;foreach(string k in zones.Keys)if(k.StartsWith(m.Groups[1].Value)&&(name==null||k.Length<name.Length))name=k;if(name==null)return null;zone=zones[name];}
            try{
                var there=TimeZoneInfo.ConvertTimeFromUtc(utc,TimeZoneInfo.FindSystemTimeZoneById(zone));var here=TimeZoneInfo.ConvertTimeFromUtc(utc,TimeZoneInfo.Local);double diff=(there-here).TotalHours;
                string day=there.Date>here.Date?", morgen":there.Date<here.Date?", gestern":"";return Copy(german.TextInfo.ToTitleCase(name).Replace(" De "," de ")+": "+there.ToString("HH:mm")+" Uhr"+day,Math.Abs(diff)<.01?"Gleiche Zeit":Math.Abs(diff).ToString("0.##",german)+" Std. "+(diff>0?"später":"früher"),there.ToString("HH:mm"));
            }catch(TimeZoneNotFoundException){return null;}catch(InvalidTimeZoneException){return null;}
        }

        static readonly string[] months={"jan","feb","mär","apr","mai","jun","jul","aug","sep","okt","nov","dez"};
        static DateTime Easter(int y){int a=y%19,b=y/100,c=y%100,d=b/4,e=b%4,f=(b+8)/25,g=(b-f+1)/3,h=(19*a+b-d-g+15)%30,i=c/4,k=c%4,l=(32+2*e+2*i-h-k)%7,m=(a+11*h+22*l)/451,n=h+l-7*m+114;return new DateTime(y,n/31,n%31+1);}
        // way: 1 the next such day, -1 the last one, 0 this year. "bare" allows a day without year only with a dot or a month name.
        static bool Day(string text,DateTime today,int way,out DateTime day){
            day=today;text=text.Trim().TrimEnd('?').Trim();if(text=="heute")return true;if(text=="morgen"){day=today.AddDays(1);return true;}if(text=="gestern"){day=today.AddDays(-1);return true;}
            Func<int,DateTime?> make=null;var fixedDays=new Dictionary<string,int[]>{{"weihnachten",new[]{24,12}},{"heiligabend",new[]{24,12}},{"silvester",new[]{31,12}},{"neujahr",new[]{1,1}},{"halloween",new[]{31,10}},{"nikolaus",new[]{6,12}},{"valentinstag",new[]{14,2}}};
            var year=Regex.Match(text,@"^(ostern|weihnachten|heiligabend|silvester|neujahr|halloween|nikolaus|valentinstag)(?:\s+(\d{4}))?$");int y=0,d,mo;
            if(year.Success){string n=year.Groups[1].Value;if(year.Groups[2].Success)y=int.Parse(year.Groups[2].Value);if(n=="ostern")make=delegate(int j){return Easter(j);};else{var f=fixedDays[n];make=delegate(int j){return new DateTime(j,f[1],f[0]);};}}
            else{
                var m=Regex.Match(text,@"^(\d{1,2})\.\s*(\d{1,2})(?:\.\s*(\d{4}|\d{2})?)?$");if(m.Success){d=int.Parse(m.Groups[1].Value);mo=int.Parse(m.Groups[2].Value);if(m.Groups[3].Success){y=int.Parse(m.Groups[3].Value);if(y<100)y+=y>(today.Year+20)%100?1900:2000;}}
                else{m=Regex.Match(text,@"^(\d{1,2})\.?\s*([a-zä]{3,9})\.?(?:\s+(\d{4}))?$");if(!m.Success)return false;d=int.Parse(m.Groups[1].Value);string w=m.Groups[2].Value.Replace("mae","mär").Replace("mrz","mär");mo=0;for(int i=0;i<12;i++)if(w.StartsWith(months[i])&&german.DateTimeFormat.GetMonthName(i+1).ToLower(german).StartsWith(w)||w=="sept"&&i==8)mo=i+1;if(m.Groups[3].Success)y=int.Parse(m.Groups[3].Value);}
                if(mo<1||mo>12||d<1)return false;make=delegate(int j){return d<=DateTime.DaysInMonth(j,mo)?new DateTime(j,mo,d):(DateTime?)null;};
            }
            if(y>0){if(y<1600||y>2999)return false;var r=make(y);if(!r.HasValue)return false;day=r.Value;return true;}
            for(int i=0;i<9;i++){var r=make(today.Year+(way<0?-i:i));if(r.HasValue&&(way==0||way>0&&r.Value>=today||way<0&&r.Value<=today)){day=r.Value;return true;}}return false;
        }
        static int Week(DateTime d){d=d.AddDays(3-((int)d.DayOfWeek+6)%7);return (d.DayOfYear-1)/7+1;}
        static string Long(DateTime d){return d.ToString("dddd, d. MMMM yyyy",german);}
        static string Count(int n){return n.ToString("#,0",german)+(n==1?" Tag":" Tage");}
        static string Weeks(int n){return n<14?"":n/7+" Wo."+(n%7>0?" "+n%7+(n%7==1?" Tag":" Tage"):"");}
        public static Search.Hit Date(string text,DateTime now){
            text=text.Trim().ToLowerInvariant();DateTime today=now.Date,a,b;Match m;
            m=Regex.Match(text,@"^(?:wie viele\s+)?tage\s+(?:noch\s+)?bis\s+(?:zum\s+|zu\s+)?(.+)$");if(m.Success){if(!Day(m.Groups[1].Value,today,1,out a))return null;int n=(a-today).Days;return Copy(n<0?Count(-n)+" seit "+Long(a):"Noch "+Count(n)+" bis "+Long(a),Weeks(Math.Abs(n)),Math.Abs(n).ToString());}
            m=Regex.Match(text,@"^(?:wie viele\s+)?tage\s+seit\s+(?:dem\s+)?(.+)$");if(m.Success){if(!Day(m.Groups[1].Value,today,-1,out a)||a>today)return null;int n=(today-a).Days,full=(today.Year-a.Year)*12+today.Month-a.Month-(today.Day<a.Day?1:0);return Copy(Count(n)+" seit "+Long(a),full<12?Weeks(n):full/12+(full<24?" Jahr":" Jahre")+(full%12>0?" "+full%12+" Mon.":""),n.ToString());}
            m=Regex.Match(text,@"^tage\s+(?:von|vom|zwischen)\s+(.+?)\s+(?:bis|und)\s+(?:zum\s+)?(.+)$");if(m.Success){if(!Day(m.Groups[1].Value,today,0,out a)||!Day(m.Groups[2].Value,a,1,out b))return null;int n=Math.Abs((b-a).Days);return Copy(Count(n)+" von "+a.ToString("d.M.yyyy")+" bis "+b.ToString("d.M.yyyy"),Weeks(n),n.ToString());}
            m=Regex.Match(text,@"^(in|vor|heute\s*\+|heute\s*-)\s*(\d{1,5})\s*(tag|tage|tagen|woche|wochen|monat|monate|monaten|jahr|jahre|jahren)$");
            if(m.Success){int n=int.Parse(m.Groups[2].Value);if(m.Groups[1].Value=="vor"||m.Groups[1].Value.EndsWith("-"))n=-n;string u=m.Groups[3].Value;try{a=u[0]=='t'?today.AddDays(n):u[0]=='w'?today.AddDays(7.0*n):u[0]=='m'?today.AddMonths(n):today.AddYears(n);}catch(ArgumentOutOfRangeException){return null;}return Copy(Long(a),"KW "+Week(a),a.ToString("dd.MM.yyyy"));}
            m=Regex.Match(text,@"^(?:kw|kalenderwoche)(?:\s+(\d{1,2})(?:\s+(\d{4}))?)?$");
            if(m.Success){if(!m.Groups[1].Success)return Copy("Heute ist Kalenderwoche "+Week(today),today.ToString("d.M.yyyy"),Week(today).ToString());int w=int.Parse(m.Groups[1].Value),y=m.Groups[2].Success?int.Parse(m.Groups[2].Value):today.AddDays(3-((int)today.DayOfWeek+6)%7).Year;if(w<1||y<1600||y>2999)return null;a=new DateTime(y,1,4);a=a.AddDays(-((int)a.DayOfWeek+6)%7+7*(w-1));if(Week(a)!=w)return null;return Copy("KW "+w+": "+a.ToString("d. MMMM",german)+" bis "+a.AddDays(6).ToString("d. MMMM yyyy",german),"Montag bis Sonntag",a.ToString("dd.MM.yyyy"));}
            if((Regex.IsMatch(text,@"^\d{1,2}\.\s*(\d{1,2}\.(\s*\d{2,4})?|[a-zä]{3,9}\.?(\s+\d{4})?)$")||text=="ostern"||text=="heute")&&Day(text,today,1,out a)){int n=(a-today).Days;return Copy(Long(a),n==0?"KW "+Week(a):n>0?"in "+Count(n)+(n>1?"n":""):"vor "+Count(-n)+(n<-1?"n":""),a.ToString("dd.MM.yyyy"));}
            return null;
        }

        public static string Test(){
            var bad=new List<string>();var now=new DateTime(2026,12,26,15,0,0);Action<string,string> day=delegate(string q,string w){var h=Date(q,now);string r=h==null?null:h.Target.Substring(5);if(r!=w)bad.Add(q+" -> "+(r??"nichts"));};
            day("tage bis 1. august","218");day("Tage bis 24.12.","363");day("tage bis silvester","5");day("tage bis ostern","92");day("tage seit 1.1.2026","359");day("tage seit 24.12.","2");day("tage von 1.3. bis 5.4.","35");day("tage von 28.2.2028 bis 1.3.2028","2");day("in 3 wochen","16.01.2027");day("vor 10 tagen","16.12.2026");day("heute + 1 monat","26.01.2027");day("kw","52");day("kw 1 2027","04.01.2027");day("kw 53 2026","28.12.2026");day("kw 53 2027",null);day("29.2.","29.02.2028");day("3. mai 2027","03.05.2027");day("31.2.2027",null);day("1. mär","01.03.2027");day("12.5",null);day("3. marsch",null);day("mai",null);day("steam",null);
            foreach(string z in zones.Values)try{TimeZoneInfo.FindSystemTimeZoneById(z);}catch(TimeZoneNotFoundException){bad.Add("Zone fehlt: "+z);}
            var utc=new DateTime(2026,12,26,14,0,0,DateTimeKind.Utc);foreach(string q in "uhrzeit tokio=23:00|new york zeit=09:00|wie spät ist es in indien?=19:30|uhrzeit sydn=01:00|uhrzeit xyz=|spielzeit=".Split('|')){var p=q.Split('=');var h=Clock(p[0],utc);if((h==null?"":h.Target.Substring(5))!=p[1])bad.Add(p[0]+" -> "+(h==null?"nichts":h.Name));}
            foreach(string q in "Haus auf englisch=de|en|Haus;übersetze Guten Morgen=de|en|Guten Morgen;was heißt butterfly auf deutsch=Autodetect|de|butterfly;Danke ins Spanische=de|es|Danke;5 km in meilen=;Bilder auf dem Handy=".Split(';')){int i=q.IndexOf('=');var h=Talk.Answer(q.Substring(0,i));if((h==null?"":h.Target.Substring(4))!=q.Substring(i+1))bad.Add(q+" -> "+(h==null?"nichts":h.Target));}
            if(Talk.Read("{\"responseData\":{\"translatedText\":\"Tom &amp; Eva\"},\"responseStatus\":200}")!="Tom & Eva"||Talk.Read("{\"responseData\":{\"translatedText\":\"LIMIT\"},\"responseStatus\":\"429\"}")!=null)bad.Add("Antwort lesen");
            var c=Commands.Find("neust");if(c.Count!=1||c[0].Target!="cmd:restart"||Commands.Question("cmd:restart")==null||Commands.Question("cmd:lock")!=null||Commands.Find("st").Count==0||Commands.Find("a").Count!=0)bad.Add("Befehle");
            return string.Join("; ",bad.ToArray());
        }
    }

    // Sends the words to MyMemory (translated.net), but only after Enter was pressed on the entry.
    static class Talk {
        static readonly Dictionary<string,string> codes=Codes();static readonly Dictionary<string,string> known=new Dictionary<string,string>();
        static Dictionary<string,string> Codes(){var d=new Dictionary<string,string>();foreach(string p in "englisch=en,deutsch=de,französisch=fr,spanisch=es,italienisch=it,portugiesisch=pt,niederländisch=nl,polnisch=pl,türkisch=tr,russisch=ru,ukrainisch=uk,tschechisch=cs,schwedisch=sv,dänisch=da,norwegisch=no,finnisch=fi,ungarisch=hu,rumänisch=ro,kroatisch=hr,griechisch=el,arabisch=ar,japanisch=ja,koreanisch=ko,chinesisch=zh-CN,latein=la".Split(',')){var s=p.Split('=');d[s[0]]=s[1];}return d;}
        public static Search.Hit Answer(string text){
            text=text.Trim();string word,to="en",name="englisch";var m=Regex.Match(text,@"^(?:(?:übersetze|übersetz|was hei(?:ß|ss)t)\s+)?(.+?)\s+(?:auf|ins?)\s+([a-zäöü]+?)e?\??$",RegexOptions.IgnoreCase);
            if(m.Success&&codes.ContainsKey(m.Groups[2].Value.ToLowerInvariant())){word=m.Groups[1].Value;name=m.Groups[2].Value.ToLowerInvariant();to=codes[name];}
            else{m=Regex.Match(text,@"^(?:übersetze|übersetz)\s+(.{2,})$",RegexOptions.IgnoreCase);if(!m.Success)return null;word=m.Groups[1].Value;}
            string key=(to=="de"?"Autodetect":"de")+"|"+to+"|"+word,found;bool done;lock(known)done=known.TryGetValue(key,out found);
            if(done&&found=="…")return new Search.Hit{Name="Wird übersetzt …",Kind="",Target="",Score=200};if(done&&found!=null)return new Search.Hit{Name=found,Kind="Eingabe kopiert es",Target="copy:"+found,Score=200};
            return new Search.Hit{Name=done?"Übersetzung nicht erreichbar, noch einmal?":"„"+word+"“ auf "+char.ToUpper(name[0])+name.Substring(1),Kind="Eingabe übersetzt",Target="say:"+key,Score=200};
        }
        public static string Read(string json){
            try{var d=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);if(Convert.ToString(d["responseStatus"])!="200")return null;string t=WebUtility.HtmlDecode(Convert.ToString(((Dictionary<string,object>)d["responseData"])["translatedText"])).Trim();return t.Length==0?null:t;}
            catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}catch(KeyNotFoundException){return null;}catch(InvalidCastException){return null;}
        }
        public static string Fetch(string key){
            var p=key.Split(new[]{'|'},3);ServicePointManager.SecurityProtocol|=(SecurityProtocolType)3072;var r=(HttpWebRequest)WebRequest.Create("https://api.mymemory.translated.net/get?q="+Uri.EscapeDataString(p[2])+"&langpair="+p[0]+"%7C"+p[1]);r.Timeout=r.ReadWriteTimeout=8000;r.UserAgent="Translate/1.0";
            using(var a=r.GetResponse())using(var s=new StreamReader(a.GetResponseStream(),Encoding.UTF8)){var b=new char[200000];int n=s.ReadBlock(b,0,b.Length);return Read(new string(b,0,n));}
        }
        public static void Start(string key,Action done){
            lock(known)known[key]="…";ThreadPool.QueueUserWorkItem(delegate{string t=null;try{t=Fetch(key);}catch(Exception ex){Note.Log("Übersetzen: "+ex.Message);}lock(known)known[key]=t;done();});
        }
    }

    static class Commands {
        [DllImport("user32.dll")] static extern bool LockWorkStation();
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,uint message,IntPtr w,IntPtr l);
        // id | title | further words | question (empty: runs at once)
        static readonly string[] list={"off|Herunterfahren|ausschalten,pc aus,shutdown|PC wirklich ausschalten?","restart|Neu starten|neustart,neustarten,restart|PC wirklich neu starten?","logoff|Abmelden|ausloggen|Wirklich abmelden?","lock|PC sperren|sperren|","sleep|Energie sparen|standby,schlafen,ruhezustand|","screen|Bildschirm ausschalten|monitor aus|","mute|Ton aus oder an|stumm,lautlos|","bin|Papierkorb leeren|müll|Papierkorb endgültig leeren?",
            "panel|Crystal OS öffnen|kontrollcenter,einstellungen crystal|","settings|Einstellungen öffnen|optionen,systemsteuerung|","mixer|Lautstärke-Mischer|mixer|","speed|Internet-Tempo messen|speedtest,geschwindigkeit|","remove|Programme deinstallieren|entfernen|","twins|Doppelte Dateien finden|duplikate|","shred|Dateien sicher löschen|schreddern,vernichten|","fonts|Schriftart für Windows|schrift,font|","disks|Festplatten prüfen|smart|"};
        public static List<Search.Hit> Find(string text){
            var hits=new List<Search.Hit>();text=text.Trim();if(text.Length<2)return hits;
            foreach(string line in list){var p=line.Split('|');int best=Search.Rate(p[1],text);foreach(string w in p[2].Split(','))best=Math.Max(best,w.StartsWith(text,StringComparison.CurrentCultureIgnoreCase)?70:0);if(best>=60)hits.Add(new Search.Hit{Name=p[1],Kind="Befehl",Target="cmd:"+p[0],Score=best});}
            return hits;
        }
        public static string Question(string target){foreach(string line in list){var p=line.Split('|');if("cmd:"+p[0]==target)return p[3].Length>0?p[3]+" Noch einmal Enter":null;}return null;}
        public static void Run(string target,IntPtr window){
            switch(target.Substring(4)){
                case "off":System("/s /t 0");break;case "restart":System("/r /t 0");break;case "logoff":System("/l");break;case "lock":LockWorkStation();break;case "sleep":Application.SetSuspendState(PowerState.Suspend,false,false);break;
                case "screen":var t=new System.Windows.Forms.Timer{Interval=700};t.Tick+=delegate{t.Dispose();PostMessage(window,0x112,new IntPtr(0xF170),new IntPtr(2));};t.Start();break; // the released Enter key would wake it at once
                case "mute":float level;bool mute;if(Volume.Read(out level,out mute))Volume.Write(level,!mute);break;case "bin":Freshen.EmptyBin();break;
                case "panel":Process.Start(new ProcessStartInfo(Path.Combine(Desk.Folder,"CrystalPanel.exe")){UseShellExecute=false});break;
                case "settings":if(!Settings.Take("ms-settings:"))Settings.Windows("ms-settings:");break;case "mixer":Front(new MixerWindow(false));break;case "speed":Front(new SpeedWindow(-1));break;case "remove":Front(new UninstallWindow(-1));break;case "twins":Front(new TwinWindow());break;case "shred":Front(new ShredWindow(null));break;case "fonts":Front(new FontWindow(null));break;case "disks":Health.Check(true);break;
            }
        }
        static void Front(Form f){f.Show();f.Activate();}
        static void System(string arguments){Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"shutdown.exe"),arguments){UseShellExecute=false,CreateNoWindow=true});}
    }

    // The list that Windows itself keeps of files and folders opened last. Links to things that are gone are left out.
    static class Recent {
        public static List<Search.Hit> Read(string folder,int most){
            var list=new List<Search.Hit>();if(!Directory.Exists(folder))return list;var files=new DirectoryInfo(folder).GetFiles("*.lnk");Array.Sort(files,delegate(FileInfo a,FileInfo b){return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);});
            object shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));int looked=0;
            foreach(var f in files){
                if(list.Count>=most||looked++>120)break;string target="";try{object l=shell.GetType().InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{f.FullName});target=Convert.ToString(l.GetType().InvokeMember("TargetPath",System.Reflection.BindingFlags.GetProperty,null,l,null));}catch(System.Reflection.TargetInvocationException){}
                if(target.Length<4||target.StartsWith("\\\\")||list.Exists(delegate(Search.Hit h){return string.Equals(h.Target,target,StringComparison.OrdinalIgnoreCase);}))continue;bool dir=Directory.Exists(target);if(!dir&&!File.Exists(target))continue; // network places could be slow to answer
                list.Add(new Search.Hit{Name=Path.GetFileName(target),Kind=(dir?"Ordner, ":"")+When(f.LastWriteTime),Target=target});
            }
            return list;
        }
        static string When(DateTime t){int d=(DateTime.Today-t.Date).Days;return d<=0?t.ToString("HH:mm")+" Uhr":d==1?"gestern":d<7?"vor "+d+" Tagen":t.ToString("d.M.yyyy");}
        public static bool Test(string folder){
            Directory.CreateDirectory(folder);object shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));Action<string,string,int> link=delegate(string name,string target,int age){string f=folder+"\\"+name+".lnk";object l=shell.GetType().InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{f});l.GetType().InvokeMember("TargetPath",System.Reflection.BindingFlags.SetProperty,null,l,new object[]{target});l.GetType().InvokeMember("Save",System.Reflection.BindingFlags.InvokeMethod,null,l,null);File.SetLastWriteTime(f,DateTime.Now.AddDays(-age));};
            File.WriteAllText(folder+"\\Brief.txt","x");Directory.CreateDirectory(folder+"\\Fotos");link("a",folder+"\\Brief.txt",1);link("b",folder+"\\Fotos",0);link("c",folder+"\\Weg.txt",0);link("d",folder+"\\Brief.txt",3);var r=Read(folder,8);return r.Count==2&&r[0].Name=="Fotos"&&r[0].Kind.StartsWith("Ordner")&&r[1].Name=="Brief.txt"&&r[1].Kind=="gestern";
        }
    }
}
