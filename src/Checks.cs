using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

namespace QuietMetrics {
internal static class Checks {
    static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
    public static int Run(){
        var results=new List<string>();
        try {
            results.AddRange(CollisionChecks.Run());results.AddRange(LayoutChecks.Run());results.AddRange(GpuChecks.Run());results.AddRange(CpuChecks.Run());results.AddRange(UpdateChecks.Run());
            Require(Catalog.Percent(double.NaN)=="—","Missing readings must not look like zero");
            Require(Catalog.Rate(125000,true)=="1 Mbps","Bits/bytes conversion");
            Require(Catalog.Rate(125000,false)=="125 KB/s","Decimal byte units");results.Add("PASS: units and unavailable values");
            Require(Catalog.Capacity(8589934592d)=="8 GiB","Memory/storage capacity must use explicit binary units");Require(Catalog.Rate(1000,true)=="8 Kbps","One KB/s equals eight Kbps");
            Require(Catalog.Rate(999500,false)=="1 MB/s"&&Catalog.Rate(999500000,false)=="1 GB/s","Rounded rate must promote units before four-digit overflow");Require(Catalog.Capacity(1023.6*1024)=="1 MiB","Binary rounding must promote at 1024");
            Require(Layout.FitCount(new[]{70,70,100,100},326,14,24)==4,"Exact fit should retain all metrics");
            Require(Layout.FitCount(new[]{70,70,100,100},300,14,24)==3,"Overflow must reserve its own space");
            Require(Layout.FitCount(new[]{70,70},40,14,24)==0,"Narrow strip must show only overflow");results.Add("PASS: exact-fit and narrow-strip overflow layout");
            var p=new Preferences{Metrics=new List<string>{"cpu","invalid","cpu","free"},FontSize=100,Offset=-9000};p.Normalize();
            Require(p.Metrics.SequenceEqual(new[]{"cpu","free"})&&p.FontSize==18&&p.Offset==-2000,"Settings validation");results.Add("PASS: preference validation");
            var parsed=new JavaScriptSerializer().Deserialize<Preferences>(new JavaScriptSerializer().Serialize(p));Require(parsed.Metrics.SequenceEqual(p.Metrics),"Settings round-trip");results.Add("PASS: settings serialization");
            var cloned=p.Copy();cloned.Metrics.Clear();Require(p.Metrics.Count==2,"Preview snapshots must not share metric lists");results.Add("PASS: independent preference snapshots");
            string old=Config.DirectoryPath;try{Config.DirectoryPath=Path.Combine(Path.GetTempPath(),"QuietMetrics-test-"+Guid.NewGuid().ToString("N"));Config.Save(p);Config.Save(new Preferences());Require(Config.Load().Metrics.Count==4,"Atomic save replacement");File.WriteAllText(Config.FilePath,"invalid");Require(Config.Load().Metrics.Contains("cpu"),"Corruption recovery");File.Delete(Config.FilePath);Directory.Delete(Config.DirectoryPath);}finally{Config.DirectoryPath=old;}
            results.Add("PASS: atomic save and corrupt-file recovery");
            var window=new SampleWindow();Require(!window.Advance(1000)&&window.Advance(2000),"First interval must warm up");Require(!window.Advance(120000)&&window.Advance(121000),"Missed resume event / long scheduling gap must reset");Require(!window.Advance(120000),"Backward time rejected");window.Reset();Require(!window.Advance(122000),"Explicit reset must warm up");
            Require(ReadingValidity.Rate(1000,3000,2)==1000,"Network uses actual elapsed time");Require(double.IsNaN(ReadingValidity.Rate(3000,1000,1)),"Counter rollback must not spike");Require(double.IsNaN(ReadingValidity.Rate(1000,9000000,120)),"Sleep gap must not become a current rate");Require(double.IsNaN(ReadingValidity.Rate(1000,1200,0)),"Zero interval rejected");
            Require(ReadingValidity.Cpu(100,200,100,150,300,200)==75,"CPU idle subtraction");Require(double.IsNaN(ReadingValidity.Cpu(100,200,100,90,300,200)),"CPU counter rollback rejected");
            var oldSample=new Snapshot{Stamp=Native.Now-5000,Cpu=99,Ram=99,Disk=99,Read=9999,Write=9999,Up=9999,Down=9999,StorageFree=100,StorageTotal=1000};Require(Catalog.Items.All(x=>Catalog.Value(x.Id,oldSample,new Preferences())=="—"),"Every stale taskbar reading must disappear");Require(!ReadingValidity.Fresh(10000,9000),"Future timestamps rejected");
            results.Add("PASS: sleep gaps, missed events, counter rollback, elapsed-time rates, CPU math, stale values");
            var ready=new Snapshot{Status="Live",Cpu=20,Ram=50,Up=0,Down=0,NetworkState=NetworkReadingState.Live};var displayPrefs=new Preferences();
            Require(ReadingValidity.StripReady(ready,displayPrefs),"Valid zero traffic must show normally");
            ready.NetworkState=NetworkReadingState.WarmingUp;Require(ReadingValidity.StripReady(ready,displayPrefs)&&Catalog.StripValue("up",ready,displayPrefs)=="Wait","A new adapter baseline must not hide valid CPU/RAM");
            ready.Cpu=double.NaN;Require(ReadingValidity.StripReady(ready,displayPrefs)&&Catalog.StripValue("cpu",ready,displayPrefs)=="N/A","An unavailable CPU counter must not hide valid readings");ready.Cpu=20;
            ready.NetworkState=NetworkReadingState.Offline;ready.Up=ready.Down=double.NaN;Require(ReadingValidity.StripReady(ready,displayPrefs)&&Catalog.Value("up",ready,displayPrefs)=="Offline","No route must remain explicit, not hide all CPU/RAM indefinitely or invent zero traffic");
            ready.NetworkState=NetworkReadingState.Unavailable;Require(ReadingValidity.StripReady(ready,displayPrefs)&&Catalog.Value("down",ready,displayPrefs)=="N/A","Failed counters must remain explicit");
            ready.Status="Warming up";Require(!ReadingValidity.StripReady(ready,displayPrefs),"Startup/resume must hide incomplete strip");ready.Status="Recovering";Require(!ReadingValidity.StripReady(ready,displayPrefs),"Recovery cannot display old numbers");
            ready.Status="Live";ready.Stamp=Native.Now-5000;Require(!ReadingValidity.StripReady(ready,displayPrefs),"A stalled sample must hide the strip");
            results.Add("PASS: startup/recovery strip gate, fresh zero traffic, explicit offline and unavailable network states");
            using(var sampler=new Sampler(new Preferences())) {
                sampler.DetailsOpen=true;
                sampler.Start();Thread.Sleep(4200);var s=sampler.Latest;
                Require(!double.IsNaN(s.Cpu)&&s.Cpu>=0&&s.Cpu<=100,"CPU sampler");Require(s.Ram>0&&s.Ram<=100&&s.RamTotal>0,"RAM sampler");Require(s.StorageTotal>0&&s.StorageFree>=0,"Storage sampler");Require(s.Adapter!="Detecting connection…","Route selection");
                results.Add("PASS: live CPU, RAM, storage and route sampling");results.Add("Readings: "+new JavaScriptSerializer().Serialize(new{cpu=s.Cpu,ram=s.Ram,page=Safe(s.Page),disk=Safe(s.Disk),read=Safe(s.Read),write=Safe(s.Write),up=Safe(s.Up),down=Safe(s.Down),adapter=s.Adapter}));
                int networkGeneration=s.Generation;var beforeNetwork=sampler.Latest;for(int i=0;i<20;i++)sampler.InvalidateNetwork();
                Require(ReferenceEquals(beforeNetwork,sampler.Latest),"Network notifications must not blank CPU/RAM immediately");
                WaitFor(()=>!ReferenceEquals(beforeNetwork,sampler.Latest),2000);Require(sampler.Latest.Generation==networkGeneration&&ReadingValidity.Finite(sampler.Latest.Cpu),"Network reconnect must not reset CPU or the whole generation");
                if(sampler.Latest.NetworkState==NetworkReadingState.WarmingUp)WaitFor(()=>sampler.Latest.NetworkState!=NetworkReadingState.WarmingUp,2500);
                for(int tick=0;tick<3;tick++){
                    var beforeNotice=sampler.Latest;bool hadNetwork=beforeNotice.NetworkState==NetworkReadingState.Live;sampler.InvalidateNetwork();WaitFor(()=>!ReferenceEquals(beforeNotice,sampler.Latest),2000);
                    Require(sampler.Latest.Generation==networkGeneration&&ReadingValidity.Finite(sampler.Latest.Cpu),"Repeated address events must not hide CPU/RAM");
                    if(hadNetwork&&sampler.Latest.Adapter==beforeNotice.Adapter)Require(sampler.Latest.NetworkState==NetworkReadingState.Live,"An unchanged adapter must keep its baseline across repeated address events");
                }
                results.Add("PASS: burst and repeated network notifications preserve CPU/RAM and an unchanged adapter baseline");
                sampler.SetPaused(true);var paused=sampler.Latest;Thread.Sleep(1200);Require(ReferenceEquals(paused,sampler.Latest)&&double.IsNaN(paused.Cpu),"Suspended sampler must stop and clear readings");
                sampler.SetPaused(false);WaitFor(()=>sampler.Latest.Status=="Warming up",1500);var warming=sampler.Latest;Require(double.IsNaN(warming.Cpu)&&double.IsNaN(warming.Up)&&double.IsNaN(warming.Down)&&double.IsNaN(warming.Read)&&double.IsNaN(warming.Write)&&double.IsNaN(warming.Gpu)&&double.IsNaN(warming.GpuTemp),"No rates may cross suspend/resume");WaitFor(()=>sampler.Latest.Status=="Live"&&!double.IsNaN(sampler.Latest.Cpu),3500);
                for(int i=0;i<3;i++){sampler.Invalidate();Require(double.IsNaN(sampler.Latest.Cpu),"Recovery clears cached values");WaitFor(()=>sampler.Latest.Status=="Live"&&!double.IsNaN(sampler.Latest.Cpu),4000);}
                sampler.DetailsOpen=false;WaitFor(()=>!ReferenceEquals(sampler.Latest,warming)&&double.IsNaN(sampler.Latest.Gpu)&&double.IsNaN(sampler.Latest.Disk)&&double.IsNaN(sampler.Latest.StorageTotal),2500);
                results.Add("PASS: live suspend/resume handler, warm-up suppression, repeated recovery, hidden disk/GPU/storage stop");
            }
            Write("self-test.txt",string.Join(Environment.NewLine,results.ToArray()));return 0;
        }catch(Exception ex){results.Add("FAIL: "+ex);Write("self-test.txt",string.Join(Environment.NewLine,results.ToArray()));return 1;}
    }
    static void WaitFor(Func<bool> condition,int timeout){var watch=System.Diagnostics.Stopwatch.StartNew();while(!condition()){if(watch.ElapsedMilliseconds>timeout)throw new Exception("Recovery did not complete within "+timeout+" ms");Thread.Sleep(10);}}
    static object Safe(double v){return double.IsNaN(v)?null:(object)Math.Round(v,2);}
    public static int Diagnose(){
        using(var locator=new TaskbarLocator())using(var sampler=new Sampler(new Preferences())) {
            sampler.DetailsOpen=true;sampler.Start();Thread.Sleep(6500);var s=sampler.Latest;
            var info=new{time=s.Time,os=Environment.OSVersion.ToString(),cpu=Safe(s.Cpu),ram=Safe(s.Ram),pagefile=Safe(s.Page),disk=Safe(s.Disk),read=Safe(s.Read),write=Safe(s.Write),upload=Safe(s.Up),download=Safe(s.Down),gpu=Safe(s.Gpu),gpuTemperature=Safe(s.GpuTemp),gpus=s.Gpus.Select(x=>new{number=x.Number,name=x.Name,vendor=x.Vendor.ToString("X4"),temperature=Safe(x.Temperature),fanRpm=Safe(x.FanRpm),powerPercent=Safe(x.PowerPercent),memoryUsed=Safe(x.MemoryUsed),memoryTotal=Safe(x.MemoryTotal),source=x.Source}).ToArray(),sensors=s.Temperature,adapter=s.Adapter,taskbars=locator.Spaces.Select(x=>new{screen=x.Screen,bounds=x.Bounds.ToString(),scale=x.Scale,gaps=x.Gaps.Select(y=>y.ToString()).ToArray()}).ToArray()};
            Write("diagnostics.json",new JavaScriptSerializer().Serialize(info));return 0;
        }
    }
    static void Write(string name,string value){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name),value);}
}
}
