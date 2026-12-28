using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;
using System.Text;
using System.Security.Cryptography;
using Microsoft.Win32;

internal sealed partial class Setup {
    StudioButton primary,more,auth,updates,details;
    Toggle automatic;
    Bitmap art;
    static double Bell(double x,double m,double w){double a=(x-m)/w;return Math.Exp(-a*a);}
    // The waveform is drawn at the actual display resolution, once per window.
    Bitmap MakeArt(){
        var bitmap=new Bitmap(Unit(824),Unit(200));
        using(var g=Graphics.FromImage(bitmap)){
            Ink.Init(g,zoom);
            using(var wash=new LinearGradientBrush(new Rectangle(0,0,824,202),Ink.C(0x111924),Ink.C(0x0C1922),0f))
                g.FillRectangle(wash,-1,-1,827,204);
            for(int j=0;j<2;j++){
                using(var p=new GraphicsPath()){
                    p.AddEllipse(j==0?380:530,j==0?-95:-130,525,440);
                    using(var brush=new PathGradientBrush(p)){
                        brush.CenterColor=j==0?Color.FromArgb(65,13,159,165):Color.FromArgb(43,54,104,224);
                        brush.SurroundColors=new[]{Color.Transparent};g.FillPath(brush,p);
                    }
                }
            }
            for(int x=400;x<830;x+=14)for(int y=3;y<200;y+=14){
                int a=(int)(45*Bell(x,665,167)*Bell(y,100,99));
                using(var b=new SolidBrush(Color.FromArgb(a,149,221,240)))g.FillEllipse(b,x,y,1.4f,1.4f);
            }
            for(int layer=0;layer<2;layer++){
                for(int j=0;j<=39;j++){
                    double t=j/39.0;
                    var pts=new PointF[235];
                    for(int i=0;i<pts.Length;i++){
                        float x=365+i*2;double dx=x-365;
                        double amp=Bell(x,644,143);double y;
                        if(layer==0){
                            y=108+amp*(28*Math.Sin(dx*.031+t*3.6)+36*Math.Sin(dx*.016-1.6*t+.6))
                                 +10*t-17*Bell(x,804,70);
                        }else{
                            y=105+(9*t-5)*amp+(66+18*t)*amp*Math.Sin(dx*.031+1.50*t-.58)
                                +19*amp*Math.Cos(dx*.048-1.65*t)-14*Bell(x,816,67)*Math.Sin(t*2.7+.3);
                        }
                        pts[i]=new PointF(x,(float)y);
                    }
                    int alpha=(int)((layer==0?34:75)+75*Math.Pow(t,4));
                    using(var br=new LinearGradientBrush(new Rectangle(360,0,500,200),Color.Transparent,Ink.aqua,0f)){
                        var blend=new ColorBlend(5);
                        blend.Positions=new float[]{0,.19f,.43f,.66f,1};
                        blend.Colors=layer==0?
                          new[]{Color.FromArgb(0,80,150,253),Color.FromArgb(0,80,150,253),Color.FromArgb(alpha,89,140,251),Color.FromArgb(alpha,89,140,251),Color.FromArgb(15,107,139,255)}:
                          new[]{Color.FromArgb(0,66,236,207),Color.FromArgb(0,66,236,207),Color.FromArgb(alpha,47,218,206),Color.FromArgb(Math.Min(255,alpha+29),95,255,214),Color.FromArgb(alpha,27,174,230)};
                        br.InterpolationColors=blend;
                        using(var pen=new Pen(br,j==39?1.65f:.84f))g.DrawLines(pen,pts);
                    }
                }
            }
        }
        return bitmap;
    }
    void BuildWindow(){
        LayoutWindow("Scope Audio RTX   ·   Einrichtung",824,642);
        art=MakeArt();Disposed+=delegate{art.Dispose();};scene=PaintScene;
        primary=ButtonAt(31,197,201,45,"Automatisch laden",Primary,Tone.Solid,"download");
        more=ButtonAt(241,197,128,45,"Optionen",Options,Tone.Secondary,"","down");
        auth=ButtonAt(605,15,188,38,"NVIDIA verbinden",Login,Tone.Secondary,"user");
        ButtonAt(479,15,114,38,"Anleitung",()=>Process.Start(Package("Anleitung","START.txt")),Tone.Bare,"guide");
        details=ButtonAt(694,520,99,36,"Details",Details,Tone.Bare,"","arrow");
        automatic=ToggleAt(31,592,340,"Beim Öffnen nach NVIDIA-Updates suchen");
        updates=ButtonAt(607,591,186,37,"NVIDIA-Updates",()=>Updates(false),Tone.Bare,"refresh");
        AcceptButton=primary;
    }
    void DragFeedback(bool value){if(dragging==value)return;dragging=value;Invalidate();}
    bool Done {get{return verified&&installed;}}
    bool CanTest {get{return hasModels&&!verified&&!probeFailed;}}
    void Primary(){
        if(job!=null){
            job.Cancel();Say("Abbruch angefordert. Bereits geprüfte Dateien bleiben erhalten.");return;
        }
        if(Done)Close();
        else if(verified)Install();
        else if(CanTest)Test();
        else InstallAll();
    }
    void RefreshFeedback(){
        if(IsDisposed)return;
        details.AccessibleDescription=message;
        Invalidate(Area(24,507,666,66));
    }
    void RefreshUi(){
        if(IsDisposed||primary==null)return;
        bool busy=job!=null;
        primary.glyph=busy?"close":Done?"ok":verified?"plug":CanTest?"test":"download";
        primary.Text=busy?(job.IsCancellationRequested?"Abbruch läuft …":"Abbrechen"):
            Done?"Schließen":verified?(legacy?"VST3 aktualisieren":"VST3 installieren"):CanTest?"Effekte testen":"Automatisch laden";
        primary.Enabled=!busy||!job.IsCancellationRequested;
        auth.Text=Ngc.IsKey(key)?"NGC-Zugang ändern":"NVIDIA verbinden";
        more.Enabled=auth.Enabled=updates.Enabled=details.Enabled=!busy;
        AccessibleDescription=Headline()+". "+message;
        Invalidate(true);
    }
    string Headline(){
        if(dragging)return "Lokale Dateien importieren";
        switch(stage){
        case Stage.Updates:return "Updates werden gesucht";
        case Stage.Probe:return "Audioeffekte testen";
        case Stage.Import:return "SDK importieren";
        case Stage.Models:return "KI-Modelle laden";
        case Stage.Download:return "NVIDIA-SDK laden";
        }
        return Done?"Alles eingerichtet":verified?(legacy?"Bereit zum Update":"Bereit zur Installation"):CanTest?"Audioeffekte testen":
          installed&&hasSdk?"Modelle ergänzen":"Audioeffekte einrichten";
    }
    string Subtitle(){
        if(dragging)return "Lass die ZIP oder den SDK-Ordner hier los.";
        switch(stage){
        case Stage.Updates:return "Vergleiche die Versionen mit dem NVIDIA-Katalog.";
        case Stage.Probe:return "Das Prüfsignal läuft lokal auf deiner Grafikkarte.";
        case Stage.Import:return "Dateien und Prüfsummen werden kontrolliert.";
        case Stage.Models:return "Die Einrichtung lädt und prüft die Dateien.";
        case Stage.Download:return "Die Einrichtung lädt die Windows-Version von NVIDIA.";
        }
        return Done?"Du kannst die Einrichtung jetzt schließen.":
            verified?"Beende Wave Link, bevor du das Plugin installierst.":
            CanTest?"Teste alle drei Effekte ohne Mikrofonaufnahme.":
            hasSdk?"Fehlende Modelle direkt von NVIDIA laden.":"SDK und KI-Modelle direkt von NVIDIA laden.";
    }
    void PaintScene(Graphics g){
        if(g.IsVisible(new Rectangle(0,0,824,68))){
            Ink.Glyph(g,"mark",32,18,31,Ink.aqua);
            Ink.Text(g,"Scope Audio",76,13,155,40,21,Ink.white,true);
            float rx=76+Ink.Width(g,"Scope Audio",21,true)+7;
            Ink.Text(g,"RTX",rx,13,49,40,21,Ink.aqua,true);
            Ink.Text(g,"0.1.2",rx+58,16,63,36,13,Ink.dim);
            Ink.Rule(g,0,67,824,Ink.line);
        }
        if(g.IsVisible(new Rectangle(0,68,824,201))){
            g.DrawImage(art,new Rectangle(0,68,824,200));
            Ink.Text(g,"WAVE LINK     /     WINDOWS x64     /     48 kHz",32,89,450,21,12,Ink.aqua,true);
            Ink.Text(g,Headline(),30,113,507,46,33,Ink.white,true);
            Ink.Text(g,Subtitle(),32,158,459,24,15,Ink.soft);
            Ink.Rule(g,0,267,824,Ink.line);
        }
        if(g.IsVisible(new Rectangle(30,289,764,215))){
            Ink.Rect(g,32,291,760,210,15,Ink.card,dragging?Ink.aqua:Ink.line);
            Ink.Rule(g,51,361,722,Ink.line);Ink.Rule(g,51,431,722,Ink.line);
            bool coreRunning=stage==Stage.Import||stage==Stage.Download;
            Row(g,291,"chip",Ink.aqua,"NVIDIA Audio Effects SDK","Version 3.1.0.27  ·  Windows x64",
                coreRunning?stage==Stage.Import?"Import läuft":"Download":hasSdk?"Erkannt":"Ausstehend",coreRunning?1:hasSdk?2:0);
            bool modelRunning=stage==Stage.Models||stage==Stage.Probe;
            Row(g,361,"wave",Ink.sky,"KI-Modelle für RTX 4080","Geräuschunterdrückung, Raumecho und Studio Voice",
                modelRunning?stage==Stage.Probe?"Im Test":"Download":verified?"Geprüft":probeFailed?"Test fehlgeschlagen":hasModels?"Vorhanden":"Ausstehend",
                modelRunning?1:verified?2:probeFailed?3:hasModels?1:0);
            Row(g,431,"plug",Ink.C(0xB6A1FF),"Scope Audio RTX","VST3-Plugin für Elgato Wave Link",
                installed?"Installiert":legacy?"Update verfügbar":verified?"Bereit":"Ausstehend",installed?2:verified||legacy?1:0);
        }
        if(g.IsVisible(new Rectangle(18,509,670,67))){
            bool busy=job!=null;
            Color color=notice==Note.Error?Ink.amber:notice==Note.Success||busy?Ink.aqua:Ink.soft;
            Ink.Glyph(g,notice==Note.Error?"warn":notice==Note.Success?"ok":"info",34,529,19,color);
            string first=message.Split('\r','\n')[0];
            if(busy){
                Ink.Text(g,first,64,516,533,26,13,Ink.soft);
                Ink.Text(g,percent>0?percent+" %":"",602,516,72,26,13,Ink.aqua,true,StringAlignment.Far);
                Ink.Rect(g,65,549,609,4,2,Ink.line);
                if(percent>0)Ink.Rect(g,65,549,Math.Max(5,609*percent/100f),4,2,Ink.aqua);
            }else{
                Ink.Text(g,first,64,514,604,48,14,notice==Note.Error?Ink.amber:Ink.soft,false,StringAlignment.Near,true);
            }
        }
        Ink.Rule(g,0,577,824,Ink.line);
    }
    static void Row(Graphics g,int y,string icon,Color accent,string label,string note,string badge,int status){
        Ink.Rect(g,52,y+15,40,40,11,Color.FromArgb(23,accent));
        Ink.Glyph(g,icon,61,y+24,22,accent);
        Ink.Text(g,label,108,y+12,480,23,15,Ink.white,true);
        Ink.Text(g,note,108,y+35,491,21,13,Ink.soft);
        Color c=status==1?Ink.sky:status==2?Ink.aqua:status==3?Ink.amber:Ink.soft;
        float tw=Ink.Width(g,badge,12,true),w=tw+40,x=772-w;
        Ink.Rect(g,x,y+21,w,28,14,Color.FromArgb(status==0?19:25,c));
        if(status==2)Ink.Glyph(g,"ok",x+10,y+28,14,c);
        else using(var b=new SolidBrush(status==0?Ink.dim:c))g.FillEllipse(b,x+13,y+32,6,6);
        Ink.Text(g,badge,x+26,y+19,w-28,32,12,c,true);
    }

