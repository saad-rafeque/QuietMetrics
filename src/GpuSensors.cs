using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace QuietMetrics {
// One physical adapter as Windows enumerates it. Published copies are immutable
// by convention. NaN means the driver did not report the value.
internal sealed class GpuReading {
    internal string Name="GPU",Luid="",Source="";
    internal uint Vendor,Bus,Device;
    internal bool Located;
    // Position by PCI location, from 1. Zero when there is only one GPU.
    internal int Number;
    internal string Label {get{return Number==0?"":"GPU "+Number+" · ";}}
    internal double Temperature=double.NaN,FanRpm=double.NaN,PowerPercent=double.NaN,MemoryUsed=double.NaN,MemoryTotal=double.NaN;
    internal GpuReading Copy(){return (GpuReading)MemberwiseClone();}
    // The strip shows the hottest adapter. Without any temperature, details
    // describe the adapter with the most dedicated memory.
    internal static GpuReading Primary(IEnumerable<GpuReading> gpus){
        return gpus.OrderByDescending(x=>double.IsNaN(x.Temperature)?double.MinValue:x.Temperature).ThenByDescending(x=>double.IsNaN(x.MemoryTotal)?0:x.MemoryTotal).FirstOrDefault();
    }
    // Identical cards share a name, so several GPUs are numbered in slot order.
    internal static GpuReading[] Arrange(IEnumerable<GpuReading> gpus){
        var sorted=gpus.OrderBy(x=>x.Bus).ThenBy(x=>x.Device).ToArray();if(sorted.Length>1)for(int i=0;i<sorted.Length;i++)sorted[i].Number=i+1;return sorted;
    }
    // Counter names end in "_phys_N". Linked cards mirror their memory, so use
    // the fullest card instead of a sum that could exceed one card's capacity.
    internal GpuReading WithMemory(IEnumerable<KeyValuePair<string,double>> counters){
        var mine=counters.Where(x=>x.Key.StartsWith(Luid+"_",StringComparison.OrdinalIgnoreCase)).Select(x=>x.Value).ToArray();
        if(mine.Length==0)return this;var copy=Copy();copy.MemoryUsed=mine.Max();return copy;
    }
    internal string Describe(){
        var parts=new List<string>{Catalog.Temperature(Temperature)};
        if(!double.IsNaN(FanRpm))parts.Add(FanRpm.ToString("0")+" rpm");
        if(!double.IsNaN(PowerPercent))parts.Add(PowerPercent.ToString("0")+"% power");
        return string.Join(" · ",parts);
    }
}
internal sealed class SensorValue {internal string Name="",Identifier="";internal double Value;}

internal static class GpuVendor {
    internal const uint Nvidia=0x10DE,Amd=0x1002,Intel=0x8086;
    internal static uint Identify(uint id,string name){
        if(id==0x1022)return Amd;if(id!=0)return id;
        name=name??"";if(Has(name,"NVIDIA")||Has(name,"GeForce")||Has(name,"Quadro"))return Nvidia;if(Has(name,"AMD")||Has(name,"Radeon")||Has(name,"FirePro"))return Amd;return Has(name,"Intel")?Intel:0;
    }
    internal static bool Has(string text,string part){return text.IndexOf(part,StringComparison.OrdinalIgnoreCase)>=0;}
}

// Readings from an already-running LibreHardwareMonitor/OpenHardwareMonitor.
internal static class SensorProvider {
    // Providers publish limits and distances as "Temperature" sensors too.
    // "Core #1 Distance to TjMax" rises as the CPU cools, so it is not a reading.
    static readonly string[] NotReadings={"Distance","Limit","Warning","Critical","Threshold","Resolution","TjMax"};
    internal static bool IsReading(SensorValue s){return !double.IsNaN(ReadingValidity.Celsius(s.Value))&&!NotReadings.Any(x=>GpuVendor.Has(s.Name,x));}
    internal static SensorValue Hottest(IEnumerable<SensorValue> sensors){return sensors.Where(IsReading).OrderByDescending(x=>x.Value).FirstOrDefault();}
    // Only a single adapter of a vendor can be matched without guessing.
    internal static double GpuCore(IEnumerable<SensorValue> sensors,uint vendor){
        string[] prefixes=vendor==GpuVendor.Nvidia?new[]{"/gpu-nvidia/","/nvidiagpu/"}:vendor==GpuVendor.Amd?new[]{"/gpu-amd/","/atigpu/"}:vendor==GpuVendor.Intel?new[]{"/gpu-intel"}:new string[0];
        var found=sensors.Where(x=>IsReading(x)&&string.Equals(x.Name,"GPU Core",StringComparison.OrdinalIgnoreCase)&&prefixes.Any(p=>x.Identifier.StartsWith(p,StringComparison.OrdinalIgnoreCase))).ToArray();
        return found.Length==1?found[0].Value:double.NaN;
    }
    internal static GpuReading[] FillMissing(GpuReading[] gpus,SensorValue[] sensors){
        return gpus.Select(gpu=>{
            if(!double.IsNaN(gpu.Temperature)||gpus.Count(x=>x.Vendor==gpu.Vendor)!=1)return gpu;
            double value=GpuCore(sensors,gpu.Vendor);if(double.IsNaN(value))return gpu;
            var copy=gpu.Copy();copy.Temperature=value;copy.Source="hardware monitor";return copy;
        }).ToArray();
    }
}

// Reads every hardware GPU. Windows' own adapter performance data (the source
// behind Task Manager's GPU temperature) comes first for all vendors. Vendor
// libraries that ship with the display driver are used only for an adapter that
// Windows has never reported, because polling them can keep a laptop GPU awake.
// Not thread safe: Sampler runs at most one call at a time.
internal sealed class GpuProbe : IDisposable {
    readonly HashSet<string> reportedByWindows=new HashSet<string>();
    readonly VendorLibrary nvidia=new NvidiaLibrary(),amd=new AmdLibrary();
    internal GpuReading[] Read(){
        var gpus=GpuReading.Arrange(KernelGpu.Read());
        foreach(var gpu in gpus)if(!double.IsNaN(gpu.Temperature))reportedByWindows.Add(gpu.Luid);
        Fill(gpus,GpuVendor.Nvidia,nvidia);Fill(gpus,GpuVendor.Amd,amd);return gpus;
    }
    void Fill(GpuReading[] gpus,uint vendor,VendorLibrary library){
        var all=gpus.Where(x=>x.Vendor==vendor).ToArray();var missing=all.Where(x=>double.IsNaN(x.Temperature)&&!reportedByWindows.Contains(x.Luid)).ToArray();
        if(missing.Length==0){library.Dispose();return;}
        var found=library.Read();
        foreach(var gpu in missing){double value=Match(gpu,all.Length,found);if(!double.IsNaN(value)){gpu.Temperature=value;gpu.Source=library.Name;}}
    }
    // PCI location identifies the adapter. Position in either list does not.
    internal static double Match(GpuReading gpu,int adapters,IList<VendorTemperature> found){
        if(gpu.Located)foreach(var item in found)if(item.Bus==gpu.Bus&&item.Device==gpu.Device)return item.Value;
        return !gpu.Located&&adapters==1&&found.Count==1?found[0].Value:double.NaN;
    }
    public void Dispose(){nvidia.Dispose();amd.Dispose();}
}
internal struct VendorTemperature {internal uint Bus,Device;internal double Value;}

internal static class KernelGpu {
    [StructLayout(LayoutKind.Sequential)] internal struct AdapterInfo {public uint Handle,LuidLow;public int LuidHigh;public uint Sources;public int PrecisePresent;}
    [StructLayout(LayoutKind.Sequential)] internal struct EnumAdapters {public uint Count;public IntPtr Adapters;}
    [StructLayout(LayoutKind.Sequential)] internal struct Query {public uint Handle;public int Type;public IntPtr Data;public uint Size;}
    [StructLayout(LayoutKind.Sequential)] internal struct Performance {public uint Index;public ulong MemoryFrequency,MaxMemoryFrequency,MaxMemoryFrequencyOC,MemoryBandwidth,PcieBandwidth;public uint FanRpm,Power,Temperature;public byte PowerStateOverride;}
    [DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref EnumAdapters request);
    [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref Query request);
    [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint adapter);
    const int SegmentSize=3,Address=6,RegistryInfo=8,AdapterType=15,PhysicalCount=30,DeviceIds=31,PerformanceData=62;
    internal const int RegistryInfoSize=4*260*2,DeviceIdsSize=28;

    internal static GpuReading[] Read(){
        var result=new List<GpuReading>();
        try{
            var request=new EnumAdapters();if(D3DKMTEnumAdapters2(ref request)!=0||request.Count==0||request.Count>256)return result.ToArray();
            int stride=Marshal.SizeOf(typeof(AdapterInfo));request.Adapters=Marshal.AllocHGlobal(stride*(int)request.Count);
            try{
                if(D3DKMTEnumAdapters2(ref request)!=0)return result.ToArray();
                for(int i=0;i<request.Count;i++){
                    var info=(AdapterInfo)Marshal.PtrToStructure(IntPtr.Add(request.Adapters,i*stride),typeof(AdapterInfo));
                    try{var gpu=Describe(info);if(gpu!=null)result.Add(gpu);}finally{uint handle=info.Handle;D3DKMTCloseAdapter(ref handle);}
                }
            }finally{Marshal.FreeHGlobal(request.Adapters);}
        }catch(EntryPointNotFoundException){}catch(DllNotFoundException){}
        return result.ToArray();
    }
    static GpuReading Describe(AdapterInfo info){
        var type=Fetch(info.Handle,AdapterType,4,0);if(type==null||!IsHardwareGpu(BitConverter.ToUInt32(type,0)))return null;
        var gpu=new GpuReading{Luid=LuidKey(info.LuidHigh,info.LuidLow)};
        var text=Fetch(info.Handle,RegistryInfo,RegistryInfoSize,0);if(text!=null){string name=Encoding.Unicode.GetString(text,0,520);int end=name.IndexOf('\0');if(end>=0)name=name.Substring(0,end);if(name.Trim().Length>0)gpu.Name=name.Trim();}
        var ids=Fetch(info.Handle,DeviceIds,DeviceIdsSize,0);gpu.Vendor=GpuVendor.Identify(ids==null?0:BitConverter.ToUInt32(ids,4),gpu.Name);
        var address=Fetch(info.Handle,Address,12,0);if(address!=null){gpu.Bus=BitConverter.ToUInt32(address,0);gpu.Device=BitConverter.ToUInt32(address,4);gpu.Located=gpu.Bus!=uint.MaxValue;}
        var segment=Fetch(info.Handle,SegmentSize,24,0);if(segment!=null){ulong dedicated=BitConverter.ToUInt64(segment,0);if(dedicated>0)gpu.MemoryTotal=dedicated;}
        var countData=Fetch(info.Handle,PhysicalCount,4,0);uint count=countData==null?1:Math.Max(1,Math.Min(8,BitConverter.ToUInt32(countData,0)));
        for(uint index=0;index<count;index++)Apply(gpu,Fetch(info.Handle,PerformanceData,Marshal.SizeOf(typeof(Performance)),index));
        return gpu;
    }
    // Bits: 0 render, 2 software, 6 indirect display, 11 compute only.
    internal static bool IsHardwareGpu(uint type){return (type&1)!=0&&(type&(4|64|2048))==0;}
    internal static string LuidKey(int high,uint low){return "luid_0x"+high.ToString("X8")+"_0x"+low.ToString("X8");}
    // Temperature and power arrive in tenths. Drivers leave unsupported values at
    // zero, so zero means "not reported". Linked adapters report the hottest one.
    internal static void Apply(GpuReading gpu,byte[] data){
        if(data==null)return;Performance value;var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
        try{value=(Performance)Marshal.PtrToStructure(pin.AddrOfPinnedObject(),typeof(Performance));}finally{pin.Free();}
        double celsius=ReadingValidity.Celsius(value.Temperature/10d);
        if(!double.IsNaN(celsius)&&(double.IsNaN(gpu.Temperature)||celsius>gpu.Temperature)){gpu.Temperature=celsius;gpu.Source="Windows";}
        if(value.FanRpm>0&&value.FanRpm<50000&&(double.IsNaN(gpu.FanRpm)||value.FanRpm>gpu.FanRpm))gpu.FanRpm=value.FanRpm;
        if(value.Power>0&&value.Power<=3000&&(double.IsNaN(gpu.PowerPercent)||value.Power/10d>gpu.PowerPercent))gpu.PowerPercent=value.Power/10d;
    }
    static byte[] Fetch(uint adapter,int type,int size,uint index){
        IntPtr buffer=Marshal.AllocHGlobal(size);
        try{
            var data=new byte[size];if(type==DeviceIds||type==PerformanceData)BitConverter.GetBytes(index).CopyTo(data,0);Marshal.Copy(data,0,buffer,size);
            var query=new Query{Handle=adapter,Type=type,Data=buffer,Size=(uint)size};if(D3DKMTQueryAdapterInfo(ref query)!=0)return null;
            Marshal.Copy(buffer,data,0,size);return data;
        }finally{Marshal.FreeHGlobal(buffer);}
    }
}

// A driver library that is opened on demand and dropped after any failure, for
// example a driver update. A missing library is not retried on every read.
internal abstract class VendorLibrary : IDisposable {
    static readonly VendorTemperature[] None=new VendorTemperature[0];
    bool open;long nextAttempt;
    internal readonly string Name;
    protected VendorLibrary(string name){Name=name;}
    protected abstract bool Open();
    protected abstract void Close();
    protected abstract List<VendorTemperature> Collect();
    internal IList<VendorTemperature> Read(){
        if(!open&&Native.Now<nextAttempt)return None;
        try{
            if(!open&&!(open=Open())){Fail();return None;}
            var result=Collect();if(result==null){Fail();return None;}return result;
        }catch(DllNotFoundException){Fail();}catch(EntryPointNotFoundException){Fail();}catch(BadImageFormatException){Fail();}
        return None;
    }
    void Fail(){nextAttempt=Native.Now+60000;Dispose();}
    public void Dispose(){if(!open)return;open=false;try{Close();}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}}
}

