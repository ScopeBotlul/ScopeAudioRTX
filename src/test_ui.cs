using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;

// Test only. All data is simulated. Never starts the installer, an SDK process or a network request.
internal sealed partial class Setup {
    static void Check(bool cond,string msg){
        if(!cond)throw new InvalidOperationException(msg);
        Console.WriteLine("PASS "+msg);
    }
    static void Hidden(Form w){
        w.StartPosition=FormStartPosition.Manual;w.Location=new Point(-16000,-16000);
        w.ShowInTaskbar=false;w.Opacity=0;w.Show();w.PerformLayout();Application.DoEvents();
    }
    static void Shot(StudioWindow w,string file){
        w.Refresh();Application.DoEvents();
        using(var b=new Bitmap(w.Width,w.Height)){
            w.DrawToBitmap(b,new Rectangle(0,0,b.Width,b.Height));
            Point origin=w.PointToScreen(Point.Empty);
            using(var client=b.Clone(new Rectangle(origin.X-w.Left,origin.Y-w.Top,w.ClientSize.Width,w.ClientSize.Height),PixelFormat.Format32bppRgb))
                client.Save(file+".png",ImageFormat.Png);
        }
    }
    static void Drain(Task task){
        DateTime until=DateTime.UtcNow.AddSeconds(5);
        while(!task.IsCompleted&&DateTime.UtcNow<until){Application.DoEvents();Thread.Sleep(10);}
        if(!task.IsCompleted)throw new TimeoutException();
        task.GetAwaiter().GetResult();
    }
    internal static void UiTest(){
        SetProcessDPIAware();Application.EnableVisualStyles();
        using(var w=new Setup(Path.Combine(Environment.CurrentDirectory,"Preview"))){
            Hidden(w);SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            Shot(w,"setup");Check(w.primary.Text=="Automatisch laden"&&w.automatic.Checked,"Download first");
            using(var d=w.LoginWindow()){
                Hidden(d);Shot(d,"ngc");
                foreach(Control c in d.Controls)if(c is TextBox)((TextBox)c).Text="nvapi-"+new string('x',24);
                ((Button)d.AcceptButton).PerformClick();
                Check(Ngc.IsKey(w.key),"Session-only key dialog in isolated test mode");
            }
            var paths=new DataObject(DataFormats.FileDrop,new string[]{"sample.zip"});
            var drag=new DragEventArgs(paths,0,1,1,DragDropEffects.Copy,DragDropEffects.None);
            typeof(Control).GetMethod("OnDragEnter",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(w,new object[]{drag});
            Check(drag.Effect==DragDropEffects.Copy&&w.dragging,"ZIP drag feedback");w.DragFeedback(false);
            w.SelectPath(Path.Combine(Environment.CurrentDirectory,"Preview"));
            var hold=new TaskCompletionSource<string>();
            var loading=w.Run(Stage.Models,token=>hold.Task);
            w.Report(67,"2/3   Raumecho   ·   118 MB");Shot(w,"busy");
            Check(!w.more.Enabled&&w.primary.Text=="Abbrechen","Busy controls");
            w.primary.PerformClick();hold.SetResult("never");Drain(loading);
            Check(w.job==null&&w.message.StartsWith("Abgebrochen")&&w.more.Enabled,"Cancel and resume");
            w.hasModels=true;w.RefreshUi();Check(w.primary.Text=="Effekte testen","Existing model state");
            w.verified=true;w.probeDetail="Test OK";
            w.Say("Alle Tests bestanden. Beende Wave Link vollständig und klicke auf „VST3 installieren“.",Note.Success);
            Check(w.primary.Text=="VST3 installieren","Next action after test");
            Shot(w,"ready");
            w.legacy=true;w.RefreshUi();
            Check(w.primary.Text=="VST3 aktualisieren","Previous version upgrade action");
            w.legacy=false;w.RefreshUi();
            string oldFile=Binary(w.target);
            if(IsPrevious(oldFile)){
                string backup=Backup(oldFile,w.storage);
                Check(IsPrevious(backup)&&IsPrevious(oldFile),"Read-only migration and backup of installed 0.1.0 in test directory");
            }
            Check(!IsPrevious("ScopeAudioRTX.vst3"),"New module differs from 0.1.0");
            Drain(w.Run(Stage.Updates,token=>{throw new IOException("Keine passende x64-Version in der NVIDIA-Liste gefunden.");},true));
            Check(w.primary.Text=="VST3 installieren"&&w.ReportBody().Contains("Test OK")&&w.ReportBody().Contains("x64-Version"),"Update failure preserves results");
            Shot(w,"failure");
            Drain(w.Run(Stage.Updates,token=>{throw new IOException("bad key "+w.key);},true));
            Check(!w.ReportBody().Contains(w.key),"Failure redaction");
            w.installed=true;w.Say("In Wave Link am XLR Dock „Effekt hinzufügen“ und dann „Scope Audio RTX“ wählen.",Note.Success);
            Shot(w,"done");
            Check(w.primary.Text=="Schließen","Completion");
            string copy=w.Package("Plugin",Core.Hash("ScopeAudioRTX.vst3")+".vst3");
            Check(Core.Hash(copy)==Core.Hash("ScopeAudioRTX.vst3"),"Real plugin resource matches the release build");
            w.primary.PerformClick();Check(!w.Visible,"Exit after installation");
        }
    }
}
internal class Preview {
    [STAThread] static int Main(){
        try{Setup.UiTest();return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
