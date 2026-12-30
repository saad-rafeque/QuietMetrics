using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
namespace QuietMetrics {
internal static class CpuChecks {
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    static bool Near(double a,double b){return Math.Abs(a-b)<.01;}
    static string Node(string name,string id,string value){return "{\"id\":1,\"Text\":\""+name+"\",\"SensorId\":\""+id+"\",\"Type\":\"Temperature\",\"Min\":\"\",\"Value\":\""+value+"\",\"Max\":\"\",\"Children\":[]}";}
    internal static IEnumerable<string> Run(){
        // Tj max 100 °C, 39 below it. The bits around the fields must not matter.
        Require(CpuRegisters.Intel(0x00640000,0x88270000)==61&&CpuRegisters.Intel(0x05641400,0x08A70FFF)==61&&CpuRegisters.Intel(0x00640000,0x08000000)==100,"Intel distance to the maximum");
        Require(double.IsNaN(CpuRegisters.Intel(0,0))&&double.IsNaN(CpuRegisters.Intel(0x00FF0000,0x88270000))&&!CpuRegisters.CoreValid(0x08270000)&&CpuRegisters.CoreValid(0x88270000),"An empty or invalid Intel register is not a reading");
        uint raw=(uint)(65.5/.125)<<21,shifted=(uint)((65.5+49)/.125)<<21;
        Require(CpuRegisters.Amd(raw,"AMD Ryzen 5 5600X")==65.5&&CpuRegisters.Amd(shifted|0x80000,"AMD Ryzen 9 7950X")==65.5&&CpuRegisters.Amd(shifted|0x30000,"AMD Ryzen 9 9950X")==65.5,"AMD temperature and its shifted range");
        Require(CpuRegisters.Amd(raw,"AMD Ryzen 7 1800X Eight-Core Processor")==45.5&&CpuRegisters.Amd(raw,"AMD Ryzen 7 2700X Eight-Core Processor")==55.5&&CpuRegisters.Amd(raw,"AMD Ryzen Threadripper 1950X")==38.5,"Models whose control value is above the real temperature");
        Require(double.IsNaN(CpuRegisters.Amd(0,""))&&double.IsNaN(CpuRegisters.Amd(uint.MaxValue,"")),"An empty AMD register is not a reading");
        yield return "PASS: Intel and AMD temperature registers; empty registers are not readings";

        Require(CpuModel.Describe("GenuineIntel","Intel64 Family 6 Model 85 Stepping 4","Intel Xeon W-2123").Supported&&CpuModel.Describe("AuthenticAMD","AMD64 Family 25 Model 33 Stepping 2","AMD Ryzen 5 5600X").Zen&&!CpuModel.Describe("AuthenticAMD","AMD64 Family 21 Model 2 Stepping 0","AMD FX-8350").Supported&&!CpuModel.Describe("Qualcomm Technologies Inc","ARMv8 (64-bit) Family 8 Model 1 Revision 201","Snapdragon").Supported,"Supported processors");
        foreach(string name in new[]{"QuietMetrics.IntelMSR","QuietMetrics.AMDFamily17"})using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))using(var copy=new MemoryStream()){
            Require(stream!=null,name+" is missing from the build");stream.CopyTo(copy);string hash=Updater.Hash(copy.ToArray());
            Require(hash=="ed41a0d0de082f4668a9caccb9681ebbad97a8ed3452c41918dda1eb454b77a9"||hash=="099dc01d6db97ea997fec4a461e191cc64b9d7ce47c9d2153c451c56c2adcf50",name+" was altered");
        }
        yield return "PASS: processor families; unaltered driver modules";

