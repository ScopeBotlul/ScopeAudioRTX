using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Net;
using System.Net.Http;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32;

[assembly:System.Reflection.AssemblyVersion("0.1.2.0")]
[assembly:System.Reflection.AssemblyProduct("Scope Audio RTX")]
[assembly:System.Reflection.AssemblyDescription("Scope Audio RTX – Einrichtung für Wave Link")]
internal sealed partial class Setup : StudioWindow {
    internal const string reg=@"Software\Scope Audio\RTX";
    const string vst="ScopeAudioRTX.vst3";
    readonly string storage;
    readonly string localZip=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads",Core.Archive);
    readonly string target=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),"VST3",vst);
    enum Stage { Idle, Download, Models, Import, Probe, Updates }
    enum Note { Info, Success, Error }
    Stage stage;
    Note notice;
    int percent;
    string message="",updateDetail="",probeDetail="";
    bool hasSdk,hasModels,verified,installed,legacy,dragging,probeFailed;
    bool HasKey(){if(!Ngc.IsKey(key))Login();return Ngc.IsKey(key);}
    readonly bool testing;
    internal string folder="",key="";
    internal CancellationTokenSource job;
    static readonly byte[] purpose=Encoding.UTF8.GetBytes("Scope Audio RTX NGC user download");
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Files {public IntPtr window; public uint function;
        [MarshalAs(UnmanagedType.LPWStr)]public string from;
        [MarshalAs(UnmanagedType.LPWStr)]public string to;
        public ushort flags; [MarshalAs(UnmanagedType.Bool)]public bool aborted;
        public IntPtr mappings;public string title;}
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern int SHFileOperation(ref Files files);
    static string Binary(string root){return Path.Combine(root,@"Contents\x86_64-win",vst);}
    string Package(string name,string relative){
        string path=Path.Combine(storage,"Setup-0.1.2",relative);Directory.CreateDirectory(Path.GetDirectoryName(path));
        string part=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var src=Core.Resource(name))using(var dst=File.Open(part,FileMode.CreateNew,FileAccess.Write,FileShare.None))src.CopyTo(dst);
            if(!File.Exists(path))File.Move(part,path);
            else if(Core.Hash(path)!=Core.Hash(part))throw new IOException("Abweichende Datei im Einrichtungsordner. Es wurde nichts überschrieben.");
            return path;
        }finally{if(File.Exists(part))File.Delete(part);}
    }
    void SaveFolder(){
        if(!testing&&Core.Valid(folder,false))using(var k=Registry.CurrentUser.CreateSubKey(reg))k.SetValue("SdkRoot",folder);
    }
    static bool ModelsPresent(string path){
        try{
            return Ngc.Effects.All(f=>{
                string dir=Path.Combine(path,"features","nvafx"+f.Replace("_",""));
                return Directory.EnumerateFiles(Path.Combine(dir,"models","ada"),"*.trtpkg").Any()
                    && Directory.EnumerateFiles(Path.Combine(dir,"bin"),"*.dll").Any();
            });
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    bool SamePlugin(){
        try{
            if(!File.Exists(Binary(target)))return false;
            string hash=Core.Hash(Binary(target));
            using(var h=SHA256.Create())using(var stream=Core.Resource("Plugin"))
                return hash==Core.Hex(h.ComputeHash(stream));
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    void SelectPath(string path){
        folder=path;hasSdk=true;hasModels=ModelsPresent(path);
        verified=probeFailed=false;probeDetail="";
        SaveFolder();RefreshUi();
    }
    internal static string[] Paths(IDataObject data){
        if(data==null||!data.GetDataPresent(DataFormats.FileDrop))return null;
        var paths=data.GetData(DataFormats.FileDrop) as string[];
        return paths!=null&&paths.Length==1&&(Directory.Exists(paths[0])||paths[0].EndsWith(".zip",StringComparison.OrdinalIgnoreCase))?paths:null;
    }
    internal void OnFiles(object sender,DragEventArgs args){
        DragFeedback(false);
        if(job!=null)return;
        var paths=Paths(args.Data);if(paths!=null)Import(paths[0]);
    }
    void EnableDrop(Control c){
        c.AllowDrop=true;
        c.DragEnter+=delegate(object sender,DragEventArgs a){
            a.Effect=job==null&&Paths(a.Data)!=null?DragDropEffects.Copy:DragDropEffects.None;
            DragFeedback(a.Effect==DragDropEffects.Copy);
        };
        c.DragLeave+=delegate{DragFeedback(false);};c.DragDrop+=OnFiles;
        foreach(Control child in c.Controls)EnableDrop(child);
    }
    void ChooseZip(){
        using(var picker=new OpenFileDialog{Title="NVIDIA Audio Effects SDK für Windows x64",Filter="NVIDIA SDK (*.zip)|*.zip",Multiselect=false}){
            if(File.Exists(localZip)){picker.InitialDirectory=Path.GetDirectoryName(localZip);picker.FileName=Path.GetFileName(localZip);}
            if(picker.ShowDialog(this)==DialogResult.OK)Import(picker.FileName);
        }
    }
    void ChooseFolder(){
        using(var picker=new FolderBrowserDialog{Description="Entpackten NVIDIA AFX SDK-Hauptordner auswählen",ShowNewFolderButton=false})
            if(picker.ShowDialog(this)==DialogResult.OK)Import(picker.SelectedPath);
    }
    void Say(string text, Note type=Note.Info){
        message=text;notice=type;RefreshUi();
    }
    void StartStage(Stage next,string text){
        stage=next;percent=0;Say(text);
    }
    void Report(int percent,string caption){
        var current=job;
        if(current==null||current.IsCancellationRequested||IsDisposed)return;
        Action set=delegate{
            if(job!=current||current.IsCancellationRequested)return;
            this.percent=Math.Max(0,Math.Min(100,percent));message=caption;RefreshFeedback();
        };
        if(InvokeRequired)BeginInvoke(set);else set();
    }
    async Task Run(Stage next,Func<CancellationToken,Task<string>> work,bool silent=false){
        if(job!=null)return;
        if(!(SynchronizationContext.Current is WindowsFormsSynchronizationContext))SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        job=new CancellationTokenSource();var token=job.Token;
        string original=message;var oldNotice=notice;
        StartStage(next,next==Stage.Updates?"Suche nach Updates bei NVIDIA …":next==Stage.Import?"Prüfe die lokalen Dateien …":next==Stage.Probe?"Starte den Funktionstest …":"Verbinde mit NVIDIA NGC …");
        try{
            var result=await work(token);token.ThrowIfCancellationRequested();
            if(stage==Stage.Updates){
                updateDetail=result;
                bool partial=result.StartsWith("Modellprüfung");
                if(silent&&!partial&&!result.StartsWith("Neuere")){message=original;notice=oldNotice;}
                else {message=result;notice=partial?Note.Error:Note.Info;}
            }else{
                message=result;notice=stage==Stage.Probe&&!verified?Note.Error:Note.Success;
            }
        }catch(Exception e){
            string msg=token.IsCancellationRequested?"Abgebrochen. Bereits geprüfte Dateien bleiben erhalten.":
              e is HttpRequestException||e is WebException||e is TaskCanceledException?"NVIDIA nicht erreichbar. Prüfe die Internetverbindung und versuche es erneut.":
              e is UnauthorizedAccessException?"Keine Schreibrechte im Zielordner. Bitte einen eigenen, beschreibbaren Ordner verwenden.":
              e is IOException||e is InvalidDataException?e.Message:"Aktion fehlgeschlagen. Prüfe dein SDK und die NVIDIA-Verbindung.";
            if(key.Length>0)msg=msg.Replace(key,"[ausgeblendet]");
            if(msg.Contains("https://")||msg.Contains("nvapi-"))msg="NVIDIA-Übertragung fehlgeschlagen. Bitte erneut versuchen.";
            if(stage==Stage.Updates)updateDetail=msg;
            message=(stage==Stage.Updates&&!token.IsCancellationRequested?"Updateprüfung fehlgeschlagen. ":"")+msg;
            notice=token.IsCancellationRequested?Note.Info:Note.Error;
        }finally{
            stage=Stage.Idle;job.Dispose();job=null;percent=0;RefreshUi();
        }
    }
    internal async void Import(string path){
        await Run(Stage.Import,async token=>{
            Report(0,"Prüfe den Inhalt …");
            string dest=await Task.Run(()=>Core.Import(path,storage,Report,token));SelectPath(dest);
            return hasModels?"SDK und Modelldateien gefunden. Teste die Effekte mit dem Prüfsignal.":"SDK erkannt. Über „Automatisch laden“ erhältst du die fehlenden KI-Modelle.";
        });
    }
    async Task<string> Probe(CancellationToken token){
        verified=probeFailed=false;probeDetail="";
        StartStage(Stage.Probe,"Die Effekte werden mit einem Testsignal geprüft. Dein Mikrofon bleibt aus.");
        var info=new ProcessStartInfo(Package("Pruefen.exe","Pruefen.exe"),"\""+folder+"\""){
            WorkingDirectory=storage,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8};
        info.EnvironmentVariables.Remove("NGC_CLI_API_KEY");info.EnvironmentVariables.Remove("NGC_API_KEY");
        using(var t=Process.Start(info))
        using(token.Register(()=>{try{if(!t.HasExited)t.Kill();}catch{}})){
            string txt=await t.StandardOutput.ReadToEndAsync();await Task.Run(()=>t.WaitForExit());
            token.ThrowIfCancellationRequested();
            string[] lines=txt.Replace("\r","").Split('\n').Where(x=>x.Length>0&&!x.StartsWith("  ")&&!x.StartsWith("Core:")&&!x.StartsWith("Scope Audio")&&!x.StartsWith("API-Test")).ToArray();
            probeDetail=String.Join("\r\n",lines);
            verified=t.ExitCode==0;probeFailed=!verified;
            if(verified){
                hasModels=true;SaveFolder();
                return (installed?"Alle Tests bestanden. Schließe die Einrichtung und starte Wave Link neu.":legacy?"Alle Tests bestanden. Beende Wave Link und bestätige beim Update das Ersetzen der Datei.":"Alle Tests bestanden. Beende Wave Link vollständig und klicke auf „VST3 installieren“.")+"\r\n"+probeDetail;
            }
            return "Effekttest fehlgeschlagen. Öffne „Details“ für die Prüfergebnisse oder lade fehlende Dateien erneut.\r\n"+probeDetail;
        }
    }
    async void Test(){
        if(!Core.Valid(folder,false)){MissingSdk();return;}
        await Run(Stage.Probe,Probe);
    }
    void MissingSdk(){
        hasSdk=hasModels=verified=probeFailed=false;folder="";probeDetail="";
        Say("Das NVIDIA-SDK fehlt. Wähle „Automatisch laden“, um es einzurichten.",Note.Error);
    }
    async void InstallAll(){
        if(job!=null||!HasKey())return;
        await Run(Stage.Download,async token=>{
            using(var client=new Ngc(key,Report,token)){
                if(!Core.Valid(folder,false)){
                    hasSdk=hasModels=verified=probeFailed=false;RefreshUi();
                    string root=await Task.Run(()=>client.InstallCore(storage));
                    SelectPath(root);
                }
                verified=probeFailed=false;probeDetail="";
                StartStage(Stage.Models,"Lade die drei KI-Modelle für NVIDIA Ada …");
                try{await Task.Run(()=>client.Models(folder));}
                finally{hasModels=ModelsPresent(folder);}
                token.ThrowIfCancellationRequested();return await Probe(token);
            }
        });
    }
    async void Updates(bool silent){
        if(job!=null)return;
        if(!silent&&!HasKey())return;
        if(!Ngc.IsKey(key))return;
        await Run(Stage.Updates,async token=>{
            using(var n=new Ngc(key,Report,token))return await Task.Run(()=>n.Updates());
        },silent);
    }
    const string previous="BC99EA82D83045BB371B3553C5D3115A20F441E2D83736AC455E9C4C9BC0DA88";
    static bool IsPrevious(string file){
        try{return File.Exists(file)&&Core.Hash(file)==previous;}
        catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    static string Backup(string file,string root){
        if(!IsPrevious(file))throw new InvalidDataException("Unbekannte Plugin-Version.");
        string dir=Path.Combine(root,"Backup-0.1.0");Directory.CreateDirectory(dir);Core.NoLink(dir);
        string copy=Path.Combine(dir,vst);
        if(!File.Exists(copy))File.Copy(file,copy,false);
        Core.NoLink(copy);
        if(!IsPrevious(copy))throw new IOException("Sicherung konnte nicht bestätigt werden.");
        return copy;
    }
    void Install(){
        if(!Core.Valid(folder,false)){MissingSdk();return;}
        string plugin=Package("Plugin",Path.Combine(vst,@"Contents\x86_64-win",vst));
        string source=Path.Combine(storage,"Setup-0.1.2",vst),dest=Path.GetDirectoryName(target);
        string saved="";
        if(Directory.Exists(target)||File.Exists(target)){
            if(SamePlugin()){
                SaveFolder();installed=true;legacy=false;Say("Dieses Plugin ist bereits installiert. Starte Wave Link neu.",Note.Success);return;
            }
            if(!IsPrevious(Binary(target))){
                Say("Der Plugin-Ordner ist bereits belegt. Es wurde nichts überschrieben. Sichere ihn vor dem Austausch.\r\n"+target,Note.Error);return;
            }
            saved=Backup(Binary(target),storage);
            source=plugin;dest=Path.GetDirectoryName(Binary(target));
        }
        var copy=new Files{window=Handle,function=2,from=source+"\0\0",to=dest+"\0\0"};
        int code=SHFileOperation(ref copy);
        string backup=saved.Length>0?"\r\n\r\nSicherung der vorherigen Version\r\n"+saved:"";
        if(code!=0||copy.aborted||!SamePlugin()){
            Say("Kopieren nicht bestätigt. Beende Wave Link und prüfe die Dateipfade unter „Details“.\r\n"+source+"\r\nZielordner\r\n"+dest+backup,Note.Error);return;}
        SaveFolder();installed=true;legacy=false;
        Say((saved.Length>0?"Update installiert. Starte Wave Link neu und öffne Scope Audio RTX.":"In Wave Link am XLR Dock „Effekt hinzufügen“ und dann „Scope Audio RTX“ wählen.")+backup,Note.Success);
    }

    internal Setup(string work=null){
        testing=work!=null;
        storage=work??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Scope Audio","RTX");
        BuildWindow();
        automatic.Checked=true;
        if(!testing)using(var k=Registry.CurrentUser.OpenSubKey(reg)){
            if(k!=null){
                folder=k.GetValue("SdkRoot","").ToString();
                automatic.Checked=(int)k.GetValue("UpdateCheck",1)==1;
                byte[] cipher=k.GetValue("NgcProtected") as byte[];
                if(cipher!=null)try{
                    var clear=ProtectedData.Unprotect(cipher,purpose,DataProtectionScope.CurrentUser);
                    try{key=Encoding.UTF8.GetString(clear);}finally{Array.Clear(clear,0,clear.Length);}
                }catch(CryptographicException){}
            }else automatic.Checked=true;
        }
        if(!testing&&!Ngc.IsKey(key))key=(Environment.GetEnvironmentVariable("NGC_CLI_API_KEY")??"").Trim();
        if(!Core.Valid(folder,false))folder=Path.Combine(storage,Core.Folder);
        if(!testing&&!Core.Valid(folder,false))folder=Environment.GetEnvironmentVariable("AFX_SDK_ROOT")??"";
        hasSdk=Core.Valid(folder,false);
        if(!hasSdk)folder="";
        hasModels=hasSdk&&ModelsPresent(folder);
        installed=!testing&&SamePlugin();
        legacy=!testing&&!installed&&IsPrevious(Binary(target));
        Say(hasModels?(installed?"Plugin und Modelle gefunden. Du kannst die Einrichtung schließen oder die Effekte erneut testen.":"Alle drei KI-Modelle sind vorhanden. Starte jetzt den Effekttest."):Ngc.IsKey(key)?"Dein NGC-Schlüssel ist hinterlegt. Der Download startet mit „Automatisch laden“.":"Du brauchst einen persönlichen NVIDIA-Schlüssel mit Zugriff auf „NGC Catalog“.");
        automatic.CheckedChanged+=delegate{if(!testing)using(var k=Registry.CurrentUser.CreateSubKey(reg))k.SetValue("UpdateCheck",automatic.Checked?1:0);};
        FormClosing+=delegate(object o,FormClosingEventArgs a){if(job!=null){job.Cancel();a.Cancel=true;Say("Aktion wird abgebrochen. Danach kannst du das Fenster schließen.");}};
        EnableDrop(this);

    }
    [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
    [STAThread] static void Main(string[] args){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        SetProcessDPIAware();Application.EnableVisualStyles();
        using(var setup=new Setup()){
            setup.Shown+=delegate{
                if(args.Length==1&&File.Exists(args[0])&&args[0].EndsWith(".zip",StringComparison.OrdinalIgnoreCase))setup.Import(args[0]);
                else if(setup.automatic.Checked&&Ngc.IsKey(setup.key))setup.Updates(true);
            };
            Application.Run(setup);
        }
    }
}


