using System;
using System.IO;
using System.IO.Compression;
using System.Drawing;
using System.Security.Cryptography;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Reflection;

// This test executable is built separately. It never uses network or a real NGC key.
class Smoke {
    static void Check(bool b,string text){if(!b)throw new Exception("FAIL "+text);Console.WriteLine("PASS "+text);}
    static void Snap(Setup w,string path){
        using(var b=new Bitmap(w.Width,w.Height)){w.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));b.Save(path,System.Drawing.Imaging.ImageFormat.Png);}
    }
    class Server:HttpMessageHandler {
        internal int versionCalls=0,files=0;
        internal bool fail=false;
        readonly string zip;
        internal Server(string name){zip=name;}
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel){
            var uri=req.RequestUri;var path=uri.AbsolutePath;
            var res=new HttpResponseMessage(HttpStatusCode.OK);
            if(uri.Host=="api.ngc.nvidia.com"){
                if(req.Headers.Authorization==null||req.Headers.Authorization.Scheme!="Bearer")throw new Exception("missing test auth");
                if(fail){res.StatusCode=HttpStatusCode.Unauthorized;return Task.FromResult(res);}
                if(path.EndsWith("/versions")){
                    versionCalls++;
                    res.Content=new StringContent(path.Contains("/resources/")?
                        "{\"resourceVersions\":[{\"versionId\":\"3.1.2_x86_64\"},{\"versionId\":\"9.0.0_woa\"}]}":
                        "{\"modelVersions\":[{\"versionId\":\"3.1.0-models-x86-48k-ada\"},{\"versionId\":\"9.0.0-models-x86-48k-ampere\"}]}");
                }else if(path.Contains("/resources/")){
                    res.Content=new StringContent("{\"filepath\":[\""+Core.Archive+"\"],\"urls\":[\"https://fixtures.invalid/core.zip\"]}");
                }else{
                    string ext=path.Contains("-license")?".txt":path.Contains("-dynamic-")?".dll":".trtpkg";
                    res.Content=new StringContent("{\"filepath\":[\"sample"+ext+"\",\"sample"+ext+".md5\"],\"urls\":[\"https://fixtures.invalid/file\",\"https://fixtures.invalid/checksum\"]}");
                }
            }else if(uri.Host=="fixtures.invalid"){
                if(req.Headers.Authorization!=null)throw new Exception("Unexpected external auth header");
                if(path=="/core.zip")res.Content=new StreamContent(File.OpenRead(zip));
                else{
                    string data="Fixture only. This is not a real audio effect.";
                    if(path=="/checksum")using(var md5=MD5.Create())data=Core.Hex(md5.ComputeHash(Encoding.ASCII.GetBytes(data)));
                    else files++;
                    res.Content=new StringContent(data);
                }
            }else throw new Exception("unexpected request");
            return Task.FromResult(res);
        }
    }
    [STAThread]static int Main(string[] args){
        Application.EnableVisualStyles();
        try{
            string zip=Path.GetFullPath(args[0]);string work=Path.GetFullPath(args[1]);
            Directory.CreateDirectory(work);
            using(var w=new Setup(work)){
                w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-16000,-16000);w.ShowInTaskbar=false;w.Opacity=0;
                w.Show();w.PerformLayout();Application.DoEvents();SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());Snap(w,"setup.png");
                var files=new DataObject(DataFormats.FileDrop,new string[]{zip});
                var drag=new DragEventArgs(files,0,1,1,DragDropEffects.Copy,DragDropEffects.None);
                typeof(Control).GetMethod("OnDragEnter",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(w,new object[]{drag});
                Check(drag.Effect==DragDropEffects.Copy,"SDK-ZIP accepted by WinForms DragEnter");
                typeof(Control).GetMethod("OnDragDrop",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(w,new object[]{drag});
                var until=DateTime.UtcNow.AddSeconds(150);
                while(w.job!=null&&DateTime.UtcNow<until){Application.DoEvents();Thread.Sleep(10);}
                Snap(w,"import.png");
                if(String.IsNullOrEmpty(w.folder))foreach(Control ctl in w.Controls)if(ctl is TextBox)Console.WriteLine(ctl.Text);
                Check(w.job==null&&Core.Valid(w.folder,true),"DragDrop initializes and validates all 19 SDK files");
                Check(Core.Import(zip,work,(i,s)=>{},CancellationToken.None)==w.folder,"Existing SDK reused");
                Check(Core.Import(w.folder,work,(i,s)=>{},CancellationToken.None)==w.folder,"Folder import");
                Check(Setup.Paths(new DataObject(DataFormats.FileDrop,new string[]{zip,zip}))==null,"Multiple files rejected");
                Check(Setup.Paths(new DataObject(DataFormats.FileDrop,new string[]{"not-a-zip.txt"}))==null,"Other types rejected");
                foreach(var name in new[]{"unrelated.zip","3.1.0_woa.zip","badpath.zip"}){
                    var bad=Path.Combine(work,name);
                    using(var s=File.Create(bad))using(var z=new ZipArchive(s,ZipArchiveMode.Create)){z.CreateEntry(name=="badpath.zip"?"../badfile.txt":"readme.txt");}
                    bool rejected=false;try{Core.Import(bad,work,(i,s)=>{},CancellationToken.None);}catch(InvalidDataException){rejected=true;}
                    Check(rejected&&!File.Exists(Path.Combine(work,"badfile.txt")),name+" rejected");
                }
            }
            Server server=new Server(zip);
            using(var n=new Ngc("nvapi-"+new string('x',24), (i,s)=>{},CancellationToken.None,server)){
                var result=n.Updates();
                Check(server.versionCalls==4&&result.Contains("3.1.2")&&!result.Contains("9.0.0")&&result.StartsWith("Neuere"),"Updates filter ARM and non-Ada, recognize x64");
                server.fail=true;bool authRejected=false;try{n.Updates();}catch(IOException e){authRejected=e.Message.Contains("401")&&!e.Message.Contains("nvapi-");}
                Check(authRejected,"Redacted API authorization failure");
                server.fail=false;
                string extra=Path.Combine(work,"NET-FIXTURE-ONLY");
                string downloaded=n.InstallCore(extra);
                Check(Core.Valid(downloaded,true),"Simulated API downloader streams actual SDK ZIP");
                int count=Directory.GetFiles(Path.Combine(downloaded,"features"),"sample.*",SearchOption.AllDirectories).Length;
                n.Models(downloaded);Check(count+server.files==9,"Model URLs, checksum validation, no API key forwarded");
                int first=server.files;n.Models(downloaded);Check(server.files==first,"Skip existing verified downloads");
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
