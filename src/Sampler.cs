using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;

namespace QuietMetrics {
internal enum NetworkReadingState { WarmingUp, Live, Offline, Unavailable }
internal sealed class Snapshot {
    public DateTime Time=DateTime.Now;
    public long Stamp=Native.Now;
    public int Generation;
    public string Status="Warming up";
    public bool Fresh {get{return ReadingValidity.Fresh(Stamp,Native.Now);}}
    public double Cpu=double.NaN,Ram=double.NaN,Page=double.NaN,Disk=double.NaN,Read=double.NaN,Write=double.NaN,Up=double.NaN,Down=double.NaN,Gpu=double.NaN,GpuTemp=double.NaN,CpuTemp=double.NaN;
    public double RamUsed=double.NaN,RamTotal=double.NaN,StorageFree=double.NaN,StorageTotal=double.NaN;
    public GpuReading[] Gpus=new GpuReading[0];
    public string Adapter="Detecting connection…",CpuSource="",Temperature="Unavailable — no hardware monitor";
    public NetworkReadingState NetworkState=NetworkReadingState.WarmingUp;
}
internal sealed class SensorReading {internal long Stamp;internal int Generation;internal string Text;internal SensorValue[] Values;}
internal sealed class GpuState {internal long Stamp;internal int Generation;internal GpuReading[] Gpus;}
// Each group keeps its own query. A counter that this computer lacks, such as the
// pagefile, is retried without discarding the baselines of the other groups.
internal sealed class CounterGroup : IDisposable {
    readonly string[] keys,paths;Counters counters;long nextRetry;
    internal CounterGroup(params string[] pairs){keys=pairs.Where((x,i)=>i%2==0).ToArray();paths=pairs.Where((x,i)=>i%2==1).ToArray();}
    internal bool Ready {get{return counters!=null&&counters.Ready;}}
    internal void Sample(bool wanted,long now){
        if(!wanted){Dispose();return;}
        if(counters!=null&&now>=nextRetry)Dispose();
        if(counters==null){counters=new Counters();for(int i=0;i<keys.Length;i++)counters.Add(keys[i],paths[i]);nextRetry=now+30000;}
        counters.Collect();if(keys.All(x=>!double.IsNaN(counters.Read(x))))nextRetry=now+30000;
    }
    internal double Read(string key){return counters==null?double.NaN:counters.Read(key);}
    public void Dispose(){if(counters!=null){counters.Dispose();counters=null;}}
}
internal sealed class Sampler : IDisposable {
    readonly object gate=new object();
    readonly object publication=new object();
    readonly SampleWindow continuity=new SampleWindow();
    readonly bool wideCpu=Native.GetActiveProcessorCount(0xffff)>64;
    readonly CounterGroup cpuCounters=new CounterGroup("cpu",@"\Processor Information(_Total)\% Processor Time");
    readonly CounterGroup pageCounters=new CounterGroup("page",@"\Paging File(_Total)\% Usage");
    readonly CounterGroup diskCounters=new CounterGroup("idle",@"\PhysicalDisk(_Total)\% Idle Time","read",@"\PhysicalDisk(_Total)\Disk Read Bytes/sec","write",@"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
    Counters gpu,gpuMemory;
    readonly GpuProbe gpuProbe=new GpuProbe();
    System.Threading.Timer timer;
    volatile bool disposed,paused;
    internal volatile bool DetailsOpen;
    internal volatile Preferences Preferences;
    internal volatile Snapshot Latest=new Snapshot();
    long previousIdle,previousKernel,previousUser,previousReceived,previousSent,netTime,adapterStamp,nextGpuRetry,lastSensor,nextGpuRead,nextErrorLog;
    string previousAdapter="";
    NetworkInterface cachedAdapter;
    uint cachedIndex;
    bool cachedV6;
    int generation,resetPending=1,networkResetPending,sensorBusy,gpuBusy;
    bool gpuProbeUsed;
    volatile SensorReading sensorReading;
    volatile GpuState gpuState;
    public Sampler(Preferences p){Preferences=p;}
    public void Start(){if(timer==null)timer=new System.Threading.Timer(Tick,null,0,1000);}
    internal void Invalidate(){lock(publication){Interlocked.Increment(ref generation);Interlocked.Exchange(ref resetPending,1);Latest=new Snapshot{Status="Recovering",Generation=generation};}}
    // Address changes can arrive in bursts on unrelated virtual adapters. Refresh
    // route metadata, but keep a valid baseline if the selected interface is the
    // same. Adapter identity, elapsed-time and rollback checks guard the interval.
    internal void InvalidateNetwork(){Interlocked.Exchange(ref networkResetPending,1);}
    internal void SetPaused(bool value){if(disposed)return;paused=value;lock(publication){Invalidate();Latest=new Snapshot{Status=value?"Paused":"Recovering",Generation=generation};}try{if(timer!=null)timer.Change(value?Timeout.Infinite:0,1000);}catch(ObjectDisposedException){}}
    void ResetBaselines(){
        previousIdle=previousKernel=previousUser=previousReceived=previousSent=netTime=0;previousAdapter="";cachedAdapter=null;adapterStamp=0;
        sensorReading=null;gpuState=null;lastSensor=nextGpuRetry=nextGpuRead=0;
        cpuCounters.Dispose();pageCounters.Dispose();diskCounters.Dispose();
        if(gpu!=null){gpu.Dispose();gpu=null;}if(gpuMemory!=null){gpuMemory.Dispose();gpuMemory=null;}
    }
    void Tick(object state){
        if(disposed||paused||!Monitor.TryEnter(gate))return;
        try{
            if(disposed||paused)return;
            long now=Native.Now;if(Thread.VolatileRead(ref resetPending)==0&&continuity.TooSoon(now))return;bool reset;int epoch;lock(publication){epoch=generation;reset=Interlocked.Exchange(ref resetPending,0)!=0;}
            bool continuous=continuity.Advance(now);
            if(reset||!continuous){ResetBaselines();lock(publication){if(epoch!=generation){Interlocked.Exchange(ref resetPending,1);return;}epoch=Interlocked.Increment(ref generation);}}
            var p=Preferences;bool details=DetailsOpen;
            var s=new Snapshot{Stamp=now,Generation=epoch,Status=reset||!continuous?"Warming up":"Live"};
            long idle,kernel,user;
            if(Native.GetSystemTimes(out idle,out kernel,out user)){
                if(!wideCpu&&previousKernel!=0)s.Cpu=ReadingValidity.Cpu(previousIdle,previousKernel,previousUser,idle,kernel,user);
                previousIdle=idle;previousKernel=kernel;previousUser=user;
            }else previousKernel=0;
            var mem=new Native.Memory();mem.Length=(uint)System.Runtime.InteropServices.Marshal.SizeOf(mem);
            if(Native.GlobalMemoryStatusEx(ref mem)&&mem.TotalPhysical>0&&mem.AvailablePhysical<=mem.TotalPhysical){s.RamTotal=mem.TotalPhysical;s.RamUsed=mem.TotalPhysical-mem.AvailablePhysical;s.Ram=100*s.RamUsed/s.RamTotal;}
            bool disk=details||p.Metrics.Contains("disk")||p.Metrics.Contains("read")||p.Metrics.Contains("write"),page=details||p.Metrics.Contains("page");
            cpuCounters.Sample(wideCpu,now);if(wideCpu&&cpuCounters.Ready)s.Cpu=cpuCounters.Read("cpu");
            pageCounters.Sample(page,now);s.Page=pageCounters.Read("page");
            diskCounters.Sample(disk,now);if(diskCounters.Ready){s.Disk=Math.Max(0,Math.Min(100,100-diskCounters.Read("idle")));s.Read=diskCounters.Read("read");s.Write=diskCounters.Read("write");}
            ReadNetwork(s);
            if(details||p.Metrics.Contains("used")||p.Metrics.Contains("free")){
                try{var drive=new DriveInfo(p.Drive);if(drive.IsReady&&drive.DriveType==DriveType.Fixed){long free=drive.TotalFreeSpace,total=drive.TotalSize;if(total>0&&free>=0&&free<=total){s.StorageFree=free;s.StorageTotal=total;}}}catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
            }
            if(details||p.Metrics.Contains("gpu")){
                if(gpu==null){gpu=new Counters();gpu.Add("gpu",@"\GPU Engine(*)\Utilization Percentage");nextGpuRetry=now+30000;}
                gpu.Collect();s.Gpu=gpu.Gpu();
                if(!double.IsNaN(s.Gpu))nextGpuRetry=now+30000;else if(now>=nextGpuRetry){gpu.Dispose();gpu=null;}
            }else if(gpu!=null){gpu.Dispose();gpu=null;}
            if(details){if(gpuMemory==null){gpuMemory=new Counters();gpuMemory.Add("memory",@"\GPU Adapter Memory(*)\Dedicated Usage");}gpuMemory.Collect();}
            else if(gpuMemory!=null){gpuMemory.Dispose();gpuMemory=null;}
            ReadGpuDetails(s,now,epoch,details||p.Metrics.Contains("gputemp"),details,details||p.Metrics.Contains("cputemp"));
            lock(publication)if(!disposed&&!paused&&epoch==generation){
                if(Native.Now-now>2500){Latest=new Snapshot{Stamp=now,Status="Delayed",Generation=epoch};Interlocked.Exchange(ref resetPending,1);}
                else Latest=s;
            }
        }catch(Exception ex){if(!disposed){if(Native.Now>=nextErrorLog){Config.Log(ex);nextErrorLog=Native.Now+60000;}lock(publication){Latest=new Snapshot{Status="Unavailable",Generation=generation};Interlocked.Exchange(ref resetPending,1);}}}
        finally{if(disposed)ResetBaselines();Monitor.Exit(gate);}
    }
    void ReadNetwork(Snapshot s){
        try{
            if(Interlocked.Exchange(ref networkResetPending,0)!=0){cachedAdapter=null;adapterStamp=0;}
            uint best;bool v6=false;NetworkInterface selected=null;long stamp=Native.Now;
            bool found=Native.GetBestInterface(BitConverter.ToUInt32(IPAddress.Parse("1.1.1.1").GetAddressBytes(),0),out best)==0;
            if(!found){byte[] bytes=new byte[26];Array.Copy(IPAddress.Parse("2606:4700:4700::1111").GetAddressBytes(),0,bytes,6,16);var dest=new Native.Sockaddr{Family=23,Data=bytes};found=Native.GetBestInterfaceEx(ref dest,out best)==0;v6=true;}
            if(found){
                if(cachedAdapter!=null&&cachedIndex==best&&cachedV6==v6&&stamp-adapterStamp<15000)selected=cachedAdapter;
                else foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
                    if(nic.OperationalStatus!=OperationalStatus.Up||nic.NetworkInterfaceType==NetworkInterfaceType.Loopback||!nic.Supports(v6?NetworkInterfaceComponent.IPv6:NetworkInterfaceComponent.IPv4))continue;
                    try{var ip=nic.GetIPProperties();int index=v6?(ip.GetIPv6Properties()==null?-1:ip.GetIPv6Properties().Index):(ip.GetIPv4Properties()==null?-1:ip.GetIPv4Properties().Index);if(index==best){selected=nic;break;}}catch(NetworkInformationException){}
                }
            }
            if(selected==null){s.Adapter="No active internet route";s.NetworkState=NetworkReadingState.Offline;previousAdapter="";cachedAdapter=null;netTime=0;return;}
            if(selected!=cachedAdapter){cachedAdapter=selected;cachedIndex=best;cachedV6=v6;adapterStamp=stamp;}
            var stats=selected.GetIPStatistics();long now=Stopwatch.GetTimestamp();s.Adapter=selected.Name;
            if(previousAdapter==selected.Id&&netTime!=0){double seconds=(now-netTime)/(double)Stopwatch.Frequency;s.Down=ReadingValidity.Rate(previousReceived,stats.BytesReceived,seconds);s.Up=ReadingValidity.Rate(previousSent,stats.BytesSent,seconds);}
            s.NetworkState=ReadingValidity.Finite(s.Up)&&ReadingValidity.Finite(s.Down)?NetworkReadingState.Live:NetworkReadingState.WarmingUp;
            previousAdapter=selected.Id;previousReceived=stats.BytesReceived;previousSent=stats.BytesSent;netTime=now;
        }catch(NetworkInformationException){s.Adapter="Network counters unavailable";s.NetworkState=NetworkReadingState.Unavailable;previousAdapter="";cachedAdapter=null;netTime=0;}
    }
    // Driver and WMI calls can stall, so they run on at most one worker each and
    // the tick only picks up finished, recent results of its own generation.
    void ReadGpuDetails(Snapshot s,long now,int epoch,bool wanted,bool details,bool cpu){
        if(wanted&&now>=nextGpuRead&&Interlocked.CompareExchange(ref gpuBusy,1,0)==0){nextGpuRead=now+1900;gpuProbeUsed=true;ThreadPool.QueueUserWorkItem(ReadGpus,epoch);}
        else if(!wanted&&gpuProbeUsed&&Interlocked.CompareExchange(ref gpuBusy,1,0)==0){gpuProbeUsed=false;gpuState=null;nextGpuRead=0;ThreadPool.QueueUserWorkItem(ReleaseGpus);}
        var state=gpuState;var gpus=wanted&&state!=null&&state.Generation==epoch&&now-state.Stamp<=6000?state.Gpus:new GpuReading[0];
        bool missing=gpus.Any(x=>double.IsNaN(x.Temperature));var reading=sensorReading;bool provider=reading!=null&&reading.Values.Length>0;
        // The app's own service comes first, then any hardware monitor that is running.
        if(cpu){var own=CpuBoard.Read(CpuBoard.Shared,now);if(!double.IsNaN(own.Celsius)){s.CpuTemp=own.Celsius;s.CpuSource=own.Detail;cpu=false;}}
        // A running monitor is read often. Without one, look for it now and then.
        if((details||missing||cpu)&&(lastSensor==0||now-lastSensor>=(provider?3000:details?10000:30000))&&Interlocked.CompareExchange(ref sensorBusy,1,0)==0){lastSensor=now;ThreadPool.QueueUserWorkItem(ReadSensors,epoch);}
        bool current=reading!=null&&reading.Generation==epoch&&now-reading.Stamp<=(provider?12000:45000);
        if(cpu&&current){var hot=CpuTemperature.Select(reading.Values);if(hot!=null){s.CpuTemp=hot.Value;s.CpuSource=hot.Name;}}
        if(details){s.Temperature="Checking sensors…";if(current)s.Temperature=reading.Text+(reading.Text.StartsWith("Unavailable")?"":" · "+Math.Max(0,(now-reading.Stamp)/1000)+"s ago");}
        if(missing&&current)gpus=SensorProvider.FillMissing(gpus,reading.Values);
        if(gpuMemory!=null){var used=gpuMemory.ReadAll("memory");gpus=gpus.Select(x=>x.WithMemory(used)).ToArray();}
        s.Gpus=gpus;var primary=GpuReading.Primary(gpus);if(primary!=null)s.GpuTemp=primary.Temperature;
    }
    void ReadGpus(object state){
        int epoch=(int)state;long started=Native.Now;
        try{var gpus=gpuProbe.Read();if(!disposed&&!paused&&epoch==generation)gpuState=new GpuState{Stamp=started,Generation=epoch,Gpus=gpus};}
        catch(Exception ex){nextGpuRead=Native.Now+60000;if(!disposed)Config.Log(ex);}
        finally{if(disposed)gpuProbe.Dispose();Interlocked.Exchange(ref gpuBusy,0);}
    }
    void ReleaseGpus(object state){try{gpuProbe.Dispose();}finally{Interlocked.Exchange(ref gpuBusy,0);}}
    void ReadSensors(object state){
        int epoch=(int)state;long started=Native.Now;string text="Unavailable — no hardware monitor";var values=new List<SensorValue>();
        try{
            values=MonitorServer.Read();if(CpuTemperature.Select(values)==null)values.AddRange(CoreTemp.Read());
            // Older versions of both monitors answer through WMI instead.
            if(values.Count==0)foreach(string ns in new[]{@"root\LibreHardwareMonitor",@"root\OpenHardwareMonitor"}){
                try{
                    var options=new EnumerationOptions{Timeout=TimeSpan.FromSeconds(2),ReturnImmediately=true};
                    using(var search=new ManagementObjectSearcher(ns,"SELECT Name, Identifier, Value FROM Sensor WHERE SensorType = 'Temperature'",options))using(var found=search.Get())
                        foreach(ManagementObject sensor in found)using(sensor){object raw=sensor["Value"];if(raw!=null)values.Add(new SensorValue{Name=Convert.ToString(sensor["Name"]),Identifier=Convert.ToString(sensor["Identifier"]),Value=Convert.ToDouble(raw)});}
                }catch(ManagementException){}catch(UnauthorizedAccessException){}catch(System.Runtime.InteropServices.COMException){}
                if(values.Count>0)break;
            }
            var hottest=SensorProvider.Hottest(values);if(hottest!=null)text=hottest.Name+"  "+Catalog.Temperature(hottest.Value);
            if(!disposed&&!paused&&epoch==generation)sensorReading=new SensorReading{Stamp=started,Generation=epoch,Text=text,Values=values.ToArray()};
        }catch(Exception ex){if(!disposed)Config.Log(ex);}finally{Interlocked.Exchange(ref sensorBusy,0);}
    }
    public void Dispose(){disposed=true;if(timer!=null)timer.Dispose();if(Monitor.TryEnter(gate,250)){try{ResetBaselines();}finally{Monitor.Exit(gate);}}}
}
}
