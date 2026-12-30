using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
namespace QuietMetrics {
// Regressions found by the 2026 audit. Each check runs on its own, so one
// failure does not hide the others.
internal static class AuditChecks {
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    internal static bool Run(List<string> report,MonitorContext context){
        bool ok=true;
        ok&=Check(report,"strip cells reserve enough width for every displayed value",StripWidths);
        ok&=Check(report,"strip text is scaled for DPI exactly once",FontScale);
        ok&=Check(report,"taskbar tooltips work on the never-activated strip",()=>Tooltip(context));
        ok&=Check(report,"WPF panels use per-monitor DPI scaling",PanelScaling);
        ok&=Check(report,"a bunched timer tick does not discard a live baseline",BunchedTick);
        ok&=Check(report,"opening the dashboard keeps the disk baseline",DiskBaseline);
        return ok;
    }
    static bool Check(List<string> report,string name,Action body){
        try{body();report.Add("PASS: "+name);return true;}
        catch(Exception ex){var inner=ex is TargetInvocationException&&ex.InnerException!=null?ex.InnerException:ex;report.Add("FAIL: "+name+" ["+inner.Message+"]");return false;}
    }
    static void StripWidths(){
        var values=new[]{0d,9.94,12.3,99.9,100,999,1000,9940,12300,99900,999000,9.94e6,12.3e6,99.9e6,999e6,99.9e9,1023*1024d,99.9*1048576,1023*1048576d,99.9*1073741824,999*1073741824d,1023*1073741824d};
        foreach(string units in new[]{"bytes","bits"})foreach(bool labels in new[]{false,true}){
            var p=new Preferences{NetworkUnits=units,ShowLabels=labels,Metrics=Catalog.Items.Select(x=>x.Id).ToList()};p.Normalize();
            using(var drawing=new StripDrawing(p,1f,48))using(var bitmap=new Bitmap(1,1))using(var g=Graphics.FromImage(bitmap))foreach(double value in values){
                double percent=Math.Min(100,value);
                var sample=new Snapshot{Status="Live",NetworkState=NetworkReadingState.Live,Cpu=percent,Ram=percent,Page=percent,Gpu=percent,GpuTemp=Math.Min(150,value),Disk=percent,Read=value,Write=value,Up=value,Down=value,StorageTotal=value*2,StorageFree=value};
                foreach(var cell in drawing.Plan.Cells){
                    string text=(labels?Catalog.ShortName(cell.Id)+" ":"")+Catalog.StripValue(cell.Id,sample,p);
                    float needed=g.MeasureString(text,drawing.Font,int.MaxValue,StringFormat.GenericTypographic).Width,room=cell.Bounds.Width-drawing.IconSize-drawing.TextGap;
                    Require(needed<=room,"'"+text+"' needs "+needed.ToString("0.0")+" px but only "+room.ToString("0.0")+" px are reserved");
                }
            }
        }
    }
    static void FontScale(){
        // StripDrawing multiplies by the taskbar DPI itself. A new bitmap also
        // carries the system DPI, so the font may not scale with it again.
        using(var normal=new Bitmap(1,1))using(var scaled=new Bitmap(1,1))using(var font=Theme.Font(9*1.5f)){
            normal.SetResolution(96,96);scaled.SetResolution(144,144);
            using(var a=Graphics.FromImage(normal))using(var b=Graphics.FromImage(scaled))Require(Math.Abs(font.GetHeight(a)-font.GetHeight(b))<.1,"9 pt at 150% is "+font.GetHeight(a).ToString("0.0")+" px high on a 96 DPI surface and "+font.GetHeight(b).ToString("0.0")+" px on a 144 DPI surface");
        }
    }
    static void Tooltip(MonitorContext context){
        using(var bar=new TaskbarForm(context,"audit")){var tip=(System.Windows.Forms.ToolTip)typeof(TaskbarForm).GetField("tip",Hidden).GetValue(bar);Require(tip.ShowAlways,"ToolTip.ShowAlways is false, and the strip is never the active window");}
    }
    static void PanelScaling(){
        var property=typeof(System.Windows.Interop.HwndTarget).GetProperty("IsPerMonitorDpiScalingEnabled",Hidden);
        if(property==null)throw new Exception("This .NET Framework has no per-monitor scaling support to inspect");
        Require((bool)property.GetValue(null,null),"WPF per-monitor scaling is disabled for this process");
    }
    static Action TickOf(Sampler sampler){var tick=typeof(Sampler).GetMethod("Tick",Hidden);return()=>tick.Invoke(sampler,new object[]{null});}
    static void BunchedTick(){
        using(var sampler=new Sampler(new Preferences())){
            var tick=TickOf(sampler);tick();Thread.Sleep(400);tick();Require(sampler.Latest.Status=="Live","Baseline was not established");
            Thread.Sleep(30);tick();Require(sampler.Latest.Status=="Live","Status became '"+sampler.Latest.Status+"', which hides the strip");
            Thread.Sleep(400);tick();Require(sampler.Latest.Status=="Live"&&ReadingValidity.Finite(sampler.Latest.Cpu),"The interval after a bunched tick is not live");
        }
    }
    static void DiskBaseline(){
        using(var sampler=new Sampler(new Preferences{Metrics=new List<string>{"disk"}})){
            var tick=TickOf(sampler);for(int i=0;i<3;i++){tick();Thread.Sleep(400);}
            Require(ReadingValidity.Finite(sampler.Latest.Disk),"Disk counter is not available on this computer");
            sampler.DetailsOpen=true;tick();Require(ReadingValidity.Finite(sampler.Latest.Disk),"The disk reading dropped out when the dashboard opened");
        }
    }
}
}
