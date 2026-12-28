using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using System.Threading;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

// Files listed here come from the inspected NVIDIA x64 3.1.0.27 core.
// Untrusted entry names are never used as target names.
internal static class Core {
    internal const string VersionTag = "3.1.0_x86_64";
    internal const string Archive = "2026-12-04_NVIDIA_AFX_SDK_Win_Core_v3.1.0.27_x64.zip";
    internal const string Folder = "AFX-3.1.0.27-x64";
    internal const string CoreName="bin/NVAudioEffects.dll";
    internal static readonly Dictionary<string,string[]> Manifest=LoadManifest();
    internal static Stream Resource(string name){
        var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if(s==null)throw new IOException("Die eingebettete Datei fehlt: "+name);
        return s;
    }
    static Dictionary<string,string[]> LoadManifest(){
        var m=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
        using(var reader=new StreamReader(Resource("sdk-files.txt"))){
            string line;while((line=reader.ReadLine())!=null){
                var row=line.Split('|');if(row.Length==3)m.Add(row[2],row);
            }
        }
        if(!m.ContainsKey(CoreName)||m.Count!=19)throw new IOException("Unvollständige Dateiliste.");
        return m;
    }
    internal static string Hex(byte[] b){return BitConverter.ToString(b).Replace("-","");}
    internal static string Hash(string path){
        using(var f=File.OpenRead(path))using(var h=SHA256.Create())return Hex(h.ComputeHash(f));
    }
    internal static void NoLink(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("Bitte einen lokalen Ordner ohne Verknüpfungen verwenden.");
    }
    internal static bool Valid(string root,bool all){
        try{
            if(String.IsNullOrEmpty(root)||!Path.IsPathRooted(root)||!Directory.Exists(root))return false;
            NoLink(root);
            foreach(var pair in Manifest){
                string file=Path.Combine(root,pair.Key.Replace('/','\\'));
                if(!File.Exists(file)||new FileInfo(file).Length!=long.Parse(pair.Value[1]))return false;
                for(var p=Path.GetDirectoryName(file);p.Length>root.Length;p=Path.GetDirectoryName(p))NoLink(p);
                NoLink(file);
                if((all||pair.Key==CoreName||pair.Key=="features/download_features.ps1")&&Hash(file)!=pair.Value[0])return false;
            }
            return true;
        }catch{return false;}
    }
    internal static string FromFolder(string folder){
        string path=Path.GetFullPath(folder).TrimEnd('\\');
        if(Path.GetFileName(path).Equals("bin",StringComparison.OrdinalIgnoreCase))path=Path.GetDirectoryName(path);
        if(Valid(path,false))return path;
        throw new InvalidDataException("Der Ordner enthält kein vollständiges NVIDIA AFX SDK 3.1.0.27 x64. Wähle die NVIDIA-ZIP oder ihren entpackten Hauptordner.");
    }
    static bool IsSafe(string name){
        string f=name.TrimEnd('/');
        return f.Length>0&&!f.StartsWith("/")&&f.Split('/').All(t=>t.Length>0 && t!="." && t!=".." && t.IndexOfAny(Path.GetInvalidFileNameChars())<0);
    }
    static void CopyChecked(Stream input,string dest,long expected,string hash,Action<long> tick,CancellationToken cancel){
        long total=0;var buffer=new byte[262144];
        using(var f=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var sha=SHA256.Create()){
            int n;while((n=input.Read(buffer,0,buffer.Length))>0){
                cancel.ThrowIfCancellationRequested();total+=n;if(total>expected)throw new InvalidDataException("Falsche Dateigröße.");
                sha.TransformBlock(buffer,0,n,null,0);f.Write(buffer,0,n);tick(n);
            }
            sha.TransformFinalBlock(new byte[0],0,0);
            if(total!=expected||(hash!=null && Hex(sha.Hash)!=hash))
                throw new InvalidDataException("Prüfsumme stimmt nicht für "+Path.GetFileName(dest)+". Bitte die Original-ZIP erneut laden.");
        }
    }
    internal static string Import(string path,string parent,Action<int,string> progress,CancellationToken cancel){
        if(Directory.Exists(path))return FromFolder(path);
        if(!File.Exists(path)||!path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Zieh genau eine NVIDIA-SDK-ZIP oder den entpackten SDK-Ordner ins Fenster.");
        if(Regex.IsMatch(Path.GetFileName(path),@"(woa|arm64|aarch64)",RegexOptions.IgnoreCase))
            throw new InvalidDataException("Das ist die ARM-Version. Für deine RTX 4080 bitte 3.1.0_x86_64 wählen.");
        Directory.CreateDirectory(parent);NoLink(parent);
        return Unpack(path,Path.GetFullPath(parent),progress,cancel,0);
    }
    static string Unpack(string path,string parent,Action<int,string> progress,CancellationToken cancel,int depth){
        using(var input=File.OpenRead(path))
        using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
            if(zip.Entries.Count>2048)throw new InvalidDataException("Zu viele Dateien für ein SDK-Paket.");
            var files=new Dictionary<string,ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            foreach(var item in zip.Entries){
                string name=item.FullName.Replace('\\','/');
                if(!IsSafe(name)||((item.ExternalAttributes>>16)&0xf000)==0xa000)
                    throw new InvalidDataException("Unzulässiger Pfad im Archiv.");
                if(name.EndsWith("/"))continue;
                if(files.ContainsKey(name))throw new InvalidDataException("Doppelter Eintrag im Archiv.");
                files.Add(name,item);
            }
            var cores=files.Keys.Where(x=>x.Equals(CoreName,StringComparison.OrdinalIgnoreCase)||x.EndsWith("/"+CoreName,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(cores.Length==0&&depth==0){
                var inner=files.Where(j=>Path.GetFileName(j.Key).Equals(Archive,StringComparison.OrdinalIgnoreCase)).ToArray();
                if(inner.Length==1&&inner[0].Value.Length<=1400000000){
                    var child=Path.Combine(parent,Guid.NewGuid().ToString("N")+".zip");
                    try{
                        progress(0,"Öffne NVIDIA-Download …");
                        using(var source=inner[0].Value.Open())CopyChecked(source,child,inner[0].Value.Length,null,n=>{},cancel);
                        return Unpack(child,parent,progress,cancel,1);
                    }finally{if(File.Exists(child))File.Delete(child);}
                }
            }
            if(cores.Length!=1)throw new InvalidDataException("Diese ZIP ist kein NVIDIA Audio Effects SDK. Zieh die ZIP aus NVIDIA NGC ins Fenster.");
            var prefix=cores[0].Substring(0,cores[0].Length-CoreName.Length);
            long total=0;
            foreach(var pair in Manifest){
                ZipArchiveEntry entry;
                if(!files.TryGetValue(prefix+pair.Key,out entry)||entry.Length!=long.Parse(pair.Value[1]))
                    throw new InvalidDataException("Das SDK ist unvollständig oder hat eine andere Version. Benötigt wird 3.1.0_x86_64 (Build 27).");
                total+=entry.Length;
            }
            var dest=Path.Combine(parent,Folder);
            if(Directory.Exists(dest)){
                progress(4,"Prüfe bereits vorhandenes SDK …");
                if(!Valid(dest,true))throw new IOException("Der Zielordner enthält abweichende Dateien. Es wurde nichts überschrieben. "+dest);
                progress(100,"SDK bereits vorhanden");return dest;
            }
            if(new DriveInfo(Path.GetPathRoot(parent)).AvailableFreeSpace<total+64*1024*1024)throw new IOException("Zum Entpacken werden mindestens 1,6 GB freier Speicher benötigt.");
            var stage=Path.Combine(parent,".import-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            var owned=new List<string>();
            var directories=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try{
                long done=0;int last=-1;
                foreach(var pair in Manifest){
                    cancel.ThrowIfCancellationRequested();
                    var file=Path.GetFullPath(Path.Combine(stage,pair.Key.Replace('/','\\')));
                    if(!file.StartsWith(stage+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Pfad außerhalb des Zielordners.");
                    var dir=Path.GetDirectoryName(file);
                    Directory.CreateDirectory(dir);
                    for(var d=dir;d.Length>stage.Length;d=Path.GetDirectoryName(d)){NoLink(d);directories.Add(d);}
                    owned.Add(file);
                    using(var s=files[prefix+pair.Key].Open())CopyChecked(s,file,long.Parse(pair.Value[1]),pair.Value[0],n=>{
                        done+=n;int percent=(int)(done*100/total);
                        if(percent!=last){progress(percent,"Entpacken und prüfen   ·   "+percent+" %");last=percent;}
                    },cancel);
                }
                cancel.ThrowIfCancellationRequested();
                if(!Valid(stage,false))throw new InvalidDataException("SDK-Struktur unvollständig.");
                Directory.Move(stage,dest);return dest;
            }finally{
                if(Directory.Exists(stage)){
                    foreach(string p in owned)try{File.Delete(p);}catch(IOException){}
                    foreach(string d in directories.OrderByDescending(x=>x.Length))try{Directory.Delete(d,false);}catch(IOException){}
                    try{Directory.Delete(stage,false);}catch(IOException){}
                }
            }
        }
    }
}

