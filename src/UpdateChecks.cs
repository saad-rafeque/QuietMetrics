using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
namespace QuietMetrics {
internal static class UpdateChecks {
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    static void Refuse(Action action,string message){try{action();}catch(InvalidDataException){return;}throw new Exception(message);}
    static string Release(string tag,bool pre,string assets,string host="https://github.com/saad-rafeque/QuietMetrics"){
        return "{\"tag_name\":\""+tag+"\",\"draft\":false,\"prerelease\":"+(pre?"true":"false")+",\"assets\":["+string.Join(",",assets.Split(' ').Select(x=>"{\"name\":\""+x+"\",\"digest\":null,\"browser_download_url\":\""+host+"/releases/download/"+tag+"/"+x+"\"}"))+"]}";
    }
    static string Pick(string current,params string[] releases){var found=Updater.Select("["+string.Join(",",releases)+"]",ReleaseVersion.Parse(current));return found==null?"none":found.Version.ToString();}
    internal static IEnumerable<string> Run(){
        string[] order={"1.1.1","1.2.0-beta.1","1.2.0-beta.2","1.2.0-beta.10","1.2.0","1.10.0"};
        for(int i=1;i<order.Length;i++)Require(ReleaseVersion.Parse(order[i-1]).CompareTo(ReleaseVersion.Parse(order[i]))<0,order[i]+" must be newer than "+order[i-1]);
        Require(new[]{"","v1","1.2","1.2.0-rc.1","1.2.0-beta.1x"," 1.2.0"}.All(x=>ReleaseVersion.Parse(x)==null)&&ReleaseVersion.Parse("v1.2.0-beta.3").ToString()=="1.2.0-beta.3","Version format");
        Require(Updater.Current!=null,"This build must know its own version");
        const string both="QuietMetrics-portable.zip SHA256SUMS.txt",linux="QuietMetrics-linux.tar.gz SHA256SUMS.txt";
        var beta=Release("v1.3.0-beta.1",true,both);var stable=Release("v1.2.0",false,both);
        Require(Pick("1.1.1",beta,stable)=="1.2.0"&&Pick("1.2.0-beta.1",stable)=="1.2.0"&&Pick("1.2.0-beta.1",beta,stable)=="1.3.0-beta.1"&&Pick("1.2.0",beta,stable)=="none","Stable copies ignore betas; beta copies see both");
        Require(Pick("1.1.1",Release("v2.0.0",false,linux),stable)=="1.2.0"&&Pick("1.1.1",Release("v2.0.0",false,"QuietMetrics-portable.zip"))=="none","A release without a Windows package or checksums is skipped");
        Require(Pick("1.1.1",Release("v2.0.0",false,both,"https://example.com/x"))=="none","Files outside this project's releases are refused");
        // The release feed stands in when GitHub's hourly request limit is used up.
        Func<string,string> entry=tag=>"<entry><id>tag:github.com,2008:Repository/1/"+tag+"</id><link rel=\"alternate\" type=\"text/html\" href=\"https://github.com/saad-rafeque/QuietMetrics/releases/tag/"+tag+"\"/><content type=\"html\">&lt;a href=&quot;https://github.com/saad-rafeque/QuietMetrics/releases/tag/v9.9.9&quot;&gt;</content></entry>";
        string feed="<feed>"+entry("v1.3.0-beta.1")+entry("v1.2.1")+entry("v1.2.0")+entry("notes")+"</feed>",listed=new string('a',64)+"  QuietMetrics-portable.zip\n";
        Func<string,Func<string,string>,string> pick=(current,read)=>{var found=Updater.SelectFeed(feed,ReleaseVersion.Parse(current),read);return found==null?"none":found.Version+" "+found.PackageUrl;};
        Require(pick("1.1.1",url=>listed)=="1.2.1 https://github.com/saad-rafeque/QuietMetrics/releases/download/v1.2.1/QuietMetrics-portable.zip","The feed must give the newest stable version");
        Require(pick("1.2.0-beta.2",url=>listed).StartsWith("1.3.0-beta.1 ")&&pick("1.2.1",url=>listed)=="none","Feed channels must match the normal check");
        Require(pick("1.1.1",url=>url.Contains("v1.2.1")?new string('a',64)+"  QuietMetrics-linux.zip\n":listed).StartsWith("1.2.0 "),"A feed version without a Windows package is skipped");
        yield return "PASS: update versions, stable/beta channels, missing packages and foreign download addresses";

        string folder=Path.Combine(Path.GetTempPath(),"QuietMetrics-update-"+Guid.NewGuid().ToString("N")),target=Path.Combine(folder,Updater.Executable);
        Directory.CreateDirectory(folder);
        try{
            byte[] self=File.ReadAllBytes(System.Windows.Forms.Application.ExecutablePath),package;
            using(var memory=new MemoryStream()){using(var archive=new ZipArchive(memory,ZipArchiveMode.Create,true))using(var stream=archive.CreateEntry(Updater.Executable).Open())stream.Write(self,0,self.Length);package=memory.ToArray();}
            string hash;using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(package)).Replace("-","").ToLowerInvariant();
            string sums=new string('0',64)+"  QuietMetrics-source.zip\r\n"+hash+"  QuietMetrics-portable.zip\r\n";
            Updater.Verify(package,sums,"sha256:"+hash);Updater.Verify(package,sums,"");
            var altered=(byte[])package.Clone();altered[altered.Length/2]^=1;
            Refuse(()=>Updater.Verify(altered,sums,""),"A changed download must be refused");Refuse(()=>Updater.Verify(package,"",""),"A missing checksum must be refused");Refuse(()=>Updater.Verify(package,sums,"sha256:"+new string('0',64)),"A digest mismatch must be refused");
            Require(Updater.Extract(package).SequenceEqual(self),"Package contents");
            File.WriteAllText(target,"previous");File.WriteAllText(target+".old","older");
            Refuse(()=>Updater.Replace(target,self,ReleaseVersion.Parse("9.9.9")),"A package with another version must be refused");Require(File.ReadAllText(target)=="previous"&&!File.Exists(target+".new"),"A refused update must leave the app unchanged");
            Updater.Replace(target,self,Updater.Current);Require(File.ReadAllBytes(target).SequenceEqual(self)&&File.ReadAllText(target+".old")=="previous","Replacement keeps the previous file until the new copy starts");
            Updater.RemovePrevious(target);Require(!File.Exists(target+".old"),"Previous file cleanup");
        }finally{Directory.Delete(folder,true);}
        yield return "PASS: altered, unlisted and mislabelled updates are refused; replacement and cleanup";
    }
}
}