    StudioWindow Dialog(string name,int width,int height){
        var d=new StudioWindow();
        d.LayoutWindow(name+"   ·   Scope Audio RTX",width,height,zoom);
        d.FormBorderStyle=FormBorderStyle.FixedDialog;d.ShowInTaskbar=false;
        d.StartPosition=FormStartPosition.CenterParent;d.MinimizeBox=false;
        d.KeyPreview=true;d.KeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.KeyCode==Keys.Escape){e.Handled=true;d.DialogResult=DialogResult.Cancel;}
        };
        return d;
    }
    void Options(){
        Action next=null;
        using(var d=Dialog("Weitere Optionen",526,411)){
            d.scene=delegate(Graphics g){
                Ink.Text(g,"Weitere Optionen",24,18,470,40,23,Ink.white,true);
                Ink.Text(g,"Lokale Dateien",24,71,460,24,15,Ink.white,true);
                Ink.Text(g,"Du kannst eine ZIP auch direkt ins Hauptfenster ziehen.",24,95,475,23,14,Ink.soft);
                Ink.Text(g,"NVIDIA und Wave Link",24,189,460,24,15,Ink.white,true);
                Ink.Rule(g,24,335,478,Ink.line);
            };
            Func<Action,Action> pick=action=>()=>{next=action;d.DialogResult=DialogResult.OK;};
            d.ButtonAt(23,129,232,41,"ZIP auswählen …",pick(ChooseZip));
            d.ButtonAt(269,129,233,41,"Ordner wählen …",pick(ChooseFolder));
            d.ButtonAt(23,224,232,41,"NVIDIA-Katalog",pick(()=>Process.Start(Ngc.Catalog)),Tone.Secondary,"link");
            d.ButtonAt(269,224,233,41,"SDK-Ordner öffnen",pick(()=>Process.Start("explorer.exe","\""+folder+"\""))).Enabled=hasSdk;
            d.ButtonAt(23,276,232,41,"Automatisch laden",pick(InstallAll),Tone.Secondary,"download");
            d.ButtonAt(269,276,233,41,"Effekte testen",pick(Test),Tone.Secondary,"test").Enabled=hasSdk;
            d.ButtonAt(379,351,124,39,"Zurück",()=>d.Close(),Tone.Secondary);
            if(d.ShowDialog(this)!=DialogResult.OK)return;
        }
        if(next!=null)next();
    }
    string ReportBody(){
        var s=new StringBuilder(message);
        if(probeDetail.Length>0&&!message.Contains(probeDetail))s.Append("\r\n\r\nEffekttest\r\n").Append(probeDetail);
        if(updateDetail.Length>0&&!message.Contains(updateDetail))s.Append("\r\n\r\nLetzte Updateprüfung\r\n").Append(updateDetail);
        s.Append("\r\n\r\nNVIDIA Audio Effects SDK\r\n").Append(hasSdk?folder:"Noch kein SDK erkannt");
        s.Append("\r\n\r\nVST3-Installationsziel\r\n").Append(target);
        return s.ToString();
    }
    void Details(){
        using(var d=Dialog("Details",660,448)){
            d.scene=delegate(Graphics g){
                Ink.Text(g,"Details",24,16,600,42,23,Ink.white,true);
                Ink.Rect(g,24,67,612,294,12,Ink.card,Ink.line);
            };
            var readout=new TextBox{ReadOnly=true,Multiline=true,WordWrap=true,ScrollBars=ScrollBars.Vertical,
                BorderStyle=BorderStyle.None,ForeColor=Ink.white,BackColor=Ink.card,Text=ReportBody(),Font=Ink.Face(14*d.zoom),
                Bounds=d.Area(38,81,585,266),AccessibleName="Meldung, Effekttest und Dateipfade",TabStop=false};
            d.Controls.Add(readout);
            d.AcceptButton=d.ButtonAt(506,382,131,41,"Schließen",()=>d.Close(),Tone.Secondary);
            d.ActiveControl=(Control)d.AcceptButton;d.ShowDialog(this);
        }
    }
    StudioWindow LoginWindow(){
        var d=Dialog("NVIDIA NGC",556,449);
        bool has=Ngc.IsKey(key);
        d.scene=delegate(Graphics g){
            Ink.Glyph(g,"key",26,28,25,Ink.aqua);
            Ink.Text(g,"NVIDIA verbinden",64,17,460,45,24,Ink.white,true);
            Ink.Text(g,"Öffne NVIDIA NGC im Browser. Wähle „Generate Personal Key“ und gib „NGC Catalog“ für den Download frei.",26,74,504,51,15,Ink.soft,false,StringAlignment.Near,true);
            Ink.Text(g,"Persönlicher NGC-Schlüssel",26,205,500,24,14,Ink.white,true);
            Ink.Rect(g,27,235,501,43,9,Ink.card,Ink.C(0x394857));
            Ink.Text(g,"Ohne Speicherung gilt der Schlüssel nur bis zum Schließen.",27,328,505,24,13,Ink.dim);
            Ink.Rule(g,26,365,504,Ink.line);
        };
        d.ButtonAt(25,139,265,42,"Schlüssel bei NVIDIA erstellen",()=>Process.Start(Ngc.Portal),Tone.Secondary,"link");
        var entry=new TextBox{UseSystemPasswordChar=true,MaxLength=512,BorderStyle=BorderStyle.None,
            BackColor=Ink.card,ForeColor=Ink.white,Font=Ink.Face(17*d.zoom),Bounds=d.Area(38,245,478,25),
            AccessibleName="Persönlicher NGC-Schlüssel",TabIndex=1};
        d.Controls.Add(entry);
        var keep=d.ToggleAt(26,291,503,"Für mein Windows-Konto verschlüsselt speichern");
        if(has)d.ButtonAt(25,384,146,40,"Zugang löschen",()=>{
            if(!testing)using(var k=Registry.CurrentUser.CreateSubKey(reg))k.DeleteValue("NgcProtected",false);
            key="";entry.Clear();d.DialogResult=DialogResult.Cancel;
            Say("Lokaler Schlüssel entfernt. Den Schlüssel selbst kannst du bei NVIDIA widerrufen.");
        },Tone.Bare);
        d.ButtonAt(187,384,117,40,"Abbrechen",()=>{d.DialogResult=DialogResult.Cancel;},Tone.Bare);
        d.AcceptButton=d.ButtonAt(312,383,218,42,"Schlüssel übernehmen",()=>{
            var s=entry.Text.Trim();
            if(!Ngc.IsKey(s)){MessageBox.Show(d,"Erwartet wird ein persönlicher NGC-Schlüssel mit dem Präfix nvapi-.","NVIDIA NGC");return;}
            if(!testing)using(var k=Registry.CurrentUser.CreateSubKey(reg)){
                if(keep.Checked){
                    var bytes=Encoding.UTF8.GetBytes(s);
                    try{k.SetValue("NgcProtected",ProtectedData.Protect(bytes,purpose,DataProtectionScope.CurrentUser),RegistryValueKind.Binary);}
                    finally{Array.Clear(bytes,0,bytes.Length);}
                }else k.DeleteValue("NgcProtected",false);
            }
            key=s;entry.Clear();d.DialogResult=DialogResult.OK;
        },Tone.Solid);
        d.FormClosed+=delegate{entry.Clear();};
        d.ActiveControl=entry;return d;
    }
    void Login(){
        using(var d=LoginWindow()){
            if(d.ShowDialog(this)==DialogResult.OK)
                Say("NGC-Schlüssel übernommen. Der Zugriff wird beim nächsten Kontakt mit NVIDIA geprüft.");
            else RefreshUi();
        }
    }
}
