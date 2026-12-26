using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace DarkCrystal {
    // Page of the setup to choose a pointer pack. The programs go on in the meantime.
    // The choice is kept in State\Cursor.txt; Install-Cursors.ps1 reads it, so a repeated run does not undo it.
    public sealed partial class Welcome {
        const string Standard="DarkCrystal";const int Across=3,Down=6;
        sealed class Pack{public string Name,Title;public string[] Files;public Bitmap Picture;}
        readonly List<Pack> packs=new List<Pack>();readonly QuietButton pointers=new QuietButton();
        bool choosing=false,noRetry=false;int packHover=-1,packFirst=0;float packZoom=0;string chosen=Standard,applied=Standard,note=null;Cursor trial=null;IntPtr trialHandle=IntPtr.Zero;
        string ChoiceFile{get{return Path.Combine(root,"State","Cursor.txt");}}
        void MakeChoose(){
            MakeButton(pointers,"Mauszeiger wählen",delegate{OpenChoose();});
            if(!preview)try{if(File.Exists(ChoiceFile))chosen=applied=File.ReadAllText(ChoiceFile,Encoding.UTF8).Trim();}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        // The setup moves the files from its own folder to Windows while this page may be open.
        string source="";
        string Full(Pack p,int i){
            if(i>=p.Files.Length||p.Files[i]==null)return null;string own=Path.Combine(source,"Cursors",p.Files[i]);
            return File.Exists(own)?own:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"Cursors\\CustomCollection",p.Files[i]);
        }
        void LoadPacks(){
            if(packs.Count>0)return;string home=root;
            if(preview&&!File.Exists(Path.Combine(home,"Schemes.json")))home=Path.Combine(Directory.GetParent(root.TrimEnd('\\')).FullName,"Media\\sources\\$OEM$\\$1\\CustomSetup");source=home;
            foreach(object item in json.Deserialize<object[]>(File.ReadAllText(Path.Combine(home,"Schemes.json"),Encoding.UTF8))){
                var d=(Dictionary<string,object>)item;var files=new List<string>();foreach(object f in (System.Collections.IEnumerable)d["Files"]){string s=Convert.ToString(f);files.Add(s.Length>0?s:null);}
                var p=new Pack{Name=Convert.ToString(d["Name"]),Files=files.ToArray()};p.Title=Pointers.Show(p.Name);packs.Add(p);
            }
            packs.Sort(delegate(Pack a,Pack b){return a.Name==b.Name?0:a.Name==Standard?-1:b.Name==Standard?1:StringComparer.CurrentCultureIgnoreCase.Compare(a.Title,b.Title);});
        }
        void OpenChoose(){
            try{LoadPacks();}catch(Exception ex){Log("Mauszeiger-Auswahl: "+ex);return;}
            choosing=true;hover=packHover=-1;int at=packs.FindIndex(delegate(Pack p){return p.Name==chosen;});packFirst=Math.Max(0,Math.Min(LastRow,at/Across-2));
            Cursor=Cursors.Default;ChooseButtons();Invalidate();
        }
        void CloseChoose(){if(!choosing)return;choosing=false;Try(null);packHover=-1;ChooseButtons();Invalidate();}
        // Which buttons belong to the page that is shown now.
        void ChooseButtons(){
            bool plain=choosing||wlan||phase=="Complete";logs.Visible=pointers.Visible=!plain;folder.Visible=showLog&&!plain;retry.Visible=!plain&&exited&&!noRetry;
            desktop.Text=choosing?"Fertig":exited?"Zum Desktop":"Desktop anzeigen";desktop.Primary=choosing||exited;PlaceButtons();desktop.Invalidate();
        }
        int LastRow{get{return Math.Max(0,(packs.Count+Across-1)/Across-Down);}}
        static RectangleF Cell(int place){return new RectangleF(48+place%Across*290,104+place/Across*67,280,64);}
        int PackAt(Point p){float x=(p.X-left)/zoom,y=(p.Y-top)/zoom;for(int i=0;i<Across*Down&&packFirst*Across+i<packs.Count;i++)if(Cell(i).Contains(x,y))return packFirst*Across+i;return -1;}
        // The mouse itself becomes the pointer of the pack below it.
        void Try(string file){
            IntPtr next=Pointers.Open(file);Cursor made=next==IntPtr.Zero?null:new Cursor(next);Cursor=made??Cursors.Default;
            if(trial!=null)trial.Dispose();if(trialHandle!=IntPtr.Zero)Pointers.DestroyCursor(trialHandle);trial=made;trialHandle=next;
        }
        void ChooseMove(Point p){int at=PackAt(p);if(at==packHover)return;packHover=at;Try(at<0?null:Full(packs[at],0));Invalidate();}
        void ChooseClick(Point p){
            int at=PackAt(p);if(at<0)return;chosen=packs[at].Name;note=null;Invalidate();if(preview)return;
            try{File.WriteAllText(ChoiceFile,chosen,new UTF8Encoding(false));Log("Mauszeiger gewählt: "+chosen);}catch(IOException ex){note=ex.Message;}catch(UnauthorizedAccessException ex){note=ex.Message;}
            ApplyChoice();
        }
        protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);if(!choosing)return;packFirst=Math.Max(0,Math.Min(LastRow,packFirst-Math.Sign(e.Delta)));ChooseMove(e.Location);Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);if(choosing&&packHover>=0){packHover=-1;Try(null);Invalidate();}}
        // Before the setup has registered the packs there is nothing to switch; its own step then uses the choice.
        void ApplyChoice(){
            if(preview||chosen==applied)return;AppRow row=apps.Find(delegate(AppRow a){return a.Setting&&a.Name=="Mauszeiger";});
            if(row==null||row.State=="Waiting"||row.State=="Running")return;string want=chosen;applied=want;
            try{Pointers.Set(want);}catch(Exception ex){note="Dieses Paket ließ sich nicht einstellen.";Log("Mauszeiger: "+ex);}
        }
        void DrawChoose(Graphics g){
            if(packZoom!=zoom){foreach(Pack p in packs)if(p.Picture!=null){p.Picture.Dispose();p.Picture=null;}packZoom=zoom;}
            Look.Text(g,"Mauszeiger wählen","Segoe UI Light",32,Look.Ink,new RectangleF(48,18,500,46),StringAlignment.Near,false);
            Look.Text(g,note??"Fahre über ein Paket, um es auszuprobieren. Ein Klick übernimmt es.","Segoe UI",15,note!=null?Look.Danger:Look.Quiet,new RectangleF(48,64,560,24),StringAlignment.Near,false);
            if(!exited){
                Look.Text(g,completed+" von "+total+" fertig","Segoe UI",15,Look.Quiet,new RectangleF(612,64,300,24),StringAlignment.Far,false);
                float part=Math.Max(0,Math.Min(1,completed/(float)Math.Max(1,total)));using(var rest=new Pen(Look.Rest,2))g.DrawLine(rest,752,50,912,50);if(part>0)using(var pen=new Pen(Look.Light,2))g.DrawLine(pen,752,50,752+160*part,50);
            }
            int[] show={0,14,2,3,5,12};int size=Math.Max(16,(int)Math.Round(27*zoom)),gap=(int)Math.Round(11*zoom);
            for(int i=0;i<Across*Down&&packFirst*Across+i<packs.Count;i++){
                int n=packFirst*Across+i;Pack p=packs[n];var c=Cell(i);bool on=p.Name==chosen,lit=n==packHover;
                if(p.Picture==null){var files=new string[show.Length];for(int k=0;k<show.Length;k++)files[k]=Full(p,show[k]);p.Picture=Pointers.Row(files,size,gap,Look.Back);}
                if(on)Look.Glow(g,c.X+6,c.Y+13,16,Look.Light,.5f);Look.Dot(g,c.X+6,c.Y+13,on?5:3,on?Look.Spark:Color.FromArgb(74,74,81));
                Look.Text(g,p.Title,on?"Segoe UI Semibold":"Segoe UI",15,lit?Look.Light:on?Look.Ink:Look.Soft,new RectangleF(c.X+22,c.Y+1,c.Width-28,24),StringAlignment.Near,false);
                var old=g.Save();g.ResetTransform();g.PixelOffsetMode=PixelOffsetMode.Default;g.DrawImageUnscaled(p.Picture,left+(int)((c.X+22)*zoom),top+(int)((c.Y+28)*zoom));g.Restore(old);
            }
            if(LastRow>0){float h=Down*67-6,part=h*Down/(LastRow+Down),y=106+(h-part)*packFirst/LastRow;using(var pen=new Pen(Color.FromArgb(80,80,87),3){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(pen,930,y,930,y+part);}
        }
        // Preview only.
        void SampleChoose(){for(int i=0;i<apps.Count;i++)apps[i].State=i<4?"Installed":i<7?"Running":"Waiting";completed=4;OpenChoose();packHover=4;}
    }
}
