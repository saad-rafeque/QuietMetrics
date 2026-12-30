using System;
namespace QuietMetrics {
internal sealed class SampleWindow {
    long previous;
    internal bool Advance(long now){long elapsed=now-previous;bool valid=previous!=0&&elapsed>=250&&elapsed<=2500;previous=now;return valid;}
    // Delayed timer callbacks can run back to back. Such a tick is skipped; it says
    // nothing about the interval that is still being measured.
    internal bool TooSoon(long now){return previous!=0&&now>=previous&&now-previous<250;}
    internal void Reset(){previous=0;}
}
internal static class ReadingValidity {
    internal static bool Finite(double value){return !double.IsNaN(value)&&!double.IsInfinity(value);}
    internal static bool StripReady(Snapshot sample,Preferences preferences){
        // Startup and resume are a whole-sampler transition. After the first
        // complete interval, an unavailable individual counter has its own label.
        return preferences.Metrics.Count>0 && sample.Fresh && sample.Status=="Live";
    }
    internal static bool Fresh(long stamp,long now){return stamp>0&&now>=stamp&&now-stamp<=3000;}
    // Drivers report an unsupported sensor as zero.
    internal static double Celsius(double value){return value>0&&value<=150?value:double.NaN;}
    internal static double Rate(long before,long after,double seconds){return before>=0&&after>=before&&seconds>=.25&&seconds<=2.5?(after-before)/seconds:double.NaN;}
    internal static double Cpu(long idleBefore,long kernelBefore,long userBefore,long idle,long kernel,long user){
        if(idle<idleBefore||kernel<kernelBefore||user<userBefore)return double.NaN;
        double total=(double)(kernel-kernelBefore)+(user-userBefore),idleDelta=idle-idleBefore;
        return total>0&&idleDelta<=total?100*(total-idleDelta)/total:double.NaN;
    }
}
}
