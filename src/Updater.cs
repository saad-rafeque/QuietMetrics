using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace QuietMetrics {
// "1.2.0" or "1.2.0-beta.3". A beta sorts below its stable version.
internal sealed class ReleaseVersion : IComparable<ReleaseVersion> {
    static readonly Regex Format=new Regex(@"^v?(\d{1,6})\.(\d{1,6})\.(\d{1,6})(?:-beta\.(\d{1,6}))?$",RegexOptions.CultureInvariant);
    int[] parts;
    internal bool Beta {get{return parts[3]!=int.MaxValue;}}
    internal static ReleaseVersion Parse(string text){
        var match=Format.Match(text??"");if(!match.Success)return null;
        return new ReleaseVersion{parts=Enumerable.Range(1,4).Select(i=>match.Groups[i].Success?int.Parse(match.Groups[i].Value,CultureInfo.InvariantCulture):int.MaxValue).ToArray()};
    }
    public int CompareTo(ReleaseVersion other){for(int i=0;i<4;i++)if(parts[i]!=other.parts[i])return parts[i].CompareTo(other.parts[i]);return 0;}
    public override string ToString(){return parts[0]+"."+parts[1]+"."+parts[2]+(Beta?"-beta."+parts[3]:"");}
}
internal sealed class ReleaseInfo {internal ReleaseVersion Version;internal string PackageUrl,SumsUrl,Digest;}

// Reads this project's public GitHub releases. Nothing about the computer is sent
// beyond an ordinary web request. Installing always needs the user's action.
internal static class Updater {
    internal const string Package="QuietMetrics-portable.zip",Sums="SHA256SUMS.txt",Executable="QuietMetrics.exe";
    internal const string ReleasesPage="https://github.com/saad-rafeque/QuietMetrics/releases";
    const string Api="https://api.github.com/repos/saad-rafeque/QuietMetrics/releases?per_page=30";
    const string Feed=ReleasesPage+".atom";
    const int MaximumDownload=64*1024*1024;
    internal static ReleaseVersion Current {get{
        var attribute=(AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(Assembly.GetExecutingAssembly(),typeof(AssemblyInformationalVersionAttribute));
        var version=attribute==null?null:ReleaseVersion.Parse(attribute.InformationalVersion);if(version==null)throw new InvalidOperationException("This build has no release version.");return version;
    }}
    // GitHub allows 60 anonymous API requests an hour for one address, which some
    // providers share between many customers. The release feed has no such limit.
    internal static ReleaseInfo Check(){
        try{return Select(Encoding.UTF8.GetString(Download(Api)),Current);}
        catch(WebException limited){try{return SelectFeed(Encoding.UTF8.GetString(Download(Feed)),Current,url=>Encoding.UTF8.GetString(Download(url)));}catch(WebException ex){throw new WebException("GitHub could not be reached. "+ex.Message,limited);}}
    }
    // The feed names versions but not their files, so the published checksum list
    // shows whether a version has a Windows package.
    internal static ReleaseInfo SelectFeed(string feed,ReleaseVersion current,Func<string,string> read){
        var tags=Regex.Matches(feed,"<link [^>]*href=\"https://github\\.com/saad-rafeque/QuietMetrics/releases/tag/([^\"/]+)\"",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant).Cast<Match>().Select(x=>x.Groups[1].Value);
        var newer=tags.Select(x=>new{Tag=x,Version=ReleaseVersion.Parse(x)}).Where(x=>x.Version!=null&&x.Version.CompareTo(current)>0&&(current.Beta||!x.Version.Beta)).OrderByDescending(x=>x.Version);
        foreach(var item in newer.Take(5)){
            string prefix=ReleasesPage+"/download/"+item.Tag+"/",sums;
            try{sums=read(prefix+Sums);}catch(WebException ex){var answer=ex.Response as HttpWebResponse;if(answer==null||answer.StatusCode!=HttpStatusCode.NotFound)throw;continue;}
            if(Listed(sums).Length==1)return new ReleaseInfo{Version=item.Version,PackageUrl=prefix+Package,SumsUrl=prefix+Sums,Digest=""};
        }
        return null;
    }
    // Checksum lines for the Windows package.
    static string[] Listed(string sums){return sums.Split('\n').Select(x=>x.Trim().Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries)).Where(x=>x.Length==2&&x[1].TrimStart('*')==Package).Select(x=>x[0]).ToArray();}

    // The newest version that has a Windows package. Stable copies ignore betas.
    internal static ReleaseInfo Select(string json,ReleaseVersion current){
        var releases=new JavaScriptSerializer{MaxJsonLength=MaximumDownload}.DeserializeObject(json) as object[];if(releases==null)throw new InvalidDataException("Unexpected answer from GitHub.");
        ReleaseInfo best=null;
        foreach(var release in releases.OfType<Dictionary<string,object>>()){
            var version=ReleaseVersion.Parse(Text(release,"tag_name"));if(version==null||Flag(release,"draft")||version.CompareTo(current)<=0)continue;
            if((version.Beta||Flag(release,"prerelease"))&&!current.Beta)continue;if(best!=null&&version.CompareTo(best.Version)<=0)continue;
            var assets=release.ContainsKey("assets")?release["assets"] as object[]:null;if(assets==null)continue;
            string prefix=ReleasesPage+"/download/"+Text(release,"tag_name")+"/";
            var package=assets.OfType<Dictionary<string,object>>().FirstOrDefault(x=>Text(x,"name")==Package);var sums=assets.OfType<Dictionary<string,object>>().FirstOrDefault(x=>Text(x,"name")==Sums);
            if(package==null||sums==null||Text(package,"browser_download_url")!=prefix+Package||Text(sums,"browser_download_url")!=prefix+Sums)continue;
            best=new ReleaseInfo{Version=version,PackageUrl=prefix+Package,SumsUrl=prefix+Sums,Digest=Text(package,"digest")};
        }
        return best;
    }
    static string Text(Dictionary<string,object> item,string key){object value;return item.TryGetValue(key,out value)?value as string??"":"";}
    static bool Flag(Dictionary<string,object> item,string key){object value;return item.TryGetValue(key,out value)&&value is bool&&(bool)value;}

    // Downloads, verifies and swaps the executable. The running copy continues
    // from the renamed file until it exits.
    internal static void Install(ReleaseInfo release,string executable){
        byte[] sums=Download(release.SumsUrl),package=Download(release.PackageUrl);
        Verify(package,Encoding.UTF8.GetString(sums),release.Digest);Replace(executable,Extract(package),release.Version);
    }
    internal static void Verify(byte[] package,string sums,string digest){
        string actual=Hash(package);
        var listed=Listed(sums);
        if(listed.Length!=1||!string.Equals(listed[0],actual,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("The download does not match its published checksum, so it was not installed.");
        if(!string.IsNullOrEmpty(digest)&&!string.Equals(digest,"sha256:"+actual,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("The download does not match GitHub's record of it, so it was not installed.");
    }
    internal static string Hash(byte[] data){using(var sha=SHA256.Create())return string.Concat(sha.ComputeHash(data).Select(x=>x.ToString("x2",CultureInfo.InvariantCulture)));}
    internal static byte[] Extract(byte[] package){
        using(var archive=new ZipArchive(new MemoryStream(package),ZipArchiveMode.Read)){
            var entries=archive.Entries.Where(x=>x.FullName==Executable).ToArray();if(entries.Length!=1||entries[0].Length>MaximumDownload)throw new InvalidDataException("The update package has no usable "+Executable+".");
            using(var stream=entries[0].Open())return ReadLimited(stream);
        }
    }
    internal static void Replace(string executable,byte[] content,ReleaseVersion expected){
        string incoming=executable+".new",old=executable+".old";
        try{
            File.WriteAllBytes(incoming,content);var info=FileVersionInfo.GetVersionInfo(incoming);
            if(info.ProductName!="QuietMetrics"||info.ProductVersion!=expected.ToString())throw new InvalidDataException("The update package contains a different version, so it was not installed.");
            File.Delete(old);File.Move(executable,old);
            try{File.Move(incoming,executable);}catch{File.Move(old,executable);throw;}
        }finally{try{File.Delete(incoming);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    internal static void RemovePrevious(string executable){try{File.Delete(executable+".old");}catch(IOException){}catch(UnauthorizedAccessException){}}

    internal static byte[] Download(string url){
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        var request=(HttpWebRequest)WebRequest.Create(url);request.UserAgent="QuietMetrics-updater";request.Timeout=request.ReadWriteTimeout=20000;request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        using(var response=request.GetResponse())using(var stream=response.GetResponseStream()){if(response.ResponseUri.Scheme!=Uri.UriSchemeHttps)throw new InvalidDataException("The update was not offered over a secure connection.");return ReadLimited(stream);}
    }
    static byte[] ReadLimited(Stream stream){
        using(var copy=new MemoryStream()){var buffer=new byte[81920];int read;while((read=stream.Read(buffer,0,buffer.Length))>0){copy.Write(buffer,0,read);if(copy.Length>MaximumDownload)throw new InvalidDataException("The download is larger than expected.");}return copy.ToArray();}
    }
    // --update: 0 installed, 1 failed, 2 already current.
    internal static int Run(){
        try{var release=Check();if(release==null)return 2;Install(release,System.Windows.Forms.Application.ExecutablePath);return 0;}
        catch(Exception ex){Config.Log(ex);return 1;}
    }
}
}
