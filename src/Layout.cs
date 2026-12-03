using System;
using System.Collections.Generic;
namespace QuietMetrics {
internal static class Layout {
    internal static int FitCount(IList<int> widths,int available,int gap,int overflow){
        if(widths.Count==0)return 0;int all=0;foreach(int w in widths)all+=w;
        if(all-gap<=available)return widths.Count;
        int used=0,count=0;foreach(int w in widths){if(used+w+overflow>available)break;used+=w;count++;}return count;
    }
}
}
