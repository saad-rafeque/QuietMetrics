using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace QuietMetrics {
// Windows gives normal apps no dependable CPU temperature: reading the sensor needs
// a kernel driver. The app's own service (CpuDriver.cs) supplies it after a one-time
// setup. The other readers here use a monitor the user already runs, on this PC only.
internal enum CpuState {Off,Reading,NoDriver,Unsupported,Failed}
internal sealed class CpuSample {internal CpuState State;internal double Celsius=double.NaN;internal string Detail="";}

// One read-only block of shared memory. Nothing can be sent to the service.
internal static class CpuBoard {
    internal const string Shared=@"Global\QuietMetrics-CpuTemperature";
    const int Magic=0x31434D51,Size=128,Text=96;
    internal static MemoryMappedFile Create(string name){
        var rules=new MemoryMappedFileSecurity();
        foreach(var item in new[]{WellKnownSidType.LocalSystemSid,WellKnownSidType.BuiltinAdministratorsSid})rules.AddAccessRule(new AccessRule<MemoryMappedFileRights>(new SecurityIdentifier(item,null),MemoryMappedFileRights.FullControl,AccessControlType.Allow));
        rules.AddAccessRule(new AccessRule<MemoryMappedFileRights>(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid,null),MemoryMappedFileRights.Read,AccessControlType.Allow));
        return MemoryMappedFile.CreateNew(name,Size,MemoryMappedFileAccess.ReadWrite,MemoryMappedFileOptions.None,rules,HandleInheritability.None);
    }
    internal static void Write(MemoryMappedFile map,CpuSample sample,long now){
        var data=new byte[Size];BitConverter.GetBytes(Magic).CopyTo(data,0);BitConverter.GetBytes((int)sample.State).CopyTo(data,4);BitConverter.GetBytes(now).CopyTo(data,8);BitConverter.GetBytes(sample.Celsius).CopyTo(data,16);
        string text=sample.Detail.Length>Text?sample.Detail.Substring(0,Text):sample.Detail;Encoding.ASCII.GetBytes(text,0,text.Length,data,24);
        // A zero time marks a write in progress.
        using(var view=map.CreateViewAccessor(0,Size)){view.Write(8,0L);view.WriteArray(16,data,16,Size-16);view.WriteArray(0,data,0,8);Thread.MemoryBarrier();view.Write(8,now);}
    }
    internal static CpuSample Read(string name,long now){
        try{
            using(var map=MemoryMappedFile.OpenExisting(name,MemoryMappedFileRights.Read))using(var view=map.CreateViewAccessor(0,Size,MemoryMappedFileAccess.Read)){
                long stamp=view.ReadInt64(8);Thread.MemoryBarrier();var data=new byte[Size];view.ReadArray(0,data,0,Size);Thread.MemoryBarrier();
                if(stamp==0||stamp!=view.ReadInt64(8)||BitConverter.ToInt32(data,0)!=Magic||now<stamp||now-stamp>8000)return new CpuSample();
                var state=(CpuState)BitConverter.ToInt32(data,4);
                return new CpuSample{State=state,Celsius=state==CpuState.Reading?ReadingValidity.Celsius(BitConverter.ToDouble(data,16)):double.NaN,Detail=Encoding.ASCII.GetString(data,24,Text).TrimEnd('\0')};
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return new CpuSample();
    }
}

// LibreHardwareMonitor's web server (Options > Remote Web Server > Run).
internal static class MonitorServer {
    static readonly Regex Degrees=new Regex(@"^\s*(-?\d{1,4}(?:[.,]\d+)?)\s*°\s*([CF])\s*$",RegexOptions.CultureInvariant);
    internal static List<SensorValue> Read(){
        // The server answers only to the address it was set up with.
        foreach(string host in new[]{"127.0.0.1","localhost"}){
            try{return Parse(Fetch("http://"+host+":8085/data.json"));}
            catch(WebException ex){if(ex.Response==null)break;ex.Response.Dispose();}
            catch(IOException){break;}catch(ArgumentException){break;}catch(InvalidOperationException){break;}
        }
        return new List<SensorValue>();
    }
    static string Fetch(string url){
        var request=(HttpWebRequest)WebRequest.Create(url);request.Proxy=null;request.AllowAutoRedirect=false;request.KeepAlive=false;request.Timeout=request.ReadWriteTimeout=2000;
        using(var response=request.GetResponse())using(var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8)){
            var text=new StringBuilder();var buffer=new char[16384];int read;while((read=reader.Read(buffer,0,buffer.Length))>0){text.Append(buffer,0,read);if(text.Length>8000000)throw new IOException("Unexpected answer from port 8085.");}return text.ToString();
        }
    }
    internal static List<SensorValue> Parse(string json){
        var result=new List<SensorValue>();Collect(new JavaScriptSerializer{MaxJsonLength=8000000}.DeserializeObject(json) as Dictionary<string,object>,result);return result;
    }
    static void Collect(Dictionary<string,object> node,List<SensorValue> result){
        if(node==null)return;object value;
        string id=node.TryGetValue("SensorId",out value)?value as string??"":"",name=node.TryGetValue("Text",out value)?value as string??"":"";
        double celsius=id.Contains("/temperature/")&&node.TryGetValue("Value",out value)?Celsius(value as string):double.NaN;
        if(!double.IsNaN(celsius))result.Add(new SensorValue{Name=name,Identifier=id,Value=celsius});
        var children=node.TryGetValue("Children",out value)?value as object[]:null;if(children!=null)foreach(var child in children)Collect(child as Dictionary<string,object>,result);
    }
    // The server sends display text such as "45,5 °C", in the user's format and unit.
    internal static double Celsius(string text){
        var match=Degrees.Match(text??"");if(!match.Success)return double.NaN;
        double value=double.Parse(match.Groups[1].Value.Replace(',','.'),CultureInfo.InvariantCulture);return match.Groups[2].Value=="F"?(value-32)/1.8:value;
    }
}

// Core Temp publishes its readings in shared memory. Layout from its developer page.
internal static class CoreTemp {
    const int JunctionMax=1024,CoreCount=1536,CpuCount=1540,Temperatures=1544,Fahrenheit=2684,FromMaximum=2685;
    internal const int Size=2688;
    internal static List<SensorValue> Read(){
        try{
            using(var map=MemoryMappedFile.OpenExisting("CoreTempMappingObjectEx",MemoryMappedFileRights.Read))using(var view=map.CreateViewAccessor(0,Size,MemoryMappedFileAccess.Read)){
                var data=new byte[Size];view.ReadArray(0,data,0,Size);return Parse(data);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return new List<SensorValue>();
    }
    internal static List<SensorValue> Parse(byte[] data){
        var result=new List<SensorValue>();uint cores=BitConverter.ToUInt32(data,CoreCount),cpus=BitConverter.ToUInt32(data,CpuCount);
        bool fahrenheit=data[Fahrenheit]!=0,margin=data[FromMaximum]!=0;
        // The unit of a margin is undocumented when Fahrenheit is on, so that mix is not read.
        if(cores==0||cores>256||cpus==0||cpus>128||cores*cpus>256||fahrenheit&&margin)return result;
        for(int i=0;i<cores*cpus;i++){
            double value=BitConverter.ToSingle(data,Temperatures+4*i);
            if(margin)value=BitConverter.ToUInt32(data,JunctionMax+4*(int)(i/cores))-value;else if(fahrenheit)value=(value-32)/1.8;
            result.Add(new SensorValue{Name="CPU Core #"+(i%cores+1),Identifier="/coretemp/"+i/cores+"/temperature/"+i%cores,Value=value});
        }
        return result;
    }
}

internal static class CpuTemperature {
    internal const string Help="https://github.com/saad-rafeque/QuietMetrics#cpu-temperature";
    // The value a CPU itself regulates by comes first. Tctl alone can carry an offset.
    static readonly string[] Preferred={"CPU Package","Core (Tdie)","Core (Tctl/Tdie)","Core (Tctl)"};
    internal static SensorValue Select(IEnumerable<SensorValue> sensors){
        var cpu=sensors.Where(x=>SensorProvider.IsReading(x)&&!GpuVendor.Has(x.Name,"Average")&&new[]{"/intelcpu/","/amdcpu/","/coretemp/"}.Any(p=>x.Identifier.StartsWith(p,StringComparison.OrdinalIgnoreCase))).OrderByDescending(x=>x.Value).ToArray();
        // With two processors the hotter one is shown.
        foreach(string name in Preferred){var found=cpu.FirstOrDefault(x=>string.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase));if(found!=null)return found;}
        return cpu.FirstOrDefault();
    }
}
}
