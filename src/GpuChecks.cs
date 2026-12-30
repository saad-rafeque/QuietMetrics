using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
namespace QuietMetrics {
internal static class GpuChecks {
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    static byte[] Performance(uint fan,uint power,uint temperature){
        var data=new byte[Marshal.SizeOf(typeof(KernelGpu.Performance))];BitConverter.GetBytes(fan).CopyTo(data,48);BitConverter.GetBytes(power).CopyTo(data,52);BitConverter.GetBytes(temperature).CopyTo(data,56);return data;
    }
    internal static IEnumerable<string> Run(){
        // Sizes come from the published Windows, NVIDIA and AMD headers.
        Require(Marshal.SizeOf(typeof(KernelGpu.AdapterInfo))==20&&Marshal.SizeOf(typeof(KernelGpu.Performance))==64,"Windows adapter structures");
        Require(IntPtr.Size!=8||Marshal.SizeOf(typeof(KernelGpu.Query))==24&&Marshal.SizeOf(typeof(KernelGpu.EnumAdapters))==16,"Windows query structures");
        Require(Marshal.SizeOf(typeof(NvidiaLibrary.Pci))==68&&(int)Marshal.OffsetOf(typeof(NvidiaLibrary.Pci),"Bus")==20,"NVML PCI structure");
        Require(Marshal.SizeOf(typeof(AmdLibrary.Overdrive5Temperature))==8,"ADL temperature structure");
        yield return "PASS: native GPU structure sizes match the vendor headers";

        var gpu=new GpuReading();KernelGpu.Apply(gpu,Performance(1240,352,543));
        Require(gpu.Temperature==54.3&&gpu.FanRpm==1240&&gpu.PowerPercent==35.2,"Tenths must convert to degrees and percent");
        KernelGpu.Apply(gpu,Performance(0,0,610));Require(gpu.Temperature==61&&gpu.FanRpm==1240,"Linked adapters must report the hottest GPU");
        var silent=new GpuReading();KernelGpu.Apply(silent,Performance(0,0,0));KernelGpu.Apply(silent,null);
        Require(double.IsNaN(silent.Temperature)&&double.IsNaN(silent.FanRpm)&&double.IsNaN(silent.PowerPercent),"An unsupported sensor must stay unavailable, not 0 °C");
        Require(double.IsNaN(ReadingValidity.Celsius(double.NaN))&&double.IsNaN(ReadingValidity.Celsius(255))&&double.IsNaN(ReadingValidity.Celsius(-1)),"Impossible temperatures must be rejected");
        Require(KernelGpu.IsHardwareGpu(3)&&!KernelGpu.IsHardwareGpu(7)&&!KernelGpu.IsHardwareGpu(2)&&!KernelGpu.IsHardwareGpu(65)&&!KernelGpu.IsHardwareGpu(2049),"Software, display-only, indirect and compute-only adapters are not GPUs");
        Require(KernelGpu.LuidKey(0,0xC8F5)=="luid_0x00000000_0x0000C8F5","Adapter key must match Windows counter names");
        yield return "PASS: Windows GPU temperature, fan and power units; unsupported and impossible values";

        var log=new byte[AmdLibrary.PmLogSize];BitConverter.GetBytes(1).CopyTo(log,4+8*8);BitConverter.GetBytes(47).CopyTo(log,8+8*8);
        Require(AmdLibrary.ParsePmLog(log)==47&&double.IsNaN(AmdLibrary.ParsePmLog(new byte[AmdLibrary.PmLogSize])),"AMD sensor log");
        var found=new[]{new VendorTemperature{Bus=1,Device=0,Value=40},new VendorTemperature{Bus=65,Device=0,Value=70}};
        Require(GpuProbe.Match(new GpuReading{Located=true,Bus=65},2,found)==70,"Two cards must match by PCI location");
        Require(double.IsNaN(GpuProbe.Match(new GpuReading{Located=true,Bus=9},2,found))&&double.IsNaN(GpuProbe.Match(new GpuReading(),2,found)),"An unmatched card must not borrow another card's temperature");
        Require(GpuVendor.Identify(0,"NVIDIA Quadro M4000")==GpuVendor.Nvidia&&GpuVendor.Identify(0x1022,"")==GpuVendor.Amd&&GpuVendor.Identify(0,"Radeon RX 580")==GpuVendor.Amd,"Vendor identification");
        yield return "PASS: NVIDIA/AMD adapter matching and AMD sensor log parsing";

        var twins=GpuReading.Arrange(new[]{new GpuReading{Name="NVIDIA Quadro M4000",Luid=KernelGpu.LuidKey(0,2),Bus=65,Located=true},new GpuReading{Name="NVIDIA Quadro M4000",Luid=KernelGpu.LuidKey(0,1),Bus=1,Located=true}});
        foreach(var twin in twins)twin.Temperature=GpuProbe.Match(twin,2,found);
        Require(twins[0].Number==1&&twins[0].Temperature==40&&twins[1].Number==2&&twins[1].Temperature==70&&GpuReading.Primary(twins).Number==2,"Identical cards must keep their own temperature, and the hottest is shown");
        var memory=new[]{new KeyValuePair<string,double>(twins[0].Luid+"_phys_0",100),new KeyValuePair<string,double>(twins[1].Luid+"_phys_0",300),new KeyValuePair<string,double>(twins[1].Luid+"_phys_1",290)};
        Require(twins[0].WithMemory(memory).MemoryUsed==100&&twins[1].WithMemory(memory).MemoryUsed==300,"Identical cards must keep their own memory, and linked memory is not summed");
        Require(GpuReading.Arrange(new[]{new GpuReading()})[0].Label=="","A single GPU needs no number");
        yield return "PASS: two identical GPUs keep separate temperature and memory; hottest and numbering";

        var sensors=new[]{new SensorValue{Name="CPU Core #1 Distance to TjMax",Identifier="/intelcpu/0/temperature/9",Value=68},new SensorValue{Name="CPU Package",Identifier="/intelcpu/0/temperature/1",Value=39},new SensorValue{Name="Critical Temperature",Identifier="/nvme/0/temperature/3",Value=85},new SensorValue{Name="GPU Core",Identifier="/gpu-nvidia/0/temperature/0",Value=36},new SensorValue{Name="GPU Hot Spot",Identifier="/gpu-nvidia/0/temperature/2",Value=0}};
        Require(SensorProvider.Hottest(sensors).Name=="CPU Package","A thermal margin or limit must not be shown as the hottest sensor");
        var filled=SensorProvider.FillMissing(new[]{new GpuReading{Vendor=GpuVendor.Nvidia},new GpuReading{Vendor=GpuVendor.Intel}},sensors);
        Require(filled[0].Temperature==36&&double.IsNaN(filled[1].Temperature),"Provider fallback must match the vendor");
        Require(double.IsNaN(SensorProvider.FillMissing(new[]{new GpuReading{Vendor=GpuVendor.Nvidia},new GpuReading{Vendor=GpuVendor.Nvidia}},sensors)[0].Temperature),"Two identical vendors cannot be told apart by the provider");
        Require(GpuReading.Primary(new[]{new GpuReading{Name="a",MemoryTotal=9},new GpuReading{Name="b",Temperature=50}}).Name=="b"&&GpuReading.Primary(new GpuReading[0])==null,"The hottest reporting GPU is primary");
        yield return "PASS: sensor provider limits ignored; provider fallback never guesses between GPUs";

        // Settings from 1.1.1 have no gputemp entry.
        var old=new Preferences();string[] order={"cpu","ram","up","down","page","gpu","disk","read","write","used","free"};
        old.Placements=order.Select((id,i)=>new MetricPlacement{Id=id,Row=i%2,Column=i/2}).ToList();old.Normalize();
        var added=old.Placements.First(x=>x.Id=="gputemp");Require(added.Column==2&&old.Placements.Take(4).Select((x,i)=>x.Row==i%2&&x.Column==i/2).All(x=>x),"Upgraded settings must place the new reading beside the visible ones");
        Require(CollisionGeometry.IsMaximizedNotFullscreen(true,0xCF0000,"Chrome_WidgetWin_1")&&!CollisionGeometry.IsMaximizedNotFullscreen(true,0x10000000,"Chrome_WidgetWin_1")&&!CollisionGeometry.IsMaximizedNotFullscreen(false,0xCF0000,"game"),"Maximized with an auto-hide taskbar is not fullscreen");
        yield return "PASS: upgrade from 1.1.1 settings; maximized windows are not fullscreen";

        using(var probe=new GpuProbe()){var live=probe.Read();yield return "PASS: live GPU probe completed. Hardware GPUs: "+(live.Length==0?"none":string.Join("; ",live.Select(x=>x.Label+x.Name+" "+x.Describe()+" ["+x.Source+"]")));}
    }
}
}
