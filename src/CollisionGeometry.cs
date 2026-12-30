using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;

namespace QuietMetrics {
internal static class CollisionGeometry {
    internal static bool Intersects(Rectangle a,Rectangle b){return a.Width>0&&a.Height>0&&b.Width>0&&b.Height>0&&a.Left<b.Right&&b.Left<a.Right&&a.Top<b.Bottom&&b.Top<a.Bottom;}
    internal static bool IsLayoutEvent(uint value){return value==0x8000||value==0x8001||value==0x8002||value==0x8003||value==0x8004||value==0x800b;}
    internal static bool IsObstacle(Rectangle bar,int barOrder,CollisionWindow window,uint ownProcess){
        return IsObstacle(bar,barOrder,window,ownProcess,false,IntPtr.Zero,Rectangle.Empty);
    }
    internal static bool IsObstacle(Rectangle bar,int barOrder,CollisionWindow window,uint ownProcess,bool allowFullscreen,IntPtr foreground,Rectangle monitor){
        return window.Process!=ownProcess&&!window.Shell&&(window.Topmost||window.Order<barOrder)&&Intersects(bar,window.Bounds)&&!(allowFullscreen&&IsForegroundFullscreen(window,foreground,monitor));
    }
    internal static bool IsForegroundFullscreen(CollisionWindow window,IntPtr foreground,Rectangle monitor){
        return foreground!=IntPtr.Zero&&window.Handle==foreground&&monitor.Width>0&&monitor.Height>0&&window.Bounds.Width>0&&window.Bounds.Height>0&&window.Bounds.Contains(monitor);
    }
    // With an auto-hide taskbar, an ordinary maximized window covers the monitor too.
    // Fullscreen apps drop the caption; store apps keep one in their frame window.
    internal static bool IsMaximizedNotFullscreen(bool zoomed,long style,string cls){return zoomed&&(style&0xC00000)==0xC00000&&cls!="ApplicationFrameWindow";}
    internal static bool IsEmbeddedObstacle(CollisionWindow child,uint ownProcess){
        if(child.Process==ownProcess)return false;
        // These are shell layout containers, not occupied controls. Accessibility
        // supplies the buttons within them; reserving their whole width hides the strip.
        switch(child.Class){
            case "Windows.UI.Composition.DesktopWindowContentBridge":
            case "Windows.UI.Input.InputSite.WindowClass":
            case "Windows.UI.Core.CoreWindow":
            case "ReBarWindow32":case "MSTaskSwWClass":case "MSTaskListWClass":
                return false;
            default:return true;
        }
    }
    // Start, Search, Task View and notification flyouts span the screen with a
    // transparent window but leave the taskbar in view. File windows are ordinary.
    internal static bool IsShellSurface(string process,string cls){
        switch(process.ToLowerInvariant()){
            case "startmenuexperiencehost":case "searchhost":case "searchapp":case "searchui":case "shellexperiencehost":case "shellhost":case "textinputhost":return true;
            case "explorer":return cls!="CabinetWClass"&&cls!="ExploreWClass"&&cls!="#32770";
            default:return false;
        }
    }
    internal static bool IsAbove(IntPtr upper,IntPtr lower,IEnumerable<CollisionWindow> windows){
        var a=windows.FirstOrDefault(x=>x.Handle==upper);var b=windows.FirstOrDefault(x=>x.Handle==lower);
        return a!=null&&b!=null&&a.Order<b.Order;
    }
    internal static List<Rectangle> Gaps(Rectangle bounds,bool vertical,IEnumerable<Rectangle> obstacles,int padding){
        var result=new List<Rectangle>();if(bounds.Width<=0||bounds.Height<=0)return result;
        padding=Math.Max(0,padding);
        int start=vertical?bounds.Top:bounds.Left,end=vertical?bounds.Bottom:bounds.Right;
        var intervals=new List<Tuple<int,int>>();
        foreach(var obstacle in obstacles){
            if(!Intersects(bounds,obstacle))continue;
            var clipped=Rectangle.Intersect(bounds,obstacle);
            int first=vertical?clipped.Top:clipped.Left,last=vertical?clipped.Bottom:clipped.Right;
            intervals.Add(Tuple.Create((int)Math.Max(start,(long)first-padding),(int)Math.Min(end,(long)last+padding)));
        }
        int cursor=(int)Math.Min(end,(long)start+padding),limit=(int)Math.Max(start,(long)end-padding);
        foreach(var interval in intervals.OrderBy(x=>x.Item1)){
            int first=Math.Min(limit,interval.Item1);
            if(first>cursor)result.Add(vertical?new Rectangle(bounds.Left,cursor,bounds.Width,first-cursor):new Rectangle(cursor,bounds.Top,first-cursor,bounds.Height));
            cursor=Math.Max(cursor,interval.Item2);if(cursor>=limit)break;
        }
        if(cursor<limit)result.Add(vertical?new Rectangle(bounds.Left,cursor,bounds.Width,limit-cursor):new Rectangle(cursor,bounds.Top,limit-cursor,bounds.Height));
        return result;
    }
}
internal sealed class CollisionWindow {
    internal IntPtr Handle;
    internal Rectangle Bounds;
    internal uint Process;
    internal bool Topmost,Shell;
    internal int Order;
    internal string Class;
    internal bool SameGeometry(CollisionWindow other){return Handle==other.Handle&&Bounds==other.Bounds&&Process==other.Process&&Class==other.Class;}
}
internal sealed class CollisionBar {
    internal IntPtr Handle;
    internal Rectangle Bounds;
    internal string Screen;
    internal float Scale;
    internal bool Vertical;
    internal Rectangle? Tray;
    internal List<Rectangle> Obstacles=new List<Rectangle>();
    internal readonly List<CollisionWindow> Children=new List<CollisionWindow>();
    internal bool SameGeometry(CollisionBar other){return Handle==other.Handle&&Bounds==other.Bounds&&Screen==other.Screen&&Scale==other.Scale&&Vertical==other.Vertical&&Tray==other.Tray&&Obstacles.SequenceEqual(other.Obstacles)&&Children.Count==other.Children.Count&&Children.Select((child,i)=>child.SameGeometry(other.Children[i])).All(x=>x);}
}
internal sealed class CollisionScene {
    internal bool AllowFullscreen;
    internal readonly List<CollisionBar> Bars=new List<CollisionBar>();
    internal readonly List<CollisionWindow> Windows=new List<CollisionWindow>();
    internal readonly List<CollisionWindow> TopLevelWindows=new List<CollisionWindow>();
    internal bool SameGeometry(CollisionScene other){return other!=null&&AllowFullscreen==other.AllowFullscreen&&Bars.Count==other.Bars.Count&&Bars.Select((bar,i)=>bar.SameGeometry(other.Bars[i])).All(x=>x);}
    internal static CollisionScene Capture(uint ownProcess,bool allowFullscreen=false){
        var scene=new CollisionScene{AllowFullscreen=allowFullscreen};var windows=new List<CollisionWindow>();int order=0;
        IntPtr foreground=allowFullscreen?Native.GetForegroundWindow():IntPtr.Zero;
        bool success=Native.EnumWindows(delegate(IntPtr hwnd,IntPtr data){
            int position=order++;if(!Native.IsWindowVisible(hwnd)||CollisionNative.IsIconic(hwnd)||CollisionNative.IsCloaked(hwnd))return true;
            Native.Rect rect;if(!Native.GetWindowRect(hwnd,out rect)||rect.Box.Width<=0||rect.Box.Height<=0)return true;
            string cls=Native.ClassName(hwnd);bool taskbar=cls=="Shell_TrayWnd"||cls=="Shell_SecondaryTrayWnd";
            uint process;CollisionNative.GetWindowThreadProcessId(hwnd,out process);
            if(!taskbar){Native.Rect frame;if(Native.DwmGetWindowAttribute(hwnd,9,out frame,Marshal.SizeOf(typeof(Native.Rect)))==0&&frame.Box.Width>0&&frame.Box.Height>0)rect=frame;}
            windows.Add(new CollisionWindow{Handle=hwnd,Bounds=rect.Box,Process=process,Class=cls,Order=position,Topmost=CollisionNative.Topmost(hwnd),Shell=taskbar||cls=="Progman"||cls=="WorkerW"||CollisionNative.ShellSurface(process,cls)});
            return true;
        },IntPtr.Zero);
        if(!success)throw new InvalidOperationException("Could not enumerate taskbar obstacles.");
        // While Start or Search is open, Windows lifts the taskbar into a layer that
        // EnumWindows leaves out. It is still there, above everything listed.
        foreach(string cls in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"})for(IntPtr hwnd=IntPtr.Zero;(hwnd=Native.FindWindowEx(IntPtr.Zero,hwnd,cls,null))!=IntPtr.Zero;){
            Native.Rect rect;if(windows.Any(x=>x.Handle==hwnd)||!Native.IsWindowVisible(hwnd)||!Native.GetWindowRect(hwnd,out rect)||rect.Box.Width<=0||rect.Box.Height<=0)continue;
            uint process;CollisionNative.GetWindowThreadProcessId(hwnd,out process);windows.Add(new CollisionWindow{Handle=hwnd,Bounds=rect.Box,Process=process,Class=cls,Order=-1,Topmost=true,Shell=true});
        }
        scene.TopLevelWindows.AddRange(windows);
        foreach(var window in windows.Where(x=>x.Class=="Shell_TrayWnd"||x.Class=="Shell_SecondaryTrayWnd").OrderBy(x=>x.Handle.ToInt64())){
            var monitor=System.Windows.Forms.Screen.FromHandle(window.Handle);
            var bar=new CollisionBar{Handle=window.Handle,Bounds=window.Bounds,Screen=monitor.DeviceName,Scale=Native.Scale(window.Handle),Vertical=window.Bounds.Height>window.Bounds.Width};
            IntPtr tray=Native.FindWindowEx(bar.Handle,IntPtr.Zero,"TrayNotifyWnd",null);Native.Rect trayRect;
            if(tray!=IntPtr.Zero&&Native.IsWindowVisible(tray)&&Native.GetWindowRect(tray,out trayRect))bar.Tray=Rectangle.Intersect(bar.Bounds,trayRect.Box);
            // Third-party taskbar meters commonly use SetParent and are absent
            // from EnumWindows and the shell's accessibility button collection.
            CollisionNative.EnumChildWindows(bar.Handle,delegate(IntPtr child,IntPtr data){
                if(!Native.IsWindowVisible(child)||CollisionNative.IsCloaked(child))return true;
                Native.Rect childRect;if(!Native.GetWindowRect(child,out childRect)||!CollisionGeometry.Intersects(bar.Bounds,childRect.Box))return true;
                uint process;CollisionNative.GetWindowThreadProcessId(child,out process);if(process==ownProcess)return true;
                var embedded=new CollisionWindow{Handle=child,Bounds=childRect.Box,Process=process,Class=Native.ClassName(child)};
                bar.Children.Add(embedded);scene.Windows.Add(embedded);
                if(CollisionGeometry.IsEmbeddedObstacle(embedded,ownProcess))bar.Obstacles.Add(Rectangle.Intersect(bar.Bounds,embedded.Bounds));
                return true;
            },IntPtr.Zero);
            bar.Children.Sort((a,b)=>a.Handle.ToInt64().CompareTo(b.Handle.ToInt64()));
            foreach(var obstacle in windows.Where(x=>CollisionGeometry.IsObstacle(bar.Bounds,window.Order,x,ownProcess,allowFullscreen,foreground,monitor.Bounds)).OrderBy(x=>x.Handle.ToInt64())){
                bar.Obstacles.Add(Rectangle.Intersect(bar.Bounds,obstacle.Bounds));scene.Windows.Add(obstacle);
            }
            bar.Obstacles=bar.Obstacles.Distinct().OrderBy(x=>x.Left).ThenBy(x=>x.Top).ThenBy(x=>x.Width).ThenBy(x=>x.Height).ToList();
            scene.Bars.Add(bar);
        }
        return scene;
    }
}
internal static class CollisionNative {
    static readonly System.Collections.Concurrent.ConcurrentDictionary<uint,string> names=new System.Collections.Concurrent.ConcurrentDictionary<uint,string>();
    internal static bool ShellSurface(uint process,string cls){
        if(names.Count>1000)names.Clear();
        return CollisionGeometry.IsShellSurface(names.GetOrAdd(process,id=>{try{using(var owner=System.Diagnostics.Process.GetProcessById((int)id))return owner.ProcessName;}catch(ArgumentException){return "";}catch(InvalidOperationException){return "";}}),cls);
    }
    internal static bool ShellSurface(IntPtr hwnd,string cls){uint process;GetWindowThreadProcessId(hwnd,out process);return ShellSurface(process,cls);}
    internal delegate void WinEventProc(IntPtr hook,uint kind,IntPtr hwnd,int objectId,int childId,uint thread,uint time);
    [DllImport("kernel32.dll",EntryPoint="GetCurrentProcessId")] internal static extern uint CurrentProcessId();
    [DllImport("user32.dll")] internal static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,WinEventProc callback,uint process,uint thread,uint flags);
    [DllImport("user32.dll")] internal static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
    [DllImport("user32.dll")] internal static extern bool EnumChildWindows(IntPtr hwnd,Native.EnumWindowProc callback,IntPtr data);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint process);
    [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowLong32(IntPtr hwnd,int index);
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetWindowLong64(IntPtr hwnd,int index);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int GetCloaked(IntPtr hwnd,int attribute,out int value,int size);
    internal static bool Topmost(IntPtr hwnd){long style=IntPtr.Size==8?GetWindowLong64(hwnd,-20).ToInt64():GetWindowLong32(hwnd,-20);return (style&8)!=0;}
    internal static long Style(IntPtr hwnd){return IntPtr.Size==8?GetWindowLong64(hwnd,-16).ToInt64():GetWindowLong32(hwnd,-16);}
    internal static bool IsCloaked(IntPtr hwnd){int value;return GetCloaked(hwnd,14,out value,4)==0&&value!=0;}
}
}
