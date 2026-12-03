using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;
namespace QuietMetrics {
internal static class CounterComparison {
    static int Main(){
        var rows=new List<object>();double maximumCpuDifference=0,maximumRamDifference=0;
        using(var sampler=new Sampler(new Preferences()))using(var reference=new Counters()){
            reference.Add("busy",@"\Processor Information(_Total)\% Processor Time");reference.Add("utility",@"\Processor Information(_Total)\% Processor Utility");reference.Add("available",@"\Memory\Available Bytes");
            var capture=typeof(Sampler).GetMethod("Tick",BindingFlags.Instance|BindingFlags.NonPublic);
            for(int i=0;i<9;i++){
                reference.Collect();capture.Invoke(sampler,new object[]{null});var sample=sampler.Latest;
                if(i>0){double cpu=reference.Read("busy"),utility=reference.Read("utility"),ram=100*(sample.RamTotal-reference.Read("available"))/sample.RamTotal;double cpuDelta=Math.Abs(cpu-sample.Cpu),ramDelta=Math.Abs(ram-sample.Ram);maximumCpuDifference=Math.Max(maximumCpuDifference,cpuDelta);maximumRamDifference=Math.Max(maximumRamDifference,ramDelta);rows.Add(new{time=sample.Time.ToString("HH:mm:ss.fff"),quietMetricsCpu=sample.Cpu,windowsBusy=cpu,windowsUtility=utility,quietMetricsRam=sample.Ram,windowsRam=ram,cpuDifference=cpuDelta,ramDifference=ramDelta});}
                if(i<8)Thread.Sleep(1000);
            }
        }
        Console.WriteLine(new JavaScriptSerializer().Serialize(new{samples=rows,maximumCpuDifference,maximumRamDifference}));return double.IsNaN(maximumCpuDifference)||maximumCpuDifference>5||maximumRamDifference>1?1:0;
    }
}
}
