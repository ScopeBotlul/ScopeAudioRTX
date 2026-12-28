using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Linq;
using System.Web.Script.Serialization;
using System.Threading;

internal sealed class Ngc : IDisposable {
    internal const string Portal="https://org.ngc.nvidia.com/setup/personal-keys";
    internal const string Catalog="https://catalog.ngc.nvidia.com/orgs/nvidia/maxine/resources/maxine_windows_audio_effects_sdk";
    const string Api="https://api.ngc.nvidia.com/v2/org/nvidia/team/maxine/";
    const string R=Api+"resources/maxine_windows_audio_effects_sdk";
    const string Alternate="https://api.ngc.nvidia.com/v2/resources/nvidia/maxine/maxine_windows_audio_effects_sdk";
    const string M=Api+"models/afx_win_";
    internal static readonly string[] Effects={"denoiser","dereverb","studio_voice_low_latency"};
    readonly string key;
    readonly Action<int,string> progress;
    readonly CancellationToken cancel;
    readonly HttpClient http;
    internal Ngc(string personalKey,Action<int,string> report,CancellationToken token,HttpMessageHandler transport=null){
        key=personalKey;progress=report;cancel=token;
        var handler=transport??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate};
        http=new HttpClient(handler){Timeout=TimeSpan.FromMinutes(2)};
    }
    public void Dispose(){http.Dispose();}
    class HttpError:IOException{
        internal readonly int Code;
        internal HttpError(int n):base(n==401||n==403?"NGC verweigert den Zugriff ("+n+"). Prüfe deinen persönlichen Schlüssel, die Berechtigung „NGC Catalog“ und die Freischaltung des SDK.":n==429?"NVIDIA erhält gerade zu viele Anfragen. Bitte später erneut versuchen.":"NGC meldet HTTP "+n+"."){Code=n;}
    }
    internal static bool IsKey(string s){return !String.IsNullOrEmpty(s)&&Regex.IsMatch(s,@"\Anvapi-[a-zA-Z0-9._~-]{12,500}\z");}
    static bool IsApi(Uri url){return url.IsDefaultPort && url.Host.Equals("api.ngc.nvidia.com",StringComparison.OrdinalIgnoreCase);}
    HttpResponseMessage Get(string address,bool authorized){
        Uri url=new Uri(address);
        for(int hops=0;hops<6;hops++){
            cancel.ThrowIfCancellationRequested();
            if(url.Scheme!="https"||!url.IsDefaultPort||!String.IsNullOrEmpty(url.UserInfo)||url.IsLoopback||url.HostNameType!=UriHostNameType.Dns)throw new IOException("Kein gültiger HTTPS-Download.");
            using(var req=new HttpRequestMessage(HttpMethod.Get,url)){
                if(authorized&&IsApi(url)&&IsKey(key))req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
                var response=http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,cancel).GetAwaiter().GetResult();
                int n=(int)response.StatusCode;
                if((n>=300&&n<400||n==200)&&response.Headers.Location!=null){
                    var next=new Uri(url,response.Headers.Location);response.Dispose();
                    if(!IsApi(next))authorized=false;
                    url=next;continue;
                }
                if(n!=200){response.Dispose();throw new HttpError(n);}
                return response;
            }
        }
        throw new IOException("Zu viele Weiterleitungen beim NVIDIA-Download.");
    }
    long Transfer(string address,Stream dest,bool authorized,long limit,string caption){
        using(var response=Get(address,authorized))
        using(var stream=response.Content.ReadAsStreamAsync().GetAwaiter().GetResult()){
            long expected=response.Content.Headers.ContentLength??0;
            if(expected>limit)throw new IOException("Datei ist größer als erwartet.");
            var buffer=new byte[131072];long count=0,last=-1;int n;
            using(cancel.Register(()=>response.Dispose())){
                while((n=stream.ReadAsync(buffer,0,buffer.Length,cancel).GetAwaiter().GetResult())>0){
                    count+=n;if(count>limit)throw new IOException("Download überschreitet das Größenlimit.");
                    dest.Write(buffer,0,n);
                    if(caption!=null&&count/1048576!=last){
                        last=count/1048576;
                        progress(expected>0?(int)Math.Min(100,count*100/expected):0,caption+"   ·   "+last+" MB");
                    }
                }
            }
            if(expected>0&&count!=expected)throw new IOException("Download wurde unterbrochen.");
            return count;
        }
    }
    string Text(string address,bool auth){
        using(var m=new MemoryStream()){Transfer(address,m,auth,auth?8388608:4096,null);return Encoding.UTF8.GetString(m.ToArray()).TrimStart('\ufeff');}
    }
    Dictionary<string,object> Json(string url){
        var s=Text(url,true);
        try{
            var json=new JavaScriptSerializer{MaxJsonLength=8388608};
            var obj=json.DeserializeObject(s) as Dictionary<string,object>;
            if(obj!=null)return obj;
        }catch(ArgumentException){}catch(InvalidOperationException){}
        throw new InvalidDataException("NVIDIA liefert keine lesbare Dateiliste. Bitte die Freischaltung prüfen.");
    }
    static string[] Values(Dictionary<string,object> obj,string k){
        object v;if(!obj.TryGetValue(k,out v)||v==null)return new string[0];
        if(v is string)return new[]{(string)v};
        return ((IEnumerable)v).Cast<object>().Select(x=>x.ToString()).ToArray();
    }
    static Dictionary<string,string> Links(Dictionary<string,object> obj){
        var paths=Values(obj,"filepath");var urls=Values(obj,"urls");
        if(paths.Length!=urls.Length||urls.Length>1024)throw new InvalidDataException("Uneindeutige NVIDIA-Dateiliste.");
        var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        for(int j=0;j<urls.Length;j++){
            string f=paths[j].Replace('\\','/');
            if(result.ContainsKey(f))throw new InvalidDataException("Doppelter Dateiname bei NVIDIA.");
            result.Add(f,urls[j]);
        }
        return result;
    }
    internal static Version Latest(Dictionary<string,object> obj,bool model){
        Version best=null;
        foreach(string prop in new[]{"resourceVersions","modelVersions","versions","results","resources"}){
            object list;
            if(!obj.TryGetValue(prop,out list)||!(list is IEnumerable)||list is string)continue;
            foreach(object item in (IEnumerable)list){
                var row=item as Dictionary<string,object>;string name=item as string;
                if(row!=null)foreach(string k in new[]{"versionId","version","id","name"}){
                    object val;if(row.TryGetValue(k,out val)&&val!=null){name=val.ToString();break;}
                }
                var match=Regex.Match(name??"",model?@"^(\d+\.\d+\.\d+(?:\.\d+)?)-models-x86-48k-ada$":@"^(\d+\.\d+\.\d+(?:\.\d+)?)(?:[_-](?:x86_64|x64|amd64))?$",RegexOptions.IgnoreCase);
                Version v;if(match.Success&&Version.TryParse(match.Groups[1].Value,out v)&&(best==null||v>best))best=v;
            }
        }
        if(best==null)throw new InvalidDataException("Keine passende x64-Version in der NVIDIA-Liste gefunden.");
        return best;
    }
    internal string Updates(){
        progress(5,"Suche Windows-x64-Versionen …");
        Version core;
        try{core=Latest(Json(R+"/versions"),false);}
        catch(HttpError ex){if(ex.Code!=404)throw;core=Latest(Json(Alternate+"/versions"),false);}
        var names=new[]{"Rauschen","Raumhall","Studio Voice"};
        var local=new Version(3,1,0);bool newer=core>local;
        var details=new List<string>();bool partial=false;
        for(int j=0;j<Effects.Length;j++){
            progress(25+23*j,"Versionsprüfung   ·   "+names[j]);
            try{var latest=Latest(Json(M+Effects[j]+"/versions"),true);if(latest>local)newer=true;
                details.Add(names[j]+" "+latest);}
            catch(IOException){partial=true;details.Add(names[j]+" unbekannt");}
        }
        string msg=newer?"Neuere NVIDIA-Version verfügbar. Die Einrichtung bleibt bei der geprüften Dateistruktur 3.1.0.":partial?"Modellprüfung unvollständig.":"Keine neuere x64-Version als 3.1.0 gefunden.";
        return msg+"\r\nSDK "+core+"   ·   "+String.Join("   ·   ",details);
    }
    internal string InstallCore(string parent){
        Directory.CreateDirectory(parent);
        string cached=Path.Combine(parent,Core.Folder);
        if(Core.Valid(cached,true))return cached;
        string temp=Path.Combine(parent,Guid.NewGuid().ToString("N")+".zip");
        progress(0,"SDK bei NVIDIA anfordern …");
        try{
            string api=R+"/versions/"+Core.VersionTag;
            string url=null;bool auth=true;
            try{
                var map=Links(Json(R+"/"+Core.VersionTag+"/files"));
                var match=map.FirstOrDefault(x=>Path.GetFileName(x.Key).Equals(Core.Archive,StringComparison.OrdinalIgnoreCase));
                if(match.Value!=null){url=match.Value;auth=false;}
            }catch(HttpError ex){if(ex.Code!=404&&ex.Code!=405)throw;}
             catch(InvalidDataException){}
            using(var dst=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                try{Transfer(url??api+"/files/"+Core.Archive,dst,auth,1400000000,"NVIDIA SDK");}
                catch(HttpError ex){if(ex.Code!=404||!auth)throw;Transfer(api+"/zip",dst,true,1400000000,"NVIDIA SDK");}
            }
            return Core.Import(temp,parent,progress,cancel);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static string LocalName(string name){
        var file=Path.GetFileName(name);
        if(String.IsNullOrEmpty(file)||file.Length>160||!Regex.IsMatch(file,@"^[a-zA-Z0-9_-][a-zA-Z0-9_. +()-]*$")||file.EndsWith(".")||file.EndsWith(" "))
            throw new InvalidDataException("NGC meldet einen ungültigen Dateinamen.");
        return file;
    }
    static string VerifyHash(string file){
        using(var h=MD5.Create())using(var stream=File.OpenRead(file))return Core.Hex(h.ComputeHash(stream));
    }
    void FileGroup(string fx,string suffix,string dir,string ext,string title){
        cancel.ThrowIfCancellationRequested();progress(0,title+"   ·   Dateiliste");
        var map=Links(Json(M+fx+"/3.1.0-"+suffix+"/files"));
        if(!Directory.Exists(dir))Directory.CreateDirectory(dir);Core.NoLink(dir);
        var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var pair in map){
            string remote=pair.Key;
            if(remote.EndsWith(".md5",StringComparison.OrdinalIgnoreCase))continue;
            if(ext!=null&&!Path.GetExtension(remote).Equals(ext,StringComparison.OrdinalIgnoreCase))continue;
            string local=LocalName(remote);
            if(ext==null && !Regex.IsMatch(local,@"(^license([._-]|$)|\.(txt|md|pdf|rtf|html?)$)",RegexOptions.IgnoreCase))continue;
            if(!used.Add(local))throw new InvalidDataException("Mehrdeutige NVIDIA-Dateinamen.");
            var target=Path.Combine(dir,local);
            string sidecar;
            if(!map.TryGetValue(remote+".md5",out sidecar))throw new InvalidDataException("Prüfsumme fehlt für "+local);
            string expected=Text(sidecar,false).Trim().ToUpperInvariant();
            if(!Regex.IsMatch(expected,"^[A-F0-9]{32}$"))throw new InvalidDataException("Ungültige NVIDIA-Prüfsumme.");
            if(File.Exists(target)){
                Core.NoLink(target);
                if(VerifyHash(target)==expected)continue;
                throw new IOException("Die Datei "+local+" weicht vom Katalog ab. Sie wurde nicht überschrieben.");
            }
            var part=target+"."+Guid.NewGuid().ToString("N")+".part";
            try{
                using(var stream=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    Transfer(pair.Value,stream,false,2500000000,title+"   ·   "+local);
                if(VerifyHash(part)!=expected)throw new IOException("Prüfsumme stimmt nicht für "+local+". Bitte erneut versuchen.");
                cancel.ThrowIfCancellationRequested();File.Move(part,target);
            }finally{if(File.Exists(part))File.Delete(part);}
        }
        if(used.Count==0)throw new InvalidDataException(title+" fehlt im Katalog. Siehe NVIDIA NGC.");
    }
    internal void Models(string root){
        if(!Core.Valid(root,true))throw new InvalidDataException("SDK-Dateien weichen von Version 3.1.0.27 ab.");
        string[] labels={"Geräuschunterdrückung","Raumecho","Studio Voice"};
        for(int j=0;j<Effects.Length;j++){
            string effect=Effects[j];string dir=Path.Combine(root,"features","nvafx"+effect.Replace("_",""));
            Directory.CreateDirectory(dir);Core.NoLink(dir);
            string title=(j+1)+"/3  "+labels[j];
            FileGroup(effect,"license",Path.Combine(dir,"license"),null,title);
            string models=Path.Combine(dir,"models");Directory.CreateDirectory(models);Core.NoLink(models);
            FileGroup(effect,"models-x86-48k-ada",Path.Combine(models,"ada"),".trtpkg",title);
            FileGroup(effect,"dynamic-library-x86",Path.Combine(dir,"bin"),".dll",title);
        }
    }
}

