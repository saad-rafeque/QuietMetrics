using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace QuietMetrics {
public sealed class Preferences {
    public List<string> Metrics {get;set;}
    public List<string> Screens {get;set;}
    public string NetworkUnits {get;set;}
    public string Drive {get;set;}
    public bool HideFullscreen {get;set;}
    public bool StartWithWindows {get;set;}
    public bool CheckForUpdates {get;set;}
    public int Offset {get;set;}
    public int FontSize {get;set;}
    public int Spacing {get;set;}
    public bool ShowLabels {get;set;}
    public int IconSize {get;set;}
    public int LayoutRows {get;set;}
    public int RowSpacing {get;set;}
    public int VerticalOffset {get;set;}
    public string Alignment {get;set;}
    public List<MetricPlacement> Placements {get;set;}
    public Preferences Copy(){return new JavaScriptSerializer().Deserialize<Preferences>(new JavaScriptSerializer().Serialize(this));}
    public Preferences() { Metrics=new List<string>{"cpu","ram","up","down"}; Screens=new List<string>(); NetworkUnits="bytes"; Drive=Path.GetPathRoot(Environment.SystemDirectory); HideFullscreen=true; CheckForUpdates=true; FontSize=9; Spacing=14; IconSize=18;LayoutRows=2;RowSpacing=2;Alignment="right";Placements=MetricLayout.Preset(true); }
    public void Normalize() {
        if(Metrics==null) Metrics=new List<string>(); Metrics=Metrics.Where(x=>Catalog.Items.Any(m=>m.Id==x)).Distinct().ToList();
        if(Screens==null) Screens=new List<string>(); Screens=Screens.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct().ToList();
        if(NetworkUnits!="bits") NetworkUnits="bytes";
        FontSize=Math.Max(7,Math.Min(18,FontSize)); Spacing=Math.Max(0,Math.Min(48,Spacing)); Offset=Math.Max(-2000,Math.Min(2000,Offset));
        IconSize=Math.Max(14,Math.Min(28,IconSize));
        MetricLayout.Normalize(this);
        if(string.IsNullOrWhiteSpace(Drive)) Drive=Path.GetPathRoot(Environment.SystemDirectory);
    }
}
internal static class Config {
    internal static string DirectoryPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QuietMetrics");
    internal static string FilePath {get{return Path.Combine(DirectoryPath,"settings.json");}}
    public static Preferences Load() { try { var p=new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(FilePath)); p.Normalize(); return p; } catch { return new Preferences(); } }
    public static void Save(Preferences p) {
        Directory.CreateDirectory(DirectoryPath); var pending=FilePath+".tmp"; File.WriteAllText(pending,new JavaScriptSerializer().Serialize(p));
        if(File.Exists(FilePath)) File.Replace(pending,FilePath,null); else File.Move(pending,FilePath);
    }
    public static void Startup(bool enabled) {
        using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) {
            if(enabled) key.SetValue("QuietMetrics","\""+System.Windows.Forms.Application.ExecutablePath+"\" --background");
            else key.DeleteValue("QuietMetrics",false);
        }
    }
    public static bool StartupEnabled() { using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) return key!=null && key.GetValue("QuietMetrics")!=null; }
    public static void Log(Exception ex) { try { Directory.CreateDirectory(DirectoryPath); string path=Path.Combine(DirectoryPath,"errors.log"); if(File.Exists(path)&&new FileInfo(path).Length>256000) File.WriteAllText(path,""); File.AppendAllText(path,DateTime.Now.ToString("s")+" "+ex+Environment.NewLine); } catch {} }
}
internal sealed class Metric {
    public string Id, Name, Icon;
    public Metric(string id,string name,string icon) {Id=id;Name=name;Icon=icon;}
    public override string ToString(){return Name;}
}
internal static class Catalog {
    internal static readonly Metric[] Items={new Metric("cpu","CPU usage","\uE950"),new Metric("ram","RAM usage","\uE964"),new Metric("cputemp","CPU temperature","\uE9CA"),new Metric("page","Swap (Windows pagefile)","\uE8F1"),new Metric("gpu","GPU utilization","\uE950"),new Metric("gputemp","GPU temperature","\uE9CA"),new Metric("disk","Disk activity","\uEDA2"),new Metric("read","Disk read speed","\uE896"),new Metric("write","Disk write speed","\uE898"),new Metric("used","Storage used","\uE8B7"),new Metric("free","Storage free","\uE8B7"),new Metric("up","Network upload","\uE74A"),new Metric("down","Network download","\uE74B")};
    public static string Percent(double n) {return double.IsNaN(n)?"—":n.ToString("0")+"%";}
    public static string Temperature(double n) {return double.IsNaN(n)?"—":n.ToString("0")+" °C";}
    static string Scaled(double n,double divisor,string[] units){if(double.IsNaN(n)||double.IsInfinity(n)||n<0)return "—";int i=0;while(n>=divisor&&i<units.Length-1){n/=divisor;i++;}if(i<units.Length-1&&Math.Round(n,n>=100?0:1)>=divisor){n/=divisor;i++;}return n.ToString(n>=100?"0":"0.#")+" "+units[i];}
    public static string Size(double n){return Scaled(n,1000,new[]{"B","KB","MB","GB","TB","PB","EB"});}
    public static string Capacity(double n){return Scaled(n,1024,new[]{"B","KiB","MiB","GiB","TiB","PiB","EiB"});}
    public static string Rate(double n,bool bits){if(double.IsNaN(n)||double.IsInfinity(n)||n<0)return "—";return bits?Scaled(n*8,1000,new[]{"bps","Kbps","Mbps","Gbps","Tbps","Pbps","Ebps"}):Size(n)+"/s";}
    public static string Value(string id,Snapshot s,Preferences p) {
        if(!s.Fresh)return "—";
        if(id=="up"||id=="down"){
            if(s.NetworkState==NetworkReadingState.Offline)return "Offline";
            if(s.NetworkState==NetworkReadingState.Unavailable)return "N/A";
        }
        switch(id){case "cpu":return Percent(s.Cpu);case "ram":return Percent(s.Ram);case "page":return Percent(s.Page);case "gpu":return Percent(s.Gpu);case "gputemp":return Temperature(s.GpuTemp);case "cputemp":return Temperature(s.CpuTemp);case "disk":return Percent(s.Disk);case "read":return Rate(s.Read,false);case "write":return Rate(s.Write,false);case "used":return Capacity(s.StorageTotal-s.StorageFree);case "free":return Capacity(s.StorageFree);case "up":return Rate(s.Up,p.NetworkUnits=="bits");case "down":return Rate(s.Down,p.NetworkUnits=="bits");}return "—";
    }
    public static string ShortName(string id){switch(id){case "cpu":return "CPU";case "ram":return "RAM";case "page":return "SWP";case "gpu":return "GPU";case "gputemp":return "GPU°";case "cputemp":return "CPU°";case "disk":return "DSK";case "read":return "R";case "write":return "W";case "up":return "UP";case "down":return "DN";case "used":return "USED";default:return "FREE";}}
    internal static string StripValue(string id,Snapshot sample,Preferences preferences){
        if((id=="up" || id=="down") && sample.NetworkState==NetworkReadingState.WarmingUp)return "Wait";
        string value=Value(id,sample,preferences);
        return value=="—" ? "N/A" : value;
    }
}
}
