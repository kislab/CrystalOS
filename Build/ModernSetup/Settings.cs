using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DarkCrystal {
    // Own window for the settings used most (draft 1: list on the left, search on top). What is not changed here opens the page of Windows.
    //   CrystalPanel.exe --settings [page]
    sealed class Settings : Form {
        public const string Name1="Crystal OS Einstellungen";
        enum Kind{Open,Toggle,Slide,Choice,Info}
        // What a row shows at this moment. It is read in the background.
        sealed class State{public Kind Kind;public bool On;public float Level;public string Text,Note;public List<string> Options;public int At=-1;}
        sealed class Row{
            public string Title,Note,Icon,Words="";public Page Page;public Func<State> Read;public Action<State> Set;public Action Go;public string Target="";public bool Ask; // Ask: goes back by itself unless it is confirmed
            public State Now;public float? Wanted;public bool Working;public State Sample;
        }
        sealed class Page{public string Title,Hint,Icon;public readonly List<Row> Rows=new List<Row>();}

        static State Tog(bool on){return new State{Kind=Kind.Toggle,On=on};}
        static State Slid(float level,string text){return new State{Kind=Kind.Slide,Level=level,Text=text};}
        static State Pick(List<string> options,int at){return new State{Kind=Kind.Choice,Options=options,At=at,Text=at>=0&&at<options.Count?options[at]:"Wählen"};}
        static State Link(string text){return new State{Kind=Kind.Open,Text=text};}
        static State Fact(string text){return new State{Kind=Kind.Info,Text=text};}
        static string Percent(float v){return Math.Round(v*100)+" %";}
        // The page of Windows on purpose; the gate below lets it pass for a moment.
        public static int Seconds{get{return (int)(DateTime.UtcNow-new DateTime(2026,1,1)).TotalSeconds;}}
        public static void Windows(string page){if(page.StartsWith("ms-settings:"))Desk.Set("SettingsPass",Seconds);Process.Start(new ProcessStartInfo(page){UseShellExecute=true});}
        static void Own(string arguments){Process.Start(new ProcessStartInfo(Application.ExecutablePath,arguments){UseShellExecute=false});}
        static void Tool(Form f){f.Show();f.Activate();}

        static readonly int[] minutes={1,2,3,5,10,15,20,30,45,60,120,180,300,0};
        static string Span(int m){return m==0?"Nie":m<60?m+(m==1?" Minute":" Minuten"):m%60==0?m/60+(m==60?" Stunde":" Stunden"):m/60+" Std. "+m%60+" Min.";}
        static State Idle(bool sleep){int now=Pc.Idle(sleep);var list=new List<string>();foreach(int m in minutes)list.Add(Span(m));var s=Pick(list,Array.IndexOf(minutes,now));if(s.At<0)s.Text=Span(now);s.Note=Pc.Battery?"Gilt für den Akkubetrieb":"Gilt für den Betrieb am Stromnetz";return s;}
        static State Devices(bool input){int now;var all=Pc.Sounders(input,out now);if(all.Count==0)return Fact("Keines gefunden");return Pick(all.ConvertAll(delegate(Pc.Sounder d){return d.Name;}),now);}
        static void Device(bool input,State s){int now;var all=Pc.Sounders(input,out now);var d=all.Find(delegate(Pc.Sounder x){return x.Name==s.Options[s.At];});if(d!=null)Pc.Sound(d.Id);}
        static State Air(bool blue){var on=Pc.Air(blue);return on==null?Fact("Nicht vorhanden"):Tog(on.Value);}
        static State Net(){
            foreach(var n in NetworkInterface.GetAllNetworkInterfaces()){
                if(n.OperationalStatus!=OperationalStatus.Up||n.NetworkInterfaceType==NetworkInterfaceType.Loopback||n.NetworkInterfaceType==NetworkInterfaceType.Tunnel)continue;var p=n.GetIPProperties();if(p.GatewayAddresses.Count==0)continue;
                string ip="";foreach(var a in p.UnicastAddresses)if(a.Address.AddressFamily==AddressFamily.InterNetwork)ip=a.Address.ToString();var s=Link("Verbunden");s.Note=(n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211?"Über WLAN":"Über Kabel")+(ip.Length>0?", Adresse "+ip:"");return s;
            }
            return Link("Getrennt");
        }
        static State Screens(){var now=Pc.Now();var here=new Size((int)now.W,(int)now.H);var all=Pc.Sizes(Pc.Modes(),here);var s=Pick(all.ConvertAll(delegate(Size z){return z.Width+" × "+z.Height;}),all.IndexOf(here));if(all.IndexOf(here)==0)s.Note="So scharf wie der Bildschirm kann";return s;}
        static State Hertz(){var now=Pc.Now();var all=Pc.Rates(Pc.Modes(),new Size((int)now.W,(int)now.H),(int)now.Hz);return Pick(all.ConvertAll(delegate(int h){return h+" Hz";}),all.IndexOf((int)now.Hz));}
        static void Bigger(string text){var p=text.Split('×');Pc.Try(new Size(int.Parse(p[0].Trim()),int.Parse(p[1].Trim())),(int)Pc.Now().Hz);}
        static State Scale(){int now,best;var all=Pc.Scales(out now,out best);if(all==null)return Link("Öffnen");var list=new List<string>();foreach(int v in all)list.Add(v+" %");var s=Pick(list,Array.IndexOf(all,now));s.Note="Empfohlen: "+best+" %";return s;}
        static int Number(string text){return int.Parse(text.Split(' ')[0]);}
        static State Space(){var d=new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));var s=Link("Öffnen");s.Note=(d.AvailableFreeSpace/1073741824)+" GB von "+(d.TotalSize/1073741824)+" GB sind frei";return s;}
        static State Fresh(){var t=Pc.Searched();var s=Link(Pc.Restart()?"Neustart nötig":"Suchen");if(t.Year>2000)s.Note="Zuletzt gesucht: "+(t.Date==DateTime.Today?"heute":t.Date==DateTime.Today.AddDays(-1)?"gestern":t.ToString("d.M.yyyy"))+", "+t.ToString("HH:mm")+" Uhr";return s;}
        static State Virus(){bool on;string name=Pc.Guard(out on);var s=Link(name==null?"Öffnen":on?"Aktiv":"Aus");if(name!=null)s.Note=name=="Windows Defender"?"Microsoft Defender":name;return s;}
        static State Power(){var p=SystemInformation.PowerStatus;if((p.BatteryChargeStatus&(BatteryChargeStatus.NoSystemBattery|BatteryChargeStatus.Unknown))!=0||p.BatteryLifePercent>1)return Fact("Kein Akku");var s=Link(Percent(p.BatteryLifePercent));s.Note=p.PowerLineStatus==PowerLineStatus.Online?"Hängt am Strom":p.BatteryLifeRemaining>0?"Reicht noch etwa "+Span(Math.Max(1,p.BatteryLifeRemaining/60)):"Läuft auf Akku";return s;}

        static List<Page> Make(){
            var pages=new List<Page>();Page page=null;
            Action<string,string,string> P=delegate(string title,string icon,string hint){page=new Page{Title=title,Icon=icon,Hint=hint};pages.Add(page);};
            Func<string,string,string,string,Row> R=delegate(string icon,string title,string note,string words){var r=new Row{Icon=icon,Title=title,Note=note,Words=words,Page=page};page.Rows.Add(r);return r;};
            Action<string,string,string,string,string> W=delegate(string icon,string title,string note,string words,string target){var r=R(icon,title,note,words);r.Go=delegate{Windows(target);};r.Target=target;};Row x;

            P("Bildschirm","\uE7F4","Helligkeit, Größe und Auflösung");
            x=R("\uE706","Helligkeit","Für den Hauptbildschirm","hell dunkel display");x.Read=delegate{float v=Pc.Bright(-1);if(v>=0)return Slid(v,Percent(v));var s=Fact("Nicht regelbar");s.Note="Dieser Bildschirm lässt sich nur mit seinen Tasten einstellen";return s;};x.Set=delegate(State s){Pc.Bright(s.Level);};x.Sample=Slid(.72f,"72 %");
            x=R("\uE8D2","Größe von Text und Symbolen","Alles größer oder kleiner","skalierung zoom schrift dpi");x.Read=Scale;x.Set=delegate(State s){Pc.Scale(Number(s.Options[s.At]));};x.Go=delegate{Windows("ms-settings:display");};x.Target="ms-settings:display";x.Sample=Pick(new List<string>{"125 %"},0);
            x=R("\uE799","Auflösung","Wie viele Bildpunkte gezeigt werden","pixel bildpunkte");x.Read=Screens;x.Set=delegate(State s){Bigger(s.Options[s.At]);};x.Ask=true;x.Sample=Pick(new List<string>{"1920 × 1080"},0);x.Sample.Note="So scharf wie der Bildschirm kann";
            x=R("\uE72C","Bildwiederholrate","Höher ist flüssiger","hertz hz fps bildrate");x.Read=Hertz;x.Set=delegate(State s){var n=Pc.Now();Pc.Try(new Size((int)n.W,(int)n.H),Number(s.Options[s.At]));};x.Ask=true;x.Sample=Pick(new List<string>{"144 Hz"},0);
            x=R("\uE708","Nachtlicht","Wärmere Farben am Abend","blaulicht nachtmodus");x.Read=delegate{var on=Pc.Night();return Link(on==null?"Öffnen":on.Value?"An":"Aus");};x.Go=delegate{Windows("ms-settings:nightlight");};x.Target="ms-settings:nightlight";x.Sample=Link("Aus");
            x=R("\uE793","HDR","Mehr Kontrast bei Filmen und Spielen","kontrast farben");x.Read=delegate{int v=Pc.Hdr();if(v>=0)return Tog(v==1);var s=Fact("Nicht möglich");s.Note="Der Bildschirm unterstützt es nicht, oder es ist in seinem Menü aus";return s;};x.Set=delegate(State s){Pc.Hdr(s.On);};x.Sample=Tog(false);
            W("\uE7F4","Mehrere Bildschirme","Anordnen, erweitern oder spiegeln","monitor zweiter hauptbildschirm","ms-settings:display");

            P("Ton","\uE767","Lautstärke, Lautsprecher und Mikrofon");
            x=R("\uE767","Lautstärke","Für alles zusammen","laut leise sound");x.Read=delegate{float v;bool m;return Volume.Read(out v,out m)?Slid(v,m?"Stumm":Percent(v)):Fact("Kein Lautsprecher");};x.Set=delegate(State s){Volume.Write(s.Level,false);};x.Sample=Slid(.4f,"40 %");
            x=R("\uE74F","Stumm","Schaltet allen Ton aus","mute lautlos");x.Read=delegate{float v;bool m;return Volume.Read(out v,out m)?Tog(m):Fact("Kein Lautsprecher");};x.Set=delegate(State s){float v;bool m;if(Volume.Read(out v,out m))Volume.Write(v,s.On);};x.Sample=Tog(false);
            x=R("\uE7F5","Ausgabe","Hierüber kommt der Ton","lautsprecher kopfhörer gerät headset sound");x.Read=delegate{return Devices(false);};x.Set=delegate(State s){Device(false,s);};x.Sample=Pick(new List<string>{"Lautsprecher"},0);
            x=R("\uE720","Mikrofon","Hiermit wirst du gehört","eingabe aufnahme gerät headset");x.Read=delegate{return Devices(true);};x.Set=delegate(State s){Device(true,s);};x.Sample=Pick(new List<string>{"Headset"},0);
            x=R("\uE9E9","Lautstärke je Programm","Ein Ring für jedes Programm mit Ton","mischer mixer app");x.Go=delegate{Tool(new MixerWindow(false));};
            x=R("\uE8D6","Eigene Systemklänge","Meldungen und Fehler klingen nach Crystal OS","sounds töne");x.Read=delegate{return Tog(Sounds.On(Registry.CurrentUser));};x.Set=delegate(State s){Sounds.Set(Registry.CurrentUser,s.On);};x.Sample=Tog(true);
            W("\uE713","Weitere Toneinstellungen","Raumklang, Balance und alle Geräte","sound audio","ms-settings:sound");

            P("Netzwerk","\uE701","Internet, WLAN und VPN");
            x=R("\uE774","Internet","Zeigt die Einzelheiten der Verbindung","verbindung ip adresse lan kabel");x.Read=Net;x.Go=delegate{Windows("ms-settings:network-status");};x.Target="ms-settings:network-status";x.Sample=Link("Verbunden");x.Sample.Note="Über WLAN";
            x=R("\uE701","WLAN","Funk an oder aus","wifi funk drahtlos");x.Read=delegate{return Air(false);};x.Set=delegate(State s){Pc.Air(false,s.On);};x.Sample=Tog(true);
            x=R("\uE8FD","WLAN auswählen","Netze in der Nähe und gespeicherte Netze","wifi netz verbinden passwort");x.Read=delegate{return Pc.Air(false)==null?Fact("Nicht vorhanden"):Link("Öffnen");};x.Go=delegate{Windows("ms-settings:network-wifi");};x.Target="ms-settings:network-wifi";
            x=R("\uEC4A","Internet-Tempo messen","Herunterladen, Hochladen und Antwortzeit","speedtest geschwindigkeit");x.Go=delegate{Tool(new SpeedWindow(-1));};
            W("\uE705","VPN","Verschlüsselte Verbindung einrichten","tunnel","ms-settings:network-vpn");
            W("\uE709","Flugzeugmodus","Schaltet jeden Funk auf einmal aus","flugmodus offline","ms-settings:network-airplanemode");
            W("\uE88A","Hotspot","Teilt das Internet mit anderen Geräten","mobiler tethering","ms-settings:network-mobilehotspot");
            W("\uE713","Weitere Netzwerkeinstellungen","Adapter, Proxy und DNS","ethernet dns proxy zurücksetzen","ms-settings:network");

            P("Bluetooth","\uE702","Kopfhörer, Maus, Handy und Drucker");
            x=R("\uE702","Bluetooth","Funk an oder aus","funk koppeln");x.Read=delegate{return Air(true);};x.Set=delegate(State s){Pc.Air(true,s.On);};x.Sample=Tog(true);
            W("\uE710","Geräte verbinden","Neue koppeln, alte entfernen","kopfhörer controller hinzufügen gerät","ms-settings:bluetooth");
            W("\uE749","Drucker und Scanner","Hinzufügen, entfernen und einrichten","drucken scannen","ms-settings:printers");
            W("\uE8EA","Handy verbinden","Nachrichten und Fotos am PC","smartphone android iphone telefon","ms-settings:mobile-devices");
            W("\uE88E","USB","Hinweise bei Problemen mit USB-Geräten","stick anschluss","ms-settings:usb");
            W("\uE768","Automatische Wiedergabe","Was beim Einstecken eines Sticks passiert","autoplay","ms-settings:autoplay");

            P("Energie","\uE945","Bildschirm, Standby und Akku");
            x=R("\uE7F4","Bildschirm ausschalten nach","Wenn niemand den PC benutzt","display dunkel aus zeit");x.Read=delegate{return Idle(false);};x.Set=delegate(State s){Pc.Idle(false,minutes[s.At]);};x.Sample=Pick(new List<string>{"10 Minuten"},0);
            x=R("\uE708","Standby nach","Der PC schläft und braucht kaum Strom","schlafen energiesparmodus ruhezustand");x.Read=delegate{return Idle(true);};x.Set=delegate(State s){Pc.Idle(true,minutes[s.At]);};x.Sample=Pick(new List<string>{"30 Minuten"},0);
            x=R("\uE945","Energiemodus","Strom sparen oder volle Leistung","leistung schnell sparen");x.Read=delegate{int v=Pc.Pace();if(v>=0)return Pick(new List<string>{"Strom sparen","Ausgewogen","Beste Leistung"},v);var s=Link("Öffnen");s.Note="Ein eigener Energieplan ist aktiv";return s;};x.Set=delegate(State s){Pc.Pace(s.At);};x.Go=delegate{Windows("ms-settings:powersleep");};x.Target="ms-settings:powersleep";x.Sample=Pick(new List<string>{"Ausgewogen"},0);
            x=R("\uE83F","Akku","Ladestand und Verbrauch","batterie laden");x.Read=Power;x.Go=delegate{Windows("ms-settings:batterysaver");};x.Target="ms-settings:batterysaver";x.Sample=Fact("Kein Akku");
            x=R("\uE9F5","Schlankes Windows","Spart Arbeitsspeicher und Strom","dienste ram optimieren");x.Go=delegate{Own("--page 5");};
            W("\uE713","Weitere Energieeinstellungen","Deckel, Netzschalter und Empfehlungen","netzschalter deckel","ms-settings:powersleep");

            P("Programme","\uE71D","Entfernen, Autostart und Standards");
            x=R("\uE74D","Programme deinstallieren","Sucht danach nach Überbleibseln","entfernen löschen app software");x.Go=delegate{Tool(new UninstallWindow(-1));};
            x=R("\uE7B5","Autostart","Diese Programme starten mit Windows","starten hochfahren");x.Go=delegate{Own("--page 4");};
            W("\uE774","Standardprogramme","Womit Links, Bilder und Musik aufgehen","browser öffnen mit default","ms-settings:defaultapps");
            W("\uE8FD","Alle Apps","Apps aus dem Store zurücksetzen oder entfernen","installiert store","ms-settings:appsfeatures");
            W("\uE7FC","Spiele","Spielmodus und Spieleleiste","gaming xbox spielmodus aufnahme","ms-settings:gaming-gamemode");
            W("\uE710","Zusätzliche Funktionen","Teile von Windows nachinstallieren","features optionale","ms-settings:optionalfeatures");

            P("Maus und Tastatur","\uE962","Tempo, Tasten und Zeiger");
            x=R("\uE962","Zeigertempo","Wie schnell der Mauszeiger läuft","maus geschwindigkeit empfindlichkeit");x.Read=delegate{int v=Pc.MouseSpeed;return Slid((v-1)/19f,v+" von 20");};x.Set=delegate(State s){Pc.MouseSpeed=1+(int)Math.Round(s.Level*19);};x.Sample=Slid(9/19f,"10 von 20");
            x=R("\uEC4A","Zeigerbeschleunigung","Schnelle Bewegungen gehen weiter. Für Spiele oft besser aus","mausbeschleunigung präzision");x.Read=delegate{return Tog(Pc.Boost);};x.Set=delegate(State s){Pc.Boost=s.On;};x.Sample=Tog(false);
            x=R("\uE8CB","Mausrad","So viele Zeilen je Raste","scrollen zeilen");x.Read=delegate{int v=Pc.Wheel;var list=new List<string>();for(int i=1;i<=10;i++)list.Add(i+(i==1?" Zeile":" Zeilen"));var s=Pick(list,v-1);if(v<1||v>10)s.Text=v<0?"Ganze Seite":v+" Zeilen";return s;};x.Set=delegate(State s){Pc.Wheel=s.At+1;};x.Sample=Pick(new List<string>{"3 Zeilen"},0);
            x=R("\uE8AB","Maustasten tauschen","Für die linke Hand","linkshänder rechts links");x.Read=delegate{return Tog(Pc.LeftHand);};x.Set=delegate(State s){Pc.LeftHand=s.On;};x.Sample=Tog(false);
            x=R("\uE790","Mauszeiger","Ein anderes Zeiger-Paket wählen","cursor aussehen pack");x.Go=delegate{Own("--page 0");};
            x=R("\uE765","Tastentempo","So schnell wiederholt sich eine gehaltene Taste","tastatur wiederholrate");x.Read=delegate{int v=Pc.KeySpeed;return Slid(v/31f,v+1+" von 32");};x.Set=delegate(State s){Pc.KeySpeed=(int)Math.Round(s.Level*31);};x.Sample=Slid(1,"32 von 32");
            x=R("\uEFA5","Touchpad","Gesten und Empfindlichkeit","laptop finger");x.Read=delegate{return Pc.Pad()?Link("Öffnen"):Fact("Nicht vorhanden");};x.Go=delegate{Windows("ms-settings:devices-touchpad");};x.Target="ms-settings:devices-touchpad";
            W("\uE713","Weitere Mauseinstellungen","Alles, was Windows sonst anbietet","maus","ms-settings:mousetouchpad");

            P("Konto","\uE77B","Anmeldung und Benutzer");
            x=R("\uE77B","Dein Konto","Bild und Angaben","benutzer name profil");x.Read=delegate{return Link(Environment.UserName);};x.Go=delegate{Windows("ms-settings:yourinfo");};x.Target="ms-settings:yourinfo";x.Sample=Link("Alex");
            W("\uE8D7","Anmeldung","Passwort, PIN, Gesicht oder Finger","passwort pin hello","ms-settings:signinoptions");
            W("\uE716","Andere Benutzer","Weitere Personen an diesem PC","familie person hinzufügen","ms-settings:otherusers");
            W("\uE715","E-Mail und Konten","Konten für Mail, Kalender und Apps","mail","ms-settings:emailandaccounts");
            W("\uE895","Sicherung","Einstellungen mit dem Microsoft-Konto sichern","synchronisieren backup","ms-settings:backup");
            x=R("\uE72E","PC sperren","Sofort, die Programme laufen weiter","abschließen");x.Go=delegate{Commands.Run("cmd:lock",IntPtr.Zero);};x.Read=delegate{return Link("Sperren");};x.Sample=Link("Sperren");

            P("Zeit und Sprache","\uE823","Uhr, Zeitzone und Tastatur");
            x=R("\uE823","Datum und Uhrzeit","Zeitzone und automatisches Stellen","uhr zeitzone sommerzeit");x.Read=delegate{var s=Link(DateTime.Now.ToString("HH:mm")+" Uhr");s.Note=TimeZoneInfo.Local.DisplayName;return s;};x.Go=delegate{Windows("ms-settings:dateandtime");};x.Target="ms-settings:dateandtime";x.Sample=Link("15:42 Uhr");
            x=R("\uE774","Sprache","Sprache von Windows und neue Sprachen","deutsch englisch übersetzen");x.Read=delegate{return Link(CultureInfo.InstalledUICulture.NativeName);};x.Go=delegate{Windows("ms-settings:regionlanguage");};x.Target="ms-settings:regionlanguage";x.Sample=Link("Deutsch (Deutschland)");
            W("\uE765","Tastatur","Tastaturen hinzufügen und umschalten","layout qwertz","ms-settings:keyboard");
            W("\uE909","Region","Land und Schreibweise von Datum und Zahlen","land format währung","ms-settings:regionformatting");
            W("\uE720","Spracheingabe","Sprechen statt tippen","diktieren stimme","ms-settings:speech");

            P("Aussehen","\uE790","Farben, Hintergrund und Bewegung");
            x=R("\uE793","Dunkles Design","Fenster in Schwarz statt Weiß, die Taskleiste bleibt dunkel","hell weiß dark mode");x.Read=delegate{return Tog(Pc.Dark);};x.Set=delegate(State s){Pc.Dark=s.On;};x.Sample=Tog(true);
            x=R("\uE81E","Durchsichtigkeit","Fenster und Taskleiste lassen den Hintergrund durch","transparenz glas");x.Read=delegate{return Tog(Pc.Clear);};x.Set=delegate(State s){Pc.Clear=s.On;};x.Sample=Tog(true);
            x=R("\uE768","Bewegung in Fenstern","Weiches Öffnen und Schließen","animation effekte");x.Read=delegate{return Tog(Pc.Motion);};x.Set=delegate(State s){Pc.Motion=s.On;};x.Sample=Tog(true);
            x=R("\uE790","Farbe, Hintergrund und Zeiger","Im Fenster „Crystal OS“","akzentfarbe wallpaper bild mauszeiger");x.Go=delegate{Own("--page 0");};
            x=R("\uE8D2","Schriftart","Eine andere Schrift in Fenstern und Menüs","font schrift");x.Go=delegate{Tool(new FontWindow(null));};
            W("\uE72E","Sperrbildschirm","Bild und Hinweise vor dem Anmelden","lockscreen","ms-settings:lockscreen");
            W("\uE90E","Taskleiste","Symbole und Verhalten","leiste","ms-settings:taskbar");
            W("\uEA8F","Benachrichtigungen","Welche Programme sich melden dürfen","hinweise nicht stören fokus","ms-settings:notifications");

            P("Sicherheit","\uEA18","Schutz, Kamera und Standort");
            x=R("\uEA18","Virenschutz","Prüfungen und gefundene Bedrohungen","defender antivirus viren");x.Read=Virus;x.Go=delegate{Windows("windowsdefender://threat");};x.Target="windowsdefender://threat";x.Sample=Link("Aktiv");x.Sample.Note="Microsoft Defender";
            x=R("\uE785","Firewall","Schützt vor Zugriffen aus dem Netz","netzwerk schutz");x.Read=delegate{return Link(Pc.Wall()?"Aktiv":"Aus");};x.Go=delegate{Windows("windowsdefender://network");};x.Target="windowsdefender://network";x.Sample=Link("Aktiv");
            W("\uE722","Kamera","Welche Programme sie benutzen dürfen","webcam erlauben","ms-settings:privacy-webcam");
            W("\uE720","Mikrofon-Zugriff","Welche Programme zuhören dürfen","erlauben aufnahme","ms-settings:privacy-microphone");
            W("\uE707","Standort","Wird für Uhrzeit und Wetter gebraucht","ort gps","ms-settings:privacy-location");
            W("\uE72E","Datenschutz","Was Windows und Programme sehen dürfen","privat werbung diagnose","ms-settings:privacy");
            W("\uE707","Mein Gerät suchen","Findet einen verlorenen Laptop","verloren orten","ms-settings:findmydevice");

            P("Windows Update","\uE895","Aktualisierungen und dieser PC");
            x=R("\uE895","Updates von Windows","Sucht und lädt neue Updates","aktualisieren suchen");x.Read=Fresh;x.Go=delegate{Windows("ms-settings:windowsupdate-action");};x.Target="ms-settings:windowsupdate-action";x.Sample=Link("Suchen");x.Sample.Note="Zuletzt gesucht: heute, 14:10 Uhr";
            W("\uE713","Update-Einstellungen","Pausieren und Zeiten festlegen","pause nutzungszeit","ms-settings:windowsupdate");
            W("\uE964","Treiber und Extras","Freiwillige Updates für Geräte","treiber optional","ms-settings:windowsupdate-optionalupdates");
            x=R("\uE713","Crystal OS","Eigene Teile und deren Update","version kontrollcenter");x.Read=delegate{var s=Link("Öffnen");string v=Updates.Installed;if(v.Length>0)s.Note="Version "+v;return s;};x.Go=delegate{Own("--page 0");};x.Sample=Link("Öffnen");
            x=R("\uE977","Über diesen PC","Name, Prozessor und Arbeitsspeicher","info version system ram");x.Read=delegate{var s=Link("Öffnen");string v=Pc.Windows();if(v.Length>0)s.Note="Windows "+v;return s;};x.Go=delegate{Windows("ms-settings:about");};x.Target="ms-settings:about";x.Sample=Link("Öffnen");
            x=R("\uEDA2","Speicherplatz","Was wie viel Platz belegt","festplatte ssd frei aufräumen");x.Read=Space;x.Go=delegate{Windows("ms-settings:storagesense");};x.Target="ms-settings:storagesense";x.Sample=Link("Öffnen");
            W("\uE90F","Problembehandlung","Windows prüft und repariert selbst","fehler reparieren hilfe","ms-settings:troubleshoot");
            W("\uE777","Wiederherstellung","PC zurücksetzen oder anders starten","reset zurücksetzen bios","ms-settings:recovery");
            return pages;
        }
        // Pages of Windows that have a counterpart here; used by the search and the start menu.
        static readonly string[] twins={"ms-settings:","ms-settings:display","ms-settings:sound","ms-settings:network","ms-settings:bluetooth","ms-settings:powersleep","","ms-settings:mousetouchpad","","","ms-settings:colors","","ms-settings:windowsupdate"};
        public static bool Wanted{get{return Desk.Get("Settings",1)==1;}}
        // Every page of Windows belongs to one page here: first the row that leads there, then the kind of page.
        static readonly string[] kinds={"display|nightlight|screenrotation|project","sound|apps-volume","network|wifi|proxy|datausage|nfc","bluetooth|connecteddevices|printers|usb|autoplay|mobile-devices|pen","power|battery|energy","apps|default|startupapps|gaming|optionalfeatures|maps|video|installed","mouse|devices|keyboard|typing|easeofaccess|wheel|touch","yourinfo|account|signin|email|otherusers|family|sync|backup|workplace|passkeys","date|region|language|speech","personalization|colors|themes|fonts|lockscreen|taskbar|start|notifications|quiethours|multitasking|clipboard","privacy|findmydevice|windowsdefender|deviceencryption|search","windowsupdate|about|storage|recovery|troubleshoot|activation|delivery|developers|system|remotedesktop|savelocations|disks|crossdevice"};
        static int Place(string target,out int row){
            row=-1;target=target.ToLowerInvariant();int cut=target.IndexOf('?');if(cut>0)target=target.Substring(0,cut);int twin=Array.IndexOf(twins,target);if(target.Length>0&&twin>=0)return twin-1;
            var all=Make();for(int p=0;p<all.Count;p++)for(int i=0;i<all[p].Rows.Count;i++)if(all[p].Rows[i].Target==target){row=i;return p;}
            string word=target.StartsWith("ms-settings:")?target.Substring(12):target;for(int p=0;p<kinds.Length;p++)foreach(string k in kinds[p].Split('|'))if(word.StartsWith(k))return p;return -1;
        }
        // Opens the own window first, at the fitting page. false: it is switched off or this is not a setting, so Windows does it.
        public static bool Take(string target){
            if(!Wanted)return false;if(target.IndexOf("windows.immersivecontrolpanel",StringComparison.OrdinalIgnoreCase)>=0)target=twins[0];if(!target.StartsWith("ms-settings:",StringComparison.OrdinalIgnoreCase))return false;Start("--settings "+target);return true;
        }
        public static void Open(string target){if(!Take(target))Windows(target);}
        static void Start(string arguments){Process.Start(new ProcessStartInfo(Path.Combine(Desk.Folder,"CrystalPanel.exe"),arguments){UseShellExecute=false});}
        public static void Show(int page){Start("--settings"+(page<0?"":" "+page));}
        // What the window of Windows shows is only known by its headings: finds the row or page here with the same name.
        public static string Named(IEnumerable<string> names){
            string hit="";foreach(string name in names){string n=name.Trim();if(n.Length<3)continue;foreach(string pair in titles.Split('|')){int at=pair.IndexOf('=');if(string.Equals(pair.Substring(0,at),n,StringComparison.CurrentCultureIgnoreCase))hit="ms-settings:"+pair.Substring(at+1);}foreach(var p in Make())foreach(var r in p.Rows)if(r.Target.StartsWith("ms-settings:")&&string.Equals(r.Title,n,StringComparison.CurrentCultureIgnoreCase))hit=r.Target;}return hit;
        }
        const string titles="Startseite=|Home=|System=about|Bildschirm=display|Anzeige=display|Display=display|Sound=sound|Benachrichtigungen=notifications|Notifications=notifications|Netzbetrieb & Akku=powersleep|Netzbetrieb=powersleep|Power & battery=powersleep|Power=powersleep|Speicher=storagesense|Storage=storagesense|Bluetooth und Geräte=bluetooth|Bluetooth & devices=bluetooth|Maus=mousetouchpad|Mouse=mousetouchpad|Netzwerk und Internet=network|Network & internet=network|WLAN=network-wifi|Wi-Fi=network-wifi|Ethernet=network|Personalisierung=personalization|Personalization=personalization|Hintergrund=personalization|Farben=colors|Colors=colors|Taskleiste=taskbar|Taskbar=taskbar|Apps=appsfeatures|Konten=yourinfo|Accounts=yourinfo|Zeit und Sprache=dateandtime|Time & language=dateandtime|Datum und Uhrzeit=dateandtime|Date & time=dateandtime|Gaming=gaming-gamemode|Spielen=gaming-gamemode|Barrierefreiheit=easeofaccess|Accessibility=easeofaccess|Datenschutz und Sicherheit=privacy|Privacy & security=privacy|Windows Update=windowsupdate";
        // ---- window
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window,int attribute,ref int value,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string kind,string title);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,uint message,IntPtr w,IntPtr l);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);
        // Says what can be typed, as long as nothing is typed.
        sealed class Entry : TextBox {
            protected override void WndProc(ref Message m){base.WndProc(ref m);if(m.Msg==7||m.Msg==8)Invalidate();if(m.Msg==0xF&&TextLength==0)using(var g=CreateGraphics()){g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;Look.Text(g,"Einstellung suchen","Segoe UI",Font.Size*.95f,Look.Quiet,new RectangleF(2,-1,Width-2,Height),StringAlignment.Near,false);}}
        }
        const string Body="Segoe UI Variable Text",Bold="Segoe UI Variable Text Semibold",Head="Segoe UI Variable Display Semib";static readonly Color Dim=Color.FromArgb(180,178,173);
        const int Goto=0x8000+71;const float W=900,H=620,X0=226,Wide=648,Head0=104,Step=63,High=56;
        // A second start only shows the window that is already open.
        public static int Run(string[] args){
            int page,row=-1;if(args.Length<2)page=-1;else if(!int.TryParse(args[1],out page))page=Place(args[1],out row);bool first;
            using(var one=new Mutex(true,"Local\\CrystalSettings",out first)){
                if(!first){IntPtr there=IntPtr.Zero;for(int i=0;i<30&&there==IntPtr.Zero;i++){there=FindWindow(null,Name1);if(there==IntPtr.Zero)Thread.Sleep(100);}if(there!=IntPtr.Zero){AllowSetForegroundWindow(-1);PostMessage(there,Goto,new IntPtr(page+1),new IntPtr(row+1));}return 0;}
                Application.Run(new Settings(Math.Max(0,page),false,""){mark=row,marked=DateTime.Now});
            }
            return 0;
        }
        readonly List<Page> pages=Make();readonly TextBox box=new Entry();readonly bool sample;readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=200};
        int page,over=-1,round=0,scroll=0,left=0;float zoom,normal=0,shift=0;bool big=false;Row drag=null;string error=null;DateTime until,marked=DateTime.MinValue;int mark=-1;ContextMenuStrip menu;
        public Settings(int start,bool sample,string search){
            page=Math.Min(start,pages.Count-1);this.sample=sample;Text=Name1;BackColor=Look.Back;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedSingle;KeyPreview=true;StartPosition=FormStartPosition.CenterScreen;
            try{Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}catch(ArgumentException){}
            box.BorderStyle=BorderStyle.None;box.BackColor=Field;box.ForeColor=Look.Ink;box.MaxLength=60;box.Text=search;Controls.Add(box);Fit();box.TextChanged+=delegate{over=-1;scroll=0;error=null;Load1();};
            timer.Tick+=delegate{if(mark>=0&&(DateTime.Now-marked).TotalSeconds>4){mark=-1;Invalidate();}if(until>DateTime.MinValue){int now=Math.Max(0,(int)Math.Ceiling((until-DateTime.Now).TotalSeconds));if(now==0)Decide(false);else if(now!=left){left=now;Invalidate();}}};
            if(!sample){timer.Start();SystemEvents.DisplaySettingsChanged+=Moved;Load1();}
        }
        // Maximized: the content grows by up to two fifths and stands in the middle of the space next to the list.
        void Fit(){
            using(var g=Graphics.FromHwnd(IntPtr.Zero))normal=sample?1.3f:Math.Min(g.DpiX/96f*1.15f,Math.Min(Screen.PrimaryScreen.WorkingArea.Height/680f,Screen.PrimaryScreen.WorkingArea.Width/930f));if(WindowState==FormWindowState.Normal)ClientSize=new Size((int)(W*normal),(int)(H*normal));Arrange();
        }
        void Arrange(){
            if(normal==0||WindowState==FormWindowState.Minimized)return;bool full=WindowState==FormWindowState.Maximized;zoom=full?Math.Min(normal*1.4f,Math.Min(ClientSize.Width/W,ClientSize.Height/H)):normal;shift=full?Math.Max(0,(ClientSize.Width/zoom-W)/2):0;
            // The screen may have become smaller while the window was maximized.
            bool back=big&&!full;big=full;if(back&&ClientSize!=new Size((int)(W*normal),(int)(H*normal)))Moved(null,null);
            var old=box.Font;box.Font=new Font(Look.Face(Body),14*zoom,GraphicsUnit.Pixel);if(old!=null&&old!=box.Font&&old!=DefaultFont&&old!=Font)old.Dispose();box.SetBounds((int)(46*zoom),(int)(25*zoom),(int)(122*zoom),(int)(20*zoom));Invalidate();
        }
        protected override void OnResize(EventArgs e){base.OnResize(e);Arrange();}        void Moved(object sender,EventArgs e){try{BeginInvoke(new Action(delegate{Fit();var a=Screen.PrimaryScreen.WorkingArea;if(WindowState==FormWindowState.Normal)Location=new Point(a.X+(a.Width-Width)/2,a.Y+Math.Max(0,(a.Height-Height)/2));Load1();}));}catch(InvalidOperationException){}}
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);int dark=1;DwmSetWindowAttribute(Handle,20,ref dark,4);}
        protected override void OnShown(EventArgs e){base.OnShown(e);Front();ActiveControl=null;}
        void Front(){if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;KeyHook.keybd_event(0xE8,0,0,IntPtr.Zero);KeyHook.keybd_event(0xE8,0,2,IntPtr.Zero);SetForegroundWindow(Handle);Activate();}
        protected override void OnActivated(EventArgs e){base.OnActivated(e);if(!sample&&IsHandleCreated&&drag==null)Load1();} // back from a page of Windows
        protected override void WndProc(ref Message m){if(m.Msg==Goto){Front();int to=m.WParam.ToInt32()-1;if(to>=0){Turn(to);mark=m.LParam.ToInt32()-1;marked=DateTime.Now;}return;}base.WndProc(ref m);}
        protected override void OnFormClosed(FormClosedEventArgs e){if(until>DateTime.MinValue&&!sample)Decide(false);base.OnFormClosed(e);}
        protected override void Dispose(bool disposing){if(disposing){SystemEvents.DisplaySettingsChanged-=Moved;timer.Dispose();if(menu!=null)menu.Dispose();}base.Dispose(disposing);}

        // The rows on the right: a page, or everything that fits the search.
        List<Row> Rows{get{
            string text=box.Text.Trim();if(text.Length==0)return pages[page].Rows;var hits=new List<KeyValuePair<int,Row>>();
            foreach(var p in pages)foreach(var r in p.Rows){int s=Rate(r,text);if(s>0)hits.Add(new KeyValuePair<int,Row>(s,r));}
            var list=new List<Row>();foreach(int want in new[]{100,80,60,50,40,30})foreach(var h in hits)if(h.Key==want)list.Add(h.Value);return list;
        }}
        static int Rate(Row r,string text){
            int s=Search.Rate(r.Title,text);foreach(string w in r.Words.Split(' '))if(w.StartsWith(text,StringComparison.CurrentCultureIgnoreCase))s=Math.Max(s,50);
            if(s==0&&Search.Rate(r.Note,text)>=60)s=40;if(s==0&&r.Page.Title.StartsWith(text,StringComparison.CurrentCultureIgnoreCase))s=30;return s;
        }
        int Most{get{return Math.Max(0,Rows.Count-8);}}
        void Turn(int to){page=(to+pages.Count)%pages.Count;over=-1;scroll=0;mark=-1;error=null;if(box.TextLength>0)box.Text="";else Load1();}
        void Load1(){
            Invalidate();if(sample)return;int mine=++round;
            foreach(var r in Rows)if(r.Read!=null&&!r.Working){
                var row=r;ThreadPool.QueueUserWorkItem(delegate{
                    State s;try{s=row.Read();}catch(Exception ex){Note1(row,ex);s=row.Go!=null?Link("Öffnen"):Fact("Nicht verfügbar");}
                    try{BeginInvoke(new Action(delegate{if(mine!=round||row.Working||drag==row)return;row.Now=s;Invalidate();}));}catch(InvalidOperationException){}
                });
            }
        }
        static void Note1(Row r,Exception ex){DarkCrystal.Note.Log("Einstellungen, "+r.Title+": "+(ex.InnerException??ex).Message);}
        // Changes run one after the other in the background. While a slider moves, only its last position counts.
        void Apply(Row row,State want){
            row.Now=want;row.Wanted=want.Level;error=null;Invalidate();if(row.Working)return;row.Working=true;
            ThreadPool.QueueUserWorkItem(delegate{
                string wrong=null;
                while(true){
                    State now=null;Exception failed=null;float at=0;
                    try{Invoke(new Action(delegate{now=row.Now;at=row.Wanted.GetValueOrDefault();}));}catch(InvalidOperationException){return;}
                    try{row.Set(now);}catch(Exception ex){failed=ex;}
                    if(failed!=null){Note1(row,failed);wrong=(failed.InnerException??failed).Message;}bool again=false;
                    try{Invoke(new Action(delegate{again=failed==null&&now.Kind==Kind.Slide&&row.Wanted!=at;if(again)return;row.Working=false;error=wrong==null?null:row.Title+": "+wrong;if(wrong==null&&row.Ask){until=DateTime.Now.AddSeconds(12);left=12;}Load1();}));}catch(InvalidOperationException){return;}
                    if(!again)return;
                }
            });
        }
        void Decide(bool keep){until=DateTime.MinValue;try{if(keep)Pc.Keep();else Pc.Back();}catch(Exception ex){DarkCrystal.Note.Log("Bildschirm: "+ex.Message);}Load1();}

        // ---- places: 0-19 pages, 20 all settings of Windows, 21 clear the search, 22 keep, 23 back, 100+ rows
        static RectangleF Spot(int id){
            if(id<20)return new RectangleF(12,62+id*41,184,37);if(id==20)return new RectangleF(12,575,184,30);if(id==21)return new RectangleF(170,20,26,30);
            if(id==22)return new RectangleF(X0+Wide-128,Head0+7*Step+10,116,36);if(id==23)return new RectangleF(X0+Wide-236,Head0+7*Step+10,100,36);return new RectangleF(X0,Head0+(id-100)*Step,Wide,High);
        }
        int Seen{get{return Math.Min(until>DateTime.MinValue?7:8,Rows.Count-scroll);}}
        int At(Point p){
            for(int i=0;i<pages.Count;i++)if(Spot(i).Contains(p.X/zoom,p.Y/zoom))return i;if(Spot(20).Contains(p.X/zoom,p.Y/zoom))return 20;if(box.TextLength>0&&Spot(21).Contains(p.X/zoom,p.Y/zoom))return 21;
            float x=p.X/zoom-shift;if(until>DateTime.MinValue)for(int i=22;i<24;i++)if(Spot(i).Contains(x,p.Y/zoom))return i;int n=Seen;for(int i=0;i<n;i++)if(Spot(100+i).Contains(x,p.Y/zoom)&&Can(Rows[scroll+i]))return 100+i;return -1;
        }
        static bool Can(Row r){return r.Now==null?r.Go!=null:r.Now.Kind!=Kind.Info;}
        const float Track=190;
        static float Level(float x){return Math.Max(0,Math.Min(1,(x-(X0+Wide-24-Track))/Track));}
        void Slide(Row r,float x){Apply(r,new State{Kind=Kind.Slide,Level=Level(x),Text=r.Now.Text,Note=r.Now.Note});}
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Y>56*zoom||e.X>200*zoom)ActiveControl=null;int id=At(e.Location);if(e.Button!=MouseButtons.Left||id<100||sample)return;var r=Rows[scroll+id-100];if(r.Now!=null&&r.Now.Kind==Kind.Slide&&e.X/zoom-shift>X0+Wide-24-Track-12){drag=r;Slide(r,e.X/zoom-shift);}
        }
        protected override void OnMouseUp(MouseEventArgs e){if(drag!=null){drag=null;if(!sample)Load1();}}
        protected override void OnMouseMove(MouseEventArgs e){if(drag!=null){if(drag.Now.Level!=Level(e.X/zoom-shift))Slide(drag,e.X/zoom-shift);return;}int id=At(e.Location);if(id!=over){over=id;Cursor=id>=0?Cursors.Hand:Cursors.Default;Invalidate();}}
        protected override void OnMouseLeave(EventArgs e){if(over>=0&&drag==null){over=-1;Invalidate();}}
        protected override void OnMouseWheel(MouseEventArgs e){
            int id=At(e.Location);var r=id>=100?Rows[scroll+id-100]:null;if(r!=null&&r.Now!=null&&r.Now.Kind==Kind.Slide&&e.X/zoom-shift>X0+Wide-24-Track-12&&!sample){Apply(r,new State{Kind=Kind.Slide,Level=Math.Max(0,Math.Min(1,r.Now.Level+Math.Sign(e.Delta)*.05f)),Text=r.Now.Text,Note=r.Now.Note});return;}
            int to=Math.Max(0,Math.Min(Most,scroll-Math.Sign(e.Delta)));if(to!=scroll){scroll=to;over=-1;Invalidate();}
        }
        protected override void OnMouseClick(MouseEventArgs e){
            int id=At(e.Location);if(id<0||e.Button!=MouseButtons.Left||sample)return;
            try{
                if(id<20)Turn(id);else if(id==20)Windows("ms-settings:");else if(id==21){box.Text="";box.Focus();}else if(id==22||id==23)Decide(id==22);
                else{
                    var r=Rows[scroll+id-100];if(r.Now==null||r.Now.Kind==Kind.Open){error=null;if(r.Go!=null)r.Go();return;}if(r.Working)return;
                    if(r.Now.Kind==Kind.Toggle)Apply(r,new State{Kind=Kind.Toggle,On=!r.Now.On,Note=r.Now.Note});else if(r.Now.Kind==Kind.Choice)Choose(r,id);
                }
            }catch(Exception ex){error=ex.Message;Invalidate();}
        }
        void Choose(Row r,int id){
            var s=r.Now;if(menu!=null)menu.Dispose();menu=new ContextMenuStrip{Renderer=new StartMenu.Dark(),ShowImageMargin=false,BackColor=Field,ForeColor=Look.Ink,Font=new Font("Segoe UI",14*zoom,GraphicsUnit.Pixel)};
            for(int i=0;i<s.Options.Count;i++){int at=i;var item=menu.Items.Add((at==s.At?"●  ":"     ")+s.Options[i].Replace("&","&&"),null,delegate{if(at!=s.At)Apply(r,new State{Kind=Kind.Choice,Options=s.Options,At=at,Text=s.Options[at],Note=s.Note});});item.Padding=new Padding((int)(6*zoom),(int)(4*zoom),(int)(10*zoom),(int)(4*zoom));}
            var spot=Spot(id);menu.Show(this,new Point((int)((spot.Right-12+shift)*zoom),(int)((spot.Bottom-4)*zoom)),ToolStripDropDownDirection.BelowLeft);
        }
        protected override bool ProcessCmdKey(ref Message m,Keys key){
            if(until>DateTime.MinValue&&(key==Keys.Enter||key==Keys.Escape)){Decide(key==Keys.Enter);return true;}
            if(key==Keys.Escape){if(box.TextLength>0)box.Text="";else Close();return true;}if(key==(Keys.Control|Keys.F)){box.Focus();box.SelectAll();return true;}
            if((key==Keys.Down||key==Keys.Up)&&box.TextLength==0){Turn(page+(key==Keys.Down?1:-1));return true;}return base.ProcessCmdKey(ref m,key);
        }
        // Whoever simply starts typing is searching.
        protected override void OnKeyPress(KeyPressEventArgs e){base.OnKeyPress(e);if(!box.Focused&&!char.IsControl(e.KeyChar)&&e.KeyChar!=' '){box.Focus();box.AppendText(e.KeyChar.ToString());e.Handled=true;}}

        static readonly Color Side=Color.FromArgb(17,17,20),Field=Color.FromArgb(26,26,30),Card=Color.FromArgb(21,21,24),Over=Color.FromArgb(29,29,33),Lit=Color.FromArgb(38,34,29);
        static void Box(Graphics g,RectangleF r,float radius,Color fill,Color edge){using(var path=Shape.Round(r,radius)){using(var b=new SolidBrush(fill))g.FillPath(b,path);if(edge.A>0)using(var pen=new Pen(edge,1.2f))g.DrawPath(pen,path);}}
        static void Sign(Graphics g,string sign,float size,Color color,RectangleF r){Look.Text(g,sign,"Segoe Fluent Icons",size,color,r,StringAlignment.Center,false);}
        static float Width1(Graphics g,string text,string face,float size){using(var f=new Font(Look.Face(face),size,FontStyle.Regular,GraphicsUnit.Pixel))return g.MeasureString(text,f,1000,StringFormat.GenericTypographic).Width;}
        protected override void OnPaint(PaintEventArgs e){
            Graphics g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.Half;g.TextRenderingHint=TextRenderingHint.AntiAlias;g.Clear(Look.Back);g.ScaleTransform(zoom,zoom);bool typed=box.Text.Trim().Length>0;
            using(var b=new SolidBrush(Side))g.FillRectangle(b,0,0,208,Math.Max(H,ClientSize.Height/zoom+1));Box(g,new RectangleF(12,17,184,36),18,Field,Color.FromArgb(52,48,42));Sign(g,"\uE721",14,Look.Light,new RectangleF(20,17,24,37));if(box.TextLength>0)Sign(g,"\uE711",10,over==21?Look.Light:Look.Quiet,Spot(21));
            for(int i=0;i<pages.Count;i++){var r=Spot(i);bool on=!typed&&i==page;if(on||over==i)Box(g,r,10,on?Lit:Over,Color.Transparent);if(on)Box(g,new RectangleF(r.X,r.Y+10,3,r.Height-20),1.5f,Look.Light,Color.Transparent);Sign(g,pages[i].Icon,16,Look.Light,new RectangleF(r.X+10,r.Y,24,r.Height+1));Look.Text(g,pages[i].Title,on?Bold:Body,15,on?Look.Ink:over==i?Look.Light:Color.FromArgb(214,212,207),new RectangleF(r.X+44,r.Y-1,r.Width-46,r.Height),StringAlignment.Near,false);}
            Look.Text(g,"Einstellungen von Windows",Body,13,over==20?Look.Light:Dim,Spot(20),StringAlignment.Center,false);
            g.TranslateTransform(shift,0);var rows=Rows;string head=typed?"Suche":pages[page].Title,hint=typed?rows.Count==0?"Nichts gefunden. Unten links geht es zu den Einstellungen von Windows.":rows.Count==1?"1 Treffer":rows.Count+" Treffer":pages[page].Hint;
            Look.Text(g,head,Head,27,Look.Ink,new RectangleF(X0-1,20,Wide,42),StringAlignment.Near,false);Look.Text(g,error??hint,Body,14,error!=null?Look.Danger:Dim,new RectangleF(X0,62,Wide,24),StringAlignment.Near,false);
            int n=Seen;for(int i=0;i<n;i++){Paint1(g,rows[scroll+i],Spot(100+i),over==100+i,typed);if(!typed&&scroll+i==mark)using(var path=Shape.Round(Spot(100+i),11))using(var pen=new Pen(Color.FromArgb(200,Look.Light),1.4f))g.DrawPath(pen,path);}
            if(rows.Count>8&&until==DateTime.MinValue){float all=8*Step-7,part=all*8/rows.Count;Box(g,new RectangleF(X0+Wide+8,Head0+(all-part)*scroll/Math.Max(1,Most),4,part),2,Color.FromArgb(80,80,87),Color.Transparent);}
            if(until>DateTime.MinValue){
                var r=new RectangleF(X0,Head0+7*Step,Wide,High);Box(g,r,10,Lit,Look.Blend(Lit,Look.Light,.6f));Look.Text(g,"Bild so behalten?",Bold,15,Look.Ink,new RectangleF(r.X+20,r.Y+8,300,22),StringAlignment.Near,false);Look.Text(g,left==1?"Sonst geht es in 1 Sekunde zurück":"Sonst geht es in "+left+" Sekunden zurück",Body,13.5f,Look.Soft,new RectangleF(r.X+20,r.Y+29,340,20),StringAlignment.Near,false);
                Box(g,Spot(22),18,over==22?Look.Spark:Look.Light,Color.Transparent);Look.Text(g,"Behalten",Bold,14,Look.Back,new RectangleF(Spot(22).X,Spot(22).Y-1,116,36),StringAlignment.Center,false);Look.Text(g,"Zurück",Body,14,over==23?Look.Light:Look.Soft,new RectangleF(Spot(23).X,Spot(23).Y-1,100,36),StringAlignment.Center,false);
            }
        }
        void Paint1(Graphics g,Row r,RectangleF a,bool lit,bool typed){
            var s=sample?r.Sample??Link("Öffnen"):r.Now??(r.Read==null?Link("Öffnen"):null);bool off=s!=null&&s.Kind==Kind.Info;Box(g,a,11,lit?Over:Card,Color.Transparent);
            Sign(g,r.Icon,19,off?Look.Quiet:Look.Light,new RectangleF(a.X+14,a.Y,30,a.Height+1));float end=a.Right-20,room=0;
            if(s!=null){
                if(s.Kind==Kind.Toggle){Box(g,new RectangleF(end-42,a.Y+17,42,22),11,s.On?Look.Light:Color.FromArgb(44,44,49),Color.Transparent);Look.Dot(g,s.On?end-11:end-31,a.Y+28,7.5f,s.On?Look.Back:Look.Quiet);room=54;}
                else if(s.Kind==Kind.Slide){
                    float x=a.Right-24-Track,y=a.Y+a.Height/2,at=x+Track*s.Level;using(var pen=new Pen(Color.FromArgb(50,50,56),4){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(pen,x,y,x+Track,y);if(s.Level>0.004f)using(var pen=new Pen(Look.Light,4){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(pen,x,y,at,y);
                    Look.Glow(g,at,y,20,Look.Light,.5f);Look.Dot(g,at,y,7.5f,Look.Spark);Look.Text(g,s.Text,Body,13,Look.Soft,new RectangleF(x-94,a.Y-1,80,a.Height),StringAlignment.Far,false);room=Track+100;
                }
                else{
                    string text=s.Text;float w=Math.Min(300,Width1(g,text,Body,14)+4);Look.Text(g,text,Body,14,off?Look.Quiet:lit?Look.Spark:Look.Light,new RectangleF(end-w-(off?0:18),a.Y-1,w,a.Height),StringAlignment.Far,false);
                    if(!off)Sign(g,s.Kind==Kind.Choice?"\uE70D":"\uE76C",10,lit?Look.Spark:Look.Light,new RectangleF(end-13,a.Y,14,a.Height+1));room=w+34;
                }
            }
            string note=s!=null&&s.Note!=null?s.Note:r.Note;if(typed)note=r.Page.Title+"  ·  "+note;
            Look.Text(g,r.Title,Body,16,off?Look.Soft:Look.Ink,new RectangleF(a.X+56,a.Y+6,a.Width-76-room,24),StringAlignment.Near,false);Look.Text(g,note,Body,13.5f,Dim,new RectangleF(a.X+56,a.Y+29,a.Width-76-room,20),StringAlignment.Near,false);
        }

        // ---- for the tests
        public static Bitmap Picture(int page,string search,bool live){
            using(var w=new Settings(page,!live,search)){IntPtr force=w.Handle;if(search=="behalten"){w.box.Text="";w.until=DateTime.MaxValue;w.left=9;}if(live){var t=Stopwatch.StartNew();while(t.ElapsedMilliseconds<4000){Application.DoEvents();Thread.Sleep(20);}}var b=new Bitmap(w.Width,w.Height);w.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));return b;}
        }
        public static string Test(){
            var bad=new List<string>();var pages=Make();var names=new HashSet<string>();if(pages.Count!=12||twins.Length!=13)bad.Add("Seiten "+pages.Count);
            using(var bmp=new Bitmap(4,4))using(var g=Graphics.FromImage(bmp))foreach(var p in pages){
                if(p.Rows.Count<4||p.Rows.Count>8)bad.Add(p.Title+" "+p.Rows.Count);
                foreach(var r in p.Rows){if(!names.Add(r.Title))bad.Add("doppelt "+r.Title);if(r.Go==null&&(r.Read==null||r.Set==null))bad.Add("tut nichts "+r.Title);if(Width1(g,r.Title,Body,16)>330)bad.Add("zu lang "+r.Title);if(Width1(g,r.Note,Body,13.5f)>470)bad.Add("Text zu lang "+r.Title);if(r.Icon.Length!=1)bad.Add("Symbol "+r.Title);}
            }
            for(int i=0;i<12;i++)for(int j=0;j<i;j++)if(Spot(i).IntersectsWith(Spot(j)))bad.Add("Seitenleiste");if(Spot(11).Bottom>Spot(20).Top||Spot(107).Bottom>H-4||Spot(20).Bottom>H)bad.Add("Plätze");
            Func<string,string> find=delegate(string t){Row best=null;int top=0;foreach(var p in pages)foreach(var r in p.Rows){int s=Rate(r,t);if(s>top){top=s;best=r;}}return best==null?"":best.Title;};
            foreach(string pair in "hz=Bildwiederholrate,kopfhörer=Ausgabe,wifi=WLAN,passwort=WLAN auswählen,laut=Lautstärke,pin=Anmeldung,quatschwort=".Split(',')){var x=pair.Split('=');if(find(x[0])!=x[1])bad.Add("Suche "+x[0]+": "+find(x[0]));}
            foreach(string pair in "ms-settings:display=0/-1,ms-settings:nightlight=0/4,ms-settings:taskbar=9/6,ms-settings:network-wifi=2/2,ms-settings:personalization=9/-1,ms-settings:easeofaccess-mouse=6/-1,ms-settings:quatsch=-1/-1,ms-settings:=-1/-1,ms-settings:windowsupdate?x=11/-1".Split(new[]{','})){int cut=pair.LastIndexOf('='),row;int at=Place(pair.Substring(0,cut),out row);if(at+"/"+row!=pair.Substring(cut+1))bad.Add("Ziel "+pair+" ist "+at+"/"+row);}
            if(Named(new[]{"System","Bildschirm"})!="ms-settings:display"||Named(new[]{"Netzwerk und Internet","VPN"})!="ms-settings:network-vpn"||Named(new[]{"abc"})!="")bad.Add("Namen");if(Span(0)!="Nie"||Span(1)!="1 Minute"||Span(60)!="1 Stunde"||Span(90)!="1 Std. 30 Min."||Span(120)!="2 Stunden")bad.Add("Zeiten");if(Level(X0+Wide-24)!=1||Level(0)!=0)bad.Add("Regler");return string.Join("; ",bad.ToArray());
        }
        // Writes the values in use once more: shows whether Windows and the devices accept them, without changing anything.
        public static string Again(bool sound){
            var t=new System.Text.StringBuilder();Action<string,Func<string>> run=delegate(string name,Func<string> work){string r;try{r=work();}catch(Exception ex){r="FEHLER "+(ex.InnerException??ex).Message;}t.AppendLine(name+": "+r);};
            if(sound){foreach(bool input in new[]{false,true}){bool i=input;run(i?"Mikrofon":"Ausgabe",delegate{int now;var all=Pc.Sounders(i,out now);if(now<0)return "keines";Pc.Sound(all[now].Id);int then;Pc.Sounders(i,out then);return then==now?"angenommen":"anders";});}return t.ToString();}
            run("Helligkeit",delegate{float v=Pc.Bright(-1);if(v<0)return "nicht regelbar";if(Pc.Bright(v)<0)return "FEHLER abgelehnt";Thread.Sleep(300);return Percent(v)+" -> "+Percent(Pc.Bright(-1));});
            foreach(bool blue in new[]{false,true}){bool b=blue;run(b?"Bluetooth":"WLAN",delegate{var on=Pc.Air(b);if(on==null)return "nicht vorhanden";Pc.Air(b,on.Value);return (on.Value?"an":"aus")+" -> "+(Pc.Air(b)==true?"an":"aus");});}return t.ToString();
        }
        // Reads every value once and changes nothing.
        public static string Values(){
            var t=new System.Text.StringBuilder();foreach(var p in Make())foreach(var r in p.Rows)if(r.Read!=null){var w=Stopwatch.StartNew();string v;try{var s=r.Read();v=s.Kind+" "+(s.Kind==Kind.Toggle?s.On?"an":"aus":s.Text)+(s.Options==null?"":" ["+string.Join(" | ",s.Options.ToArray())+"]");}catch(Exception ex){v="FEHLER "+(ex.InnerException??ex).Message;}t.AppendLine(p.Title+" / "+r.Title+": "+v+"  ("+w.ElapsedMilliseconds+" ms)");}return t.ToString();
        }
    }

    // Whatever opens the settings of Windows (tray, messages, other programs): the own window comes first. Only what was
    // opened from there on purpose stays, and whatever was already open.
    sealed class SettingsGate : IDisposable {
        delegate void Event(IntPtr hook,uint what,IntPtr window,int item,int child,uint thread,uint time);
        delegate bool Each(IntPtr window,IntPtr data);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint from,uint to,IntPtr module,Event call,uint process,uint thread,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] static extern bool EnumWindows(Each call,IntPtr data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr window,System.Text.StringBuilder text,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string kind,string title);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out int process);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,uint message,IntPtr w,IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        readonly Event call;readonly IntPtr hook;readonly HashSet<IntPtr> known=new HashSet<IntPtr>();volatile bool gone=false;
        public SettingsGate(){EnumWindows(delegate(IntPtr w,IntPtr d){if(Frame(w)&&IsWindowVisible(w)&&Ours(w))known.Add(w);return true;},IntPtr.Zero);call=Seen;hook=SetWinEventHook(3,3,IntPtr.Zero,call,0,0,2);}
        static bool Frame(IntPtr w){var b=new System.Text.StringBuilder(64);GetClassName(w,b,64);return b.ToString()=="ApplicationFrameWindow";}
        static bool Ours(IntPtr w){
            IntPtr core=FindWindowEx(w,IntPtr.Zero,"Windows.UI.Core.CoreWindow",null);if(core==IntPtr.Zero)return false;int id;GetWindowThreadProcessId(core,out id);
            try{using(var p=Process.GetProcessById(id))return p.ProcessName.Equals("SystemSettings",StringComparison.OrdinalIgnoreCase);}catch(ArgumentException){return false;}catch(InvalidOperationException){return false;}
        }
        void Seen(IntPtr h,uint what,IntPtr window,int item,int child,uint thread,uint time){
            if(!Frame(window))return;lock(known){known.RemoveWhere(delegate(IntPtr w){return !IsWindow(w);});if(!known.Add(window))return;}
            ThreadPool.QueueUserWorkItem(delegate{try{Look1(window);}catch(Exception ex){Note.Log("Einstellungen von Windows: "+ex.Message);}});
        }
        [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr window,int what);
        [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtr(IntPtr window,int what,IntPtr value);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr window,int key,byte alpha,int flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,System.Text.StringBuilder text,int size);
        static bool Named1(IntPtr w){var b=new System.Text.StringBuilder(64);GetWindowText(w,b,64);string s=b.ToString();return s=="Einstellungen"||s=="Settings";}
        // Out of sight while it is asked which page it shows, so nothing flashes up. It must never stay like that.
        static void Veil(IntPtr w,bool on){long style=GetWindowLongPtr(w,-20).ToInt64();if(on){SetWindowLongPtr(w,-20,new IntPtr(style|0x80000));SetLayeredWindowAttributes(w,0,0,2);}else{SetLayeredWindowAttributes(w,0,255,2);SetWindowLongPtr(w,-20,new IntPtr(style&~0x80000L));}}
        void Look1(IntPtr window){
            int passed=Settings.Seconds-Desk.Get("SettingsPass",0);bool pass=passed>=0&&passed<20||!Settings.Wanted,veil=false;var t=Stopwatch.StartNew();
            try{
                while(!Ours(window)){if(!pass&&!veil&&Named1(window))Veil(window,veil=true);if(gone||t.ElapsedMilliseconds>4000||!IsWindow(window)){lock(known)known.Remove(window);return;}Thread.Sleep(25);}
                if(pass)return;if(!veil)Veil(window,veil=true); // with a pass it stays in "known"
                string target="";long since=-1;while(target.Length==0&&t.ElapsedMilliseconds<4500&&!gone&&IsWindow(window)){
                    bool ready;target=Settings.Named(Heads(window,out ready));if(target.Length>0)break;if(ready&&since<0)since=t.ElapsedMilliseconds;if(since>=0&&t.ElapsedMilliseconds-since>600)break;Thread.Sleep(50);
                }
                if(gone)return;if(Settings.Take(target.Length==0?"ms-settings:":target)){PostMessage(window,0x10,IntPtr.Zero,IntPtr.Zero);lock(known)known.Remove(window);for(int i=0;i<20&&IsWindow(window)&&IsWindowVisible(window);i++)Thread.Sleep(50);}
            }finally{if(veil&&IsWindow(window))Veil(window,false);}
        }
        // The path at the top, for example "System", "Bildschirm". ready: the window is built, the start page has no path.
        public static List<string> Heads(IntPtr window,out bool ready){
            var list=new List<string>();ready=false;try{
                var root=System.Windows.Automation.AutomationElement.FromHandle(window);ready=root.FindFirst(System.Windows.Automation.TreeScope.Descendants,new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty,"PermanentNavigationViewBreadcrumbBar"))!=null;
                if(ready)foreach(System.Windows.Automation.AutomationElement e in root.FindAll(System.Windows.Automation.TreeScope.Descendants,new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ClassNameProperty,"Microsoft.UI.Xaml.Controls.BreadcrumbBarItem"))){string n=e.Current.Name;if(!string.IsNullOrEmpty(n))list.Add(n);}
            }catch(System.Windows.Automation.ElementNotAvailableException){}catch(COMException){}return list;
        }
        public void Dispose(){gone=true;UnhookWinEvent(hook);}
    }

    // Windows + I opens the own window. Every other combination reaches Windows unchanged.
    sealed class SettingsKey : IDisposable {
        readonly KeyHook keys;readonly Control post=new Control();bool swallowed=false;
        public SettingsKey(){IntPtr force=post.Handle;keys=new KeyHook(Key);}
        bool Key(int key,bool down){
            if(key!=0x49)return false;if(!down){bool mine=swallowed;swallowed=false;return mine;}
            if(!KeyHook.Down(0x5B)&&!KeyHook.Down(0x5C)||KeyHook.Down(0x10)||KeyHook.Down(0x11)||KeyHook.Down(0x12))return false;
            if(!swallowed){swallowed=true;StartKeys.Joined=true;post.BeginInvoke(new Action(delegate{KeyHook.keybd_event(0xE8,0,0,IntPtr.Zero);KeyHook.keybd_event(0xE8,0,2,IntPtr.Zero);try{Settings.Show(-1);}catch(Exception ex){Note.Log("Einstellungen öffnen nicht: "+ex.Message);}}));}return true;
        }
        public void Dispose(){keys.Dispose();post.Dispose();}
    }
}
