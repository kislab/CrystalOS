using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace DarkCrystal {
    // Daily reference rates of the European Central Bank. Loaded only when somebody converts money; the request contains no amounts.
    static class Rates {
        public sealed class Table{public DateTime Day;public readonly Dictionary<string,double> PerEuro=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);}
        static volatile Table table=null;static int busy=0;static DateTime tried=DateTime.MinValue;public static volatile bool Failed=false;public static Action Loaded=null;
        static string Store{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CrystalOS\\Kurse.xml");}}
        public static Table Read(string xml){
            var day=Regex.Match(xml,@"time=['""](\d{4}-\d\d-\d\d)['""]");if(!day.Success)return null;var t=new Table{Day=DateTime.ParseExact(day.Groups[1].Value,"yyyy-MM-dd",CultureInfo.InvariantCulture)};
            foreach(Match m in Regex.Matches(xml,@"currency=['""]([A-Z]{3})['""]\s+rate=['""]([\d.]+)['""]")){double v;if(double.TryParse(m.Groups[2].Value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out v)&&v>0)t.PerEuro[m.Groups[1].Value]=v;}
            if(t.PerEuro.Count<5)return null;t.PerEuro["EUR"]=1;return t;
        }
        // What is known at once; a newer list comes later through "Loaded".
        public static Table Get(){
            try{if(table==null&&File.Exists(Store))table=Read(File.ReadAllText(Store));
                bool old=table==null||!File.Exists(Store)||(DateTime.Now-File.GetLastWriteTime(Store)).TotalHours>12;if(old&&(DateTime.Now-tried).TotalSeconds>60&&Interlocked.Exchange(ref busy,1)==0){tried=DateTime.Now;Failed=false;ThreadPool.QueueUserWorkItem(delegate{Load();});}
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return table;
        }
        public static string Fetch(){
            ServicePointManager.SecurityProtocol|=(SecurityProtocolType)3072;var r=(HttpWebRequest)WebRequest.Create("https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml");r.Timeout=r.ReadWriteTimeout=8000;r.UserAgent="Rates/1.0";
            using(var a=r.GetResponse())using(var s=new StreamReader(a.GetResponseStream(),Encoding.UTF8)){var b=new char[200000];int n=s.ReadBlock(b,0,b.Length);return new string(b,0,n);}
        }
        static void Load(){
            try{string xml=Fetch();var t=Read(xml);if(t==null)throw new InvalidDataException("unbekanntes Format");table=t;Directory.CreateDirectory(Path.GetDirectoryName(Store));File.WriteAllText(Store,xml);}
            catch(Exception ex){Failed=true;Note.Log("Kurse: "+ex.Message);}
            finally{Interlocked.Exchange(ref busy,0);}var done=Loaded;if(done!=null)done();
        }
    }

    // "5 km in meilen", "100 dollar", "30 °c in f"
    static class Units {
        sealed class Unit{public string Kind,Name,Default;public double Factor,Shift;public string Code;}
        // kind | factor to the base unit | name | aliases | target when none is typed | shift
        const string list=@"l|1|m|m,meter
l|1000|km|km,kilometer
l|0.01|cm|cm,zentimeter
l|0.001|mm|mm,millimeter
l|1609.344|Meilen|mi,meile,meilen,mile,miles|km
l|1852|Seemeilen|sm,nm,seemeile,seemeilen|km
l|0.0254|Zoll|zoll,inch,in,"",″|cm
l|0.3048|Fuß|ft,fuß,fuss,foot,feet|m
l|0.9144|Yard|yd,yard,yards|m
g|1|g|g,gramm
g|1000|kg|kg,kilo,kilogramm
g|0.001|mg|mg,milligramm
g|1000000|t|t,tonne,tonnen
g|500|Pfund|pfund|kg
g|453.59237|lb|lb,lbs,pound,pounds|kg
g|28.349523125|Unzen|oz,unze,unzen|g
t|1|°C|c,°c,celsius,grad|°f
t|0.5555555555555556|°F|f,°f,fahrenheit|°c|-32
t|1|K|k,kelvin|°c|-273.15
v|1|l|l,liter
v|0.001|ml|ml,milliliter
v|0.01|cl|cl,zentiliter
v|1000|m³|m³,m3,kubikmeter
v|3.785411784|Gallonen (US)|gal,gallone,gallonen,gallon,gallons|l
v|0.2365882365|Tassen (US)|tasse,tassen,cup,cups|ml
a|1|m²|m²,m2,qm,quadratmeter
a|1000000|km²|km²,km2,qkm,quadratkilometer
a|10000|ha|ha,hektar
a|4046.8564224|Acre|acre,acres|m²
a|0.09290304|Quadratfuß|sqft,quadratfuß,quadratfuss|m²
s|0.2777777777777778|km/h|km/h,kmh
s|1|m/s|m/s,ms
s|0.44704|mph|mph|km/h
s|0.5144444444444445|Knoten|kn,knoten,kt,knots|km/h
d|1|Byte|byte,bytes,b
d|1000|KB|kb
d|1000000|MB|mb
d|1000000000|GB|gb
d|1000000000000|TB|tb
d|1048576|MiB|mib|mb
d|1073741824|GiB|gib|gb
d|1099511627776|TiB|tib|tb
z|1|s|s,sek,sekunde,sekunden
z|60|min|min,minute,minuten
z|3600|h|h,std,stunde,stunden
z|86400|Tage|tag,tage,tagen
z|604800|Wochen|woche,wochen|tage
z|31557600|Jahre|jahr,jahre,jahren|tage
e|1|J|j,joule
e|1000|kJ|kj,kilojoule|kcal
e|4184|kcal|kcal,kalorien|kj
e|3600000|kWh|kwh,kilowattstunde,kilowattstunden
p|1|W|w,watt
p|1000|kW|kw,kilowatt|ps
p|735.49875|PS|ps|kw
b|1|bar|bar
b|0.0689475729|psi|psi|bar
b|0.001|hPa|hpa,mbar";
        const string money="€,euro,euros=EUR;$,dollar,dollars,us-dollar=USD;£,pfund=GBP;¥,yen=JPY;franken=CHF;zloty=PLN;lira=TRY;forint=HUF;won=KRW;rand=ZAR;yuan=CNY;baht=THB;rupien=INR;real=BRL";
        static readonly Dictionary<string,Unit> units=new Dictionary<string,Unit>(),coins=new Dictionary<string,Unit>();
        static Units(){
            foreach(string line in list.Split('\n')){var p=line.Trim().Split('|');var u=new Unit{Kind=p[0],Factor=double.Parse(p[1],CultureInfo.InvariantCulture),Name=p[2],Default=p.Length>4?p[4]:null,Shift=p.Length>5?double.Parse(p[5],CultureInfo.InvariantCulture):0};foreach(string a in p[3].Split(','))units[a]=u;}
            foreach(string part in money.Split(';')){var p=part.Split('=');foreach(string a in p[0].Split(','))coins[a]=Coin(p[1]);}
        }
        static Unit Coin(string code){return new Unit{Kind="money",Code=code,Name=code=="EUR"?"€":code=="USD"?"$":code,Default=code=="EUR"?"usd":"eur"};}
        static Unit Money(string word,Rates.Table t){Unit u;if(coins.TryGetValue(word,out u))return u;return word.Length==3&&(t==null?" eur usd gbp jpy chf pln try sek nok dkk czk huf cad aud cny ".Contains(" "+word+" "):t.PerEuro.ContainsKey(word))?Coin(word.ToUpperInvariant()):null;}
        static bool Number(string text,out double v){
            if(text.IndexOf(',')>=0)text=text.Replace(".","").Replace(',','.');else if(Regex.IsMatch(text,@"^-?[1-9]\d{0,2}(\.\d{3})+$"))text=text.Replace(".","");
            return double.TryParse(text,NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out v)&&!double.IsInfinity(v)&&Math.Abs(v)<1e15;
        }
        public static string Plain(double v,bool cash){
            double a=Math.Abs(v);int digits=cash&&a>=.1||a>=1000?2:a>=1?4:a==0?0:Math.Min(12,3-(int)Math.Floor(Math.Log10(a)));
            string s=Math.Round(v,digits).ToString(cash&&a>=.1?"#,0.00":"#,0."+new string('#',Math.Max(1,digits)),CultureInfo.GetCultureInfo("de-DE"));return s=="-0"?"0":s;
        }
        public static Search.Hit Answer(string text){return Answer(text,null,true);}
        public static Search.Hit Answer(string text,Rates.Table rates,bool live){
            text=Regex.Replace(text.Trim().ToLowerInvariant(),@"^([$€£¥])\s*([\d.,]+)","$2 $1");
            var m=Regex.Match(text,@"^(-?\d[\d.,]*)\s*([^\d\s.,\-+*/][^\s]*)(?:\s+(?:in|zu|nach|to|=|sind)(?:\s+(\S+))?)?$");double value;if(!m.Success||!Number(m.Groups[1].Value,out value))return null;string from=m.Groups[2].Value,to=m.Groups[3].Value;
            Unit a,b=null;if(units.TryGetValue(from,out a)){string goal=to.Length>0?to:a.Default;if(goal!=null&&units.TryGetValue(goal,out b)&&b.Kind==a.Kind&&b!=a){
                double v=((value+a.Shift)*a.Factor)/b.Factor-b.Shift;if(a.Kind=="t"&&(value+a.Shift)*a.Factor<(a.Name=="K"?-273.15-1e-9:-273.15))return null;return Hit(value,a,v,b,false,"Eingabe kopiert es");}}
            // "pfund" is a weight and a currency; here only the currency is left.
            a=Money(from,rates);if(a==null)return null;if(live){rates=Rates.Get();a=Money(from,rates);if(a==null)return null;}b=Money(to.Length>0?to:a.Default,rates);if(b==null||b.Code==a.Code)return null;
            if(rates==null)return new Search.Hit{Name=Rates.Failed?"Kurse sind gerade nicht erreichbar":"Kurse werden geladen …",Kind="Währung",Target="",Score=200};
            double x,y;if(!rates.PerEuro.TryGetValue(a.Code,out x)||!rates.PerEuro.TryGetValue(b.Code,out y))return null;return Hit(value,a,value/x*y,b,true,"Kurs vom "+rates.Day.ToString("d.M.yyyy"));
        }
        static Search.Hit Hit(double value,Unit a,double result,Unit b,bool cash,string kind){string r=Plain(result,cash);return new Search.Hit{Name=Plain(value,false)+" "+a.Name+" = "+r+" "+b.Name,Kind=kind,Target="copy:"+r,Score=200};}
        public static Rates.Table Sample(){return Rates.Read("<Cube time='2026-12-23'><Cube currency='USD' rate='1.25'/><Cube currency='GBP' rate='0.8'/><Cube currency='JPY' rate='160'/><Cube currency='CHF' rate='0.95'/><Cube currency='PLN' rate='4.2'/></Cube>");}
        public static string Test(){
            var t=Sample();var bad=new List<string>();Action<string,string> is1=delegate(string text,string result){var h=Answer(text,t,false);string r=h==null?null:h.Target.Substring(5);if(r!=result)bad.Add(text+" -> "+(r??"nichts"));};
            is1("5 km in meilen","3,1069");is1("5 Meilen","8,0467");is1("1,5 kg in g","1.500");is1("1.500 g in kg","1,5");is1("1.5 l in ml","1.500");is1("30 °C in F","86");is1("212 f","100");is1("-40 c in f","-40");is1("0 k","-273,15");is1("20 grad in k","293,15");is1("-300 c in f",null);is1("27 zoll","68,58");is1("5 in in cm","12,7");is1("100 km/h in m/s","27,7778");
            is1("2 gib","2,1475");is1("150 ps","110,3248");is1("90 min in std","1,5");is1("2 pfund","1");is1("2 pfund in euro","2,50");is1("100 dollar","80,00");is1("$100","80,00");is1("1.000 € in yen","160.000,00");is1("10 chf in usd","13,16");is1("1 jpy","0,00625");
            is1("5 km in kg",null);is1("5 km",null);is1("7 zip",null);is1("5 euro in euro",null);is1("3*4",null);is1("steam",null);is1("5 xyz in eur",null);is1("0,002 mm in m","0,000002");if(Rates.Read("<html>")!=null)bad.Add("Unsinn als Kurse gelesen");return string.Join("; ",bad.ToArray());
        }
    }
}
