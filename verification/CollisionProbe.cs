using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Diagnostics;
using System.Web.Script.Serialization;
namespace QuietMetrics {
class CollisionProbe {
    [DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr h, Native.EnumWindowProc callback,IntPtr data);
    [DllImport("user32.dll")]static extern IntPtr GetParent(IntPtr h);
    [STAThread]static void Main(string[] args){
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));var rows=new List<object>();
        var appIds=Process.GetProcessesByName("QuietMetrics").Select(x=>x.Id).ToArray();
        Native.EnumWindows(delegate(IntPtr h,IntPtr p){string c=Native.ClassName(h);uint pid;CollisionNative.GetWindowThreadProcessId(h,out pid);if(c=="Shell_TrayWnd"||c=="Shell_SecondaryTrayWnd"||appIds.Contains((int)pid)||c.IndexOf("Traffic",StringComparison.OrdinalIgnoreCase)>=0||c.IndexOf("NetSpeed",StringComparison.OrdinalIgnoreCase)>=0){rows.Add(Read(h));EnumChildWindows(h,delegate(IntPtr child,IntPtr d){rows.Add(Read(child));return true;},IntPtr.Zero);}return true;},IntPtr.Zero);
        Console.WriteLine(new JavaScriptSerializer().Serialize(rows));Console.WriteLine("SCENE");
        var scene=CollisionScene.Capture(CollisionNative.CurrentProcessId());foreach(var bar in scene.Bars)Console.WriteLine(bar.Handle+" "+bar.Bounds+" obs="+string.Join(";",bar.Obstacles));
        if(args.Contains("--watch"))Watch();
    }
    static void Watch(){
        foreach(var result in CollisionChecks.Run())Console.WriteLine(result);
        var watch=Stopwatch.StartNew();int fresh=0,stale=0,absent=0;
        using(var locator=new TaskbarLocator())using(var timer=new System.Windows.Forms.Timer{Interval=250}){
            timer.Tick+=delegate{
                var spaces=locator.Spaces;if(spaces.Length==0)absent++;else if(spaces.All(x=>x.IsFresh&&x.Gaps.Any()))fresh++;else stale++;
                if(watch.ElapsedMilliseconds>=10000){timer.Stop();Console.WriteLine("WATCH fresh="+fresh+" stale="+stale+" absent="+absent+" elapsed="+watch.ElapsedMilliseconds);System.Windows.Forms.Application.ExitThread();}
            };
            timer.Start();System.Windows.Forms.Application.Run();
        }
        watch.Restart();for(int i=0;i<100;i++)CollisionScene.Capture(CollisionNative.CurrentProcessId());watch.Stop();
        Console.WriteLine("Native capture average milliseconds="+(watch.Elapsed.TotalMilliseconds/100).ToString("0.000"));
    }
    static object Read(IntPtr h){Native.Rect r;Native.GetWindowRect(h,out r);uint pid;CollisionNative.GetWindowThreadProcessId(h,out pid);return new{handle=h.ToInt64(),parent=GetParent(h).ToInt64(),cls=Native.ClassName(h),visible=Native.IsWindowVisible(h),rect=r.Box,pid=pid,topmost=CollisionNative.Topmost(h)};}
}
}