        string board="Local\\QuietMetrics-check-"+Guid.NewGuid().ToString("N");
        Require(CpuBoard.Read(board,5000).State==CpuState.Off,"No service means no reading");
        using(var map=CpuBoard.Create(board)){
            Require(CpuBoard.Read(board,5000).State==CpuState.Off,"An empty block is not a reading");
            CpuBoard.Write(map,new CpuSample{State=CpuState.Reading,Celsius=61.5,Detail="CPU package"},5000);var live=CpuBoard.Read(board,6000);
            Require(live.State==CpuState.Reading&&live.Celsius==61.5&&live.Detail=="CPU package","Service reading");
            Require(double.IsNaN(CpuBoard.Read(board,14000).Celsius)&&double.IsNaN(CpuBoard.Read(board,4000).Celsius),"A stopped service must not leave an old temperature on screen");
            CpuBoard.Write(map,new CpuSample{State=CpuState.Failed,Detail=new string('x',200)},7000);var failed=CpuBoard.Read(board,7000);Require(failed.State==CpuState.Failed&&double.IsNaN(failed.Celsius)&&failed.Detail.Length==96,"Service failure");
        }
        yield return "PASS: temperature service hand-over, stale and failed readings";

        Require(Near(MonitorServer.Celsius("45.5 °C"),45.5)&&Near(MonitorServer.Celsius("45,5 °C"),45.5)&&Near(MonitorServer.Celsius("113.0 °F"),45)&&new[]{"","-","45 %","1200 RPM","°C",null}.All(x=>double.IsNaN(MonitorServer.Celsius(x))),"Monitor display text");
        string intel="{\"Text\":\"Sensor\",\"Children\":[{\"Text\":\"PC\",\"Children\":["+string.Join(",",Node("Core Max","/intelcpu/0/temperature/0","71.0 °C"),Node("CPU Core #1 Distance to TjMax","/intelcpu/0/temperature/9","80.0 °C"),Node("CPU Package","/intelcpu/0/temperature/1","62.0 °C"),Node("GPU Core","/gpu-nvidia/0/temperature/0","83.0 °C"),Node("CPU Total","/intelcpu/0/load/0","50.0 %"))+"]}]}";
        var sensors=MonitorServer.Parse(intel);Require(sensors.Count==4&&CpuTemperature.Select(sensors).Name=="CPU Package","The package reading must win over margins, cores and GPUs");
        Require(CpuTemperature.Select(new[]{new SensorValue{Name="Core (Tctl)",Identifier="/amdcpu/0/temperature/0",Value=80},new SensorValue{Name="Core (Tdie)",Identifier="/amdcpu/0/temperature/1",Value=60}}).Value==60,"Tdie must win over an offset Tctl");
        Require(CpuTemperature.Select(sensors.Where(x=>x.Identifier.StartsWith("/gpu")))==null&&MonitorServer.Parse("{}").Count==0&&MonitorServer.Parse("[1]").Count==0,"Another device's temperature must not be used");
        yield return "PASS: LibreHardwareMonitor readings, units, margins and other devices";

        var shared=new byte[CoreTemp.Size];BitConverter.GetBytes(2u).CopyTo(shared,1536);BitConverter.GetBytes(1u).CopyTo(shared,1540);BitConverter.GetBytes(100u).CopyTo(shared,1024);BitConverter.GetBytes(50f).CopyTo(shared,1544);BitConverter.GetBytes(55f).CopyTo(shared,1548);
        Require(CpuTemperature.Select(CoreTemp.Parse(shared)).Value==55,"Core Temp");shared[2685]=1;Require(CpuTemperature.Select(CoreTemp.Parse(shared)).Value==50,"Core Temp margin");
        shared[2684]=1;Require(CoreTemp.Parse(shared).Count==0,"An ambiguous unit must not be read");shared[2685]=0;BitConverter.GetBytes(131f).CopyTo(shared,1548);Require(Near(CpuTemperature.Select(CoreTemp.Parse(shared)).Value,55),"Core Temp Fahrenheit");
        Require(CoreTemp.Parse(new byte[CoreTemp.Size]).Count==0,"An empty Core Temp block");
        yield return "PASS: Core Temp readings, margins and units";
        var cpu=CpuModel.Read();yield return "PASS: this processor: "+cpu.Name+" · "+cpu.Vendor+" family "+cpu.Family+" · supported "+cpu.Supported;
    }
}
}