// nvml.dll is installed in the system directory with NVIDIA's display driver.
internal sealed class NvidiaLibrary : VendorLibrary {
    [StructLayout(LayoutKind.Sequential)] internal struct Pci {[MarshalAs(UnmanagedType.ByValArray,SizeConst=16)]public byte[] Legacy;public uint Domain,Bus,Device,DeviceId,SubsystemId;[MarshalAs(UnmanagedType.ByValArray,SizeConst=32)]public byte[] BusId;}
    [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlInit_v2();
    [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlShutdown();
    [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetCount_v2(out uint count);
    [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out IntPtr device);
    [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetPciInfo_v3(IntPtr device,out Pci pci);
    [DllImport("nvml.dll",CallingConvention=CallingConvention.Cdecl)] static extern int nvmlDeviceGetTemperature(IntPtr device,int sensor,out uint celsius);
    internal NvidiaLibrary():base("NVIDIA driver"){}
    protected override bool Open(){return nvmlInit_v2()==0;}
    protected override void Close(){nvmlShutdown();}
    protected override List<VendorTemperature> Collect(){
        uint count;if(nvmlDeviceGetCount_v2(out count)!=0)return null;var result=new List<VendorTemperature>();
        for(uint i=0;i<count;i++){
            IntPtr device;Pci pci;uint celsius;if(nvmlDeviceGetHandleByIndex_v2(i,out device)!=0||nvmlDeviceGetPciInfo_v3(device,out pci)!=0||nvmlDeviceGetTemperature(device,0,out celsius)!=0)continue;
            double value=ReadingValidity.Celsius(celsius);if(!double.IsNaN(value))result.Add(new VendorTemperature{Bus=pci.Bus,Device=pci.Device,Value=value});
        }
        return result;
    }
}

// atiadlxx.dll is installed in the system directory with AMD's display driver.
internal sealed class AmdLibrary : VendorLibrary {
    internal const int AdapterInfoSize=1572,PmLogSize=4+256*8;
    const int BusOffset=264,DeviceOffset=268,EdgeSensor=8,GfxSensor=28;
    [StructLayout(LayoutKind.Sequential)] internal struct Overdrive5Temperature {public int Size,Millidegrees;}
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr Allocate(int size);
    static readonly Allocate Allocator=size=>Marshal.AllocHGlobal(size);
    [DllImport("atiadlxx.dll",CallingConvention=CallingConvention.Cdecl)] static extern int ADL2_Main_Control_Create(Allocate allocator,int connectedOnly,out IntPtr context);
    [DllImport("atiadlxx.dll",CallingConvention=CallingConvention.Cdecl)] static extern int ADL2_Main_Control_Destroy(IntPtr context);
    [DllImport("atiadlxx.dll",CallingConvention=CallingConvention.Cdecl)] static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context,out int count);
    [DllImport("atiadlxx.dll",CallingConvention=CallingConvention.Cdecl)] static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr context,IntPtr info,int size);
    [DllImport("atiadlxx.dll",CallingConvention=CallingConvention.Cdecl)] static extern int ADL2_Overdrive_Caps(IntPtr context,int adapter,out int supported,out int enabled,out int version);
    [DllImport("atiadlxx.dll",CallingConvention=CallingConvention.Cdecl)] static extern int ADL2_New_QueryPMLogData_Get(IntPtr context,int adapter,IntPtr data);
    [DllImport("atiadlxx.dll",CallingConvention=CallingConvention.Cdecl)] static extern int ADL2_OverdriveN_Temperature_Get(IntPtr context,int adapter,int type,out int millidegrees);
    [DllImport("atiadlxx.dll",CallingConvention=CallingConvention.Cdecl)] static extern int ADL2_Overdrive5_Temperature_Get(IntPtr context,int adapter,int controller,ref Overdrive5Temperature value);
    IntPtr context;
    internal AmdLibrary():base("AMD driver"){}
    protected override bool Open(){return ADL2_Main_Control_Create(Allocator,1,out context)==0;}
    protected override void Close(){ADL2_Main_Control_Destroy(context);context=IntPtr.Zero;}
    protected override List<VendorTemperature> Collect(){
        int count;if(ADL2_Adapter_NumberOfAdapters_Get(context,out count)!=0||count<0||count>512)return null;
        var result=new List<VendorTemperature>();if(count==0)return result;
        IntPtr buffer=Marshal.AllocHGlobal(count*AdapterInfoSize);
        try{
            Marshal.Copy(new byte[count*AdapterInfoSize],0,buffer,count*AdapterInfoSize);
            if(ADL2_Adapter_AdapterInfo_Get(context,buffer,count*AdapterInfoSize)!=0)return null;
            // One GPU appears once per display output; read each location once.
            for(int i=0;i<count;i++){
                int start=i*AdapterInfoSize,adapter=Marshal.ReadInt32(buffer,start+4);uint bus=(uint)Marshal.ReadInt32(buffer,start+BusOffset),device=(uint)Marshal.ReadInt32(buffer,start+DeviceOffset);
                if(result.Any(x=>x.Bus==bus&&x.Device==device))continue;
                double value=Temperature(adapter);if(!double.IsNaN(value))result.Add(new VendorTemperature{Bus=bus,Device=device,Value=value});
            }
            return result;
        }finally{Marshal.FreeHGlobal(buffer);}
    }
    // Each Radeon generation answers through a different Overdrive interface.
    double Temperature(int adapter){
        int supported,enabled,version;if(ADL2_Overdrive_Caps(context,adapter,out supported,out enabled,out version)!=0)version=0;
        double value=double.NaN;
        if(version>=8)value=Try(()=>PmLog(adapter));
        if(double.IsNaN(value)&&version>=7)value=Try(()=>{int raw;return ADL2_OverdriveN_Temperature_Get(context,adapter,1,out raw)==0?raw/1000d:double.NaN;});
        if(double.IsNaN(value))value=Try(()=>{var raw=new Overdrive5Temperature{Size=8};return ADL2_Overdrive5_Temperature_Get(context,adapter,0,ref raw)==0?raw.Millidegrees/1000d:double.NaN;});
        return value;
    }
    static double Try(Func<double> read){try{return ReadingValidity.Celsius(read());}catch(EntryPointNotFoundException){return double.NaN;}}
    double PmLog(int adapter){
        IntPtr buffer=Marshal.AllocHGlobal(PmLogSize);
        try{var data=new byte[PmLogSize];BitConverter.GetBytes(PmLogSize).CopyTo(data,0);Marshal.Copy(data,0,buffer,PmLogSize);if(ADL2_New_QueryPMLogData_Get(context,adapter,buffer)!=0)return double.NaN;Marshal.Copy(buffer,data,0,PmLogSize);return ParsePmLog(data);}
        finally{Marshal.FreeHGlobal(buffer);}
    }
    internal static double ParsePmLog(byte[] data){
        foreach(int sensor in new[]{EdgeSensor,GfxSensor})if(BitConverter.ToInt32(data,4+sensor*8)!=0){double value=ReadingValidity.Celsius(BitConverter.ToInt32(data,8+sensor*8));if(!double.IsNaN(value))return value;}
        return double.NaN;
    }
}
}
