using System;
using System.Diagnostics;
using System.IO;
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
    public double Cpu=double.NaN,Ram=double.NaN,Page=double.NaN,Disk=double.NaN,Read=double.NaN,Write=double.NaN,Up=double.NaN,Down=double.NaN,Gpu=double.NaN;
    public double RamUsed=double.NaN,RamTotal=double.NaN,StorageFree=double.NaN,StorageTotal=double.NaN;
    public string Adapter="Detecting connection…",Temperature="Unavailable — no sensor provider";
    public NetworkReadingState NetworkState=NetworkReadingState.WarmingUp;
}
internal sealed class SensorReading {internal long Stamp;internal int Generation;internal string Text;}
internal sealed class Sampler : IDisposable {
    readonly object gate=new object();
    readonly object publication=new object();
    readonly SampleWindow continuity=new SampleWindow();
    readonly bool wideCpu=Native.GetActiveProcessorCount(0xffff)>64;
    Counters core,gpu;
    System.Threading.Timer timer;
    volatile bool disposed,paused;
    internal volatile bool DetailsOpen;
    internal volatile Preferences Preferences;
    internal volatile Snapshot Latest=new Snapshot();
    long previousIdle,previousKernel,previousUser,previousReceived,previousSent,netTime,adapterStamp,nextCoreRetry,nextGpuRetry,nextSensor,nextErrorLog;
    string previousAdapter="",coreKey="";
    NetworkInterface cachedAdapter;
    uint cachedIndex;
    bool cachedV6;
    int generation,resetPending=1,networkResetPending,sensorBusy;
    volatile SensorReading sensorReading;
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
        sensorReading=null;nextSensor=nextGpuRetry=0;coreKey="";nextCoreRetry=0;
        if(core!=null){core.Dispose();core=null;}if(gpu!=null){gpu.Dispose();gpu=null;}
    }
    void ConfigureCounters(string key,long now){
        if(key==coreKey&&(core==null||now<nextCoreRetry))return;
        if(core!=null){core.Dispose();core=null;}coreKey=key;nextCoreRetry=now+30000;
        if(key.Length==0)return;
        core=new Counters();
        if(key.Contains("c"))core.Add("cpu",@"\Processor Information(_Total)\% Processor Time");
        if(key.Contains("p"))core.Add("page",@"\Paging File(_Total)\% Usage");
        if(key.Contains("d")){core.Add("idle",@"\PhysicalDisk(_Total)\% Idle Time");core.Add("read",@"\PhysicalDisk(_Total)\Disk Read Bytes/sec");core.Add("write",@"\PhysicalDisk(_Total)\Disk Write Bytes/sec");}
    }
    void Tick(object state){
        if(disposed||paused||!Monitor.TryEnter(gate))return;
        try{
            if(disposed||paused)return;
            long now=Native.Now;bool reset;int epoch;lock(publication){epoch=generation;reset=Interlocked.Exchange(ref resetPending,0)!=0;}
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
            string key=(wideCpu?"c":"")+(page?"p":"")+(disk?"d":"");ConfigureCounters(key,now);
            if(core!=null){
                bool collected=core.Collect();s.Page=core.Read("page");
                if(core.Ready){s.Disk=Math.Max(0,Math.Min(100,100-core.Read("idle")));s.Read=core.Read("read");s.Write=core.Read("write");if(wideCpu)s.Cpu=core.Read("cpu");}
                int wanted=(wideCpu?1:0)+(page?1:0)+(disk?3:0);
                if(collected&&core.Count==wanted&&(!page||!double.IsNaN(s.Page))&&(!disk||(!double.IsNaN(s.Disk)&&!double.IsNaN(s.Read)&&!double.IsNaN(s.Write)))&&(!wideCpu||!double.IsNaN(s.Cpu)))nextCoreRetry=now+30000;
            }
            ReadNetwork(s);
            if(details||p.Metrics.Contains("used")||p.Metrics.Contains("free")){
                try{var drive=new DriveInfo(p.Drive);if(drive.IsReady&&drive.DriveType==DriveType.Fixed){long free=drive.TotalFreeSpace,total=drive.TotalSize;if(total>0&&free>=0&&free<=total){s.StorageFree=free;s.StorageTotal=total;}}}catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
            }
            if(details||p.Metrics.Contains("gpu")){
                if(gpu==null){gpu=new Counters();gpu.Add("gpu",@"\GPU Engine(*)\Utilization Percentage");nextGpuRetry=now+30000;}
                gpu.Collect();s.Gpu=gpu.Gpu();
                if(!double.IsNaN(s.Gpu))nextGpuRetry=now+30000;else if(now>=nextGpuRetry){gpu.Dispose();gpu=null;}
            }else if(gpu!=null){gpu.Dispose();gpu=null;}
            if(details){
                if(now>=nextSensor&&Interlocked.CompareExchange(ref sensorBusy,1,0)==0){nextSensor=now+15000;ThreadPool.QueueUserWorkItem(ReadSensors,epoch);}
                var reading=sensorReading;s.Temperature="Checking sensors…";if(reading!=null&&reading.Generation==epoch&&now>=reading.Stamp&&now-reading.Stamp<=30000)s.Temperature=reading.Text+(reading.Text.StartsWith("Unavailable")?"":" · "+((now-reading.Stamp)/1000)+"s ago");
            }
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
    void ReadSensors(object state){
        int epoch=(int)state;long started=Native.Now;string text="Unavailable — no sensor provider";
        try{
            foreach(string ns in new[]{@"root\LibreHardwareMonitor",@"root\OpenHardwareMonitor"}){
                try{
                    var options=new EnumerationOptions{Timeout=TimeSpan.FromSeconds(2),ReturnImmediately=true};
                    using(var search=new ManagementObjectSearcher(ns,"SELECT Name, Value FROM Sensor WHERE SensorType = 'Temperature'",options))using(var found=search.Get()){
                        string best="";double max=double.MinValue;
                        foreach(ManagementObject sensor in found)using(sensor){double value=Convert.ToDouble(sensor["Value"]);if(!double.IsNaN(value)&&!double.IsInfinity(value)&&value>=-273.15&&value<=1000&&value>max){max=value;best=Convert.ToString(sensor["Name"]);}}
                        if(max>double.MinValue){text=best+"  "+max.ToString("0")+" °C";break;}
                    }
                }catch(ManagementException){}catch(UnauthorizedAccessException){}catch(System.Runtime.InteropServices.COMException){}
            }
            if(!disposed&&!paused&&epoch==generation)sensorReading=new SensorReading{Stamp=started,Generation=epoch,Text=text};
        }catch(Exception ex){if(!disposed)Config.Log(ex);}finally{Interlocked.Exchange(ref sensorBusy,0);}
    }
    public void Dispose(){disposed=true;if(timer!=null)timer.Dispose();if(Monitor.TryEnter(gate,250)){try{ResetBaselines();}finally{Monitor.Exit(gate);}}}
}
}
