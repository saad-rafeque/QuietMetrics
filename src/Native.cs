using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace QuietMetrics {
internal static class Native {
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int Left, Top, Right, Bottom; public Rectangle Box { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } } }
    [StructLayout(LayoutKind.Sequential)] internal struct Memory { public uint Length, Load; public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual; }
    [StructLayout(LayoutKind.Sequential)] internal struct CounterValue { public uint Status; public double Value; }
    [StructLayout(LayoutKind.Sequential)] internal struct CounterItem { public IntPtr Name; public CounterValue Value; }
    [StructLayout(LayoutKind.Sequential)] internal struct Point {public int X,Y;public Point(int x,int y){X=x;Y=y;}}
    [StructLayout(LayoutKind.Sequential)] internal struct Size {public int Width,Height;public Size(int w,int h){Width=w;Height=h;}}
    [StructLayout(LayoutKind.Sequential,Pack=1)] internal struct Blend {public byte Operation,Flags,Alpha,Format;}
    [StructLayout(LayoutKind.Sequential)] internal struct Sockaddr { public ushort Family; [MarshalAs(UnmanagedType.ByValArray, SizeConst=26)] public byte[] Data; }
    internal delegate bool EnumWindowProc(IntPtr hwnd, IntPtr param);
    [DllImport("kernel32.dll")] internal static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] internal static extern ulong GetTickCount64();
    [DllImport("kernel32.dll")] internal static extern uint GetActiveProcessorCount(ushort group);
    internal static long Now {get{return (long)GetTickCount64();}}
    [DllImport("kernel32.dll")] internal static extern bool GlobalMemoryStatusEx(ref Memory memory);
    [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumWindowProc callback, IntPtr param);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] internal static extern int GetClassName(IntPtr hwnd, StringBuilder name, int size);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] internal static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr handle);
    [DllImport("user32.dll")] internal static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
    [DllImport("gdi32.dll")] internal static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] internal static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] internal static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool UpdateLayeredWindow(IntPtr hwnd,IntPtr dst,ref Point dest,ref Size size,IntPtr src,ref Point origin,int key,ref Blend blend,uint flags);
    [DllImport("user32.dll")] internal static extern bool ReleaseCapture();
    [DllImport("user32.dll")] internal static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam);
    [DllImport("dwmapi.dll")] internal static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    [StructLayout(LayoutKind.Sequential)] internal struct Margins {public int Left,Right,Top,Bottom;}
    [DllImport("dwmapi.dll")] internal static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref Margins margins);
    [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out Rect value,int size);
    [DllImport("iphlpapi.dll")] internal static extern uint GetBestInterface(uint destination, out uint index);
    [DllImport("iphlpapi.dll")] internal static extern uint GetBestInterfaceEx(ref Sockaddr destination, out uint index);
    [DllImport("pdh.dll", CharSet=CharSet.Unicode)] internal static extern uint PdhOpenQuery(string source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet=CharSet.Unicode)] internal static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] internal static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] internal static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out CounterValue value);
    [DllImport("pdh.dll", CharSet=CharSet.Unicode)] internal static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);
    [DllImport("pdh.dll")] internal static extern uint PdhCloseQuery(IntPtr query);
    internal static string ClassName(IntPtr hwnd) { var b=new StringBuilder(256); GetClassName(hwnd,b,b.Capacity); return b.ToString(); }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point point,uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
    // Scale of the monitor that a window is about to move to.
    internal static float MonitorScale(System.Drawing.Point point,IntPtr fallback){try{uint x,y;if(GetDpiForMonitor(MonitorFromPoint(new Point(point.X,point.Y),2),0,out x,out y)==0&&x>0)return Math.Max(1,x/96f);}catch(DllNotFoundException){}catch(EntryPointNotFoundException){}return Scale(fallback);}
    internal static float Scale(IntPtr hwnd) { try { return Math.Max(1, GetDpiForWindow(hwnd)/96f); } catch (EntryPointNotFoundException) { return 1; } }
}

internal sealed class Counters : IDisposable {
    IntPtr query;
    int samples;
    bool collected;
    internal bool Ready {get{return collected&&samples>=2;}}
    readonly Dictionary<string,IntPtr> handles=new Dictionary<string,IntPtr>();
    public Counters() { Native.PdhOpenQuery(null,IntPtr.Zero,out query); }
    public void Add(string key,string path) { IntPtr h; if(query!=IntPtr.Zero && Native.PdhAddEnglishCounter(query,path,IntPtr.Zero,out h)==0) handles[key]=h; }
    public bool Collect() { collected=query!=IntPtr.Zero&&Native.PdhCollectQueryData(query)==0;samples=collected?Math.Min(2,samples+1):0;return collected; }
    public double Read(string key) { IntPtr h; uint type; Native.CounterValue v; if(!collected||!handles.TryGetValue(key,out h) || Native.PdhGetFormattedCounterValue(h,0x200,out type,out v)!=0 || v.Status>1 || double.IsNaN(v.Value) || double.IsInfinity(v.Value)||v.Value<0) return double.NaN; return v.Value; }
    public double Gpu() {
        if(!Ready)return double.NaN;
        var engines=new Dictionary<string,double>();
        foreach(var item in ReadAll("gpu")) {
            int start=item.Key.IndexOf("luid_",StringComparison.Ordinal);if(start<0) continue;
            string key=item.Key.Substring(start); double old; engines.TryGetValue(key,out old); engines[key]=old+item.Value;
        }
        double max=double.NaN; foreach(double n in engines.Values) if(double.IsNaN(max)||n>max) max=n;
        return Math.Min(100,Math.Max(0,max));
    }
    // Every valid instance of a wildcard counter.
    internal List<KeyValuePair<string,double>> ReadAll(string key) {
        var result=new List<KeyValuePair<string,double>>();
        IntPtr h; if(!collected||!handles.TryGetValue(key,out h)) return result;
        uint bytes=0,count; Native.PdhGetFormattedCounterArray(h,0x200|0x8000,ref bytes,out count,IntPtr.Zero);
        if(bytes==0 || bytes>16*1024*1024) return result;
        IntPtr buffer=Marshal.AllocHGlobal((int)bytes);
        try {
            if(Native.PdhGetFormattedCounterArray(h,0x200|0x8000,ref bytes,out count,buffer)!=0) return result;
            int stride=Marshal.SizeOf(typeof(Native.CounterItem));
            for(int i=0;i<count;i++) {
                var item=(Native.CounterItem)Marshal.PtrToStructure(IntPtr.Add(buffer,i*stride),typeof(Native.CounterItem));
                if(item.Value.Status>1||double.IsNaN(item.Value.Value)||double.IsInfinity(item.Value.Value)||item.Value.Value<0) continue;
                result.Add(new KeyValuePair<string,double>(Marshal.PtrToStringUni(item.Name),item.Value.Value));
            }
            return result;
        } finally { Marshal.FreeHGlobal(buffer); }
    }
    public void Dispose() { if(query!=IntPtr.Zero) { Native.PdhCloseQuery(query); query=IntPtr.Zero; } }
}
}
