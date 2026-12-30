// Runs the real app on a real Windows taskbar and records what is on screen.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;

internal static class DesktopTrial {
    [StructLayout(LayoutKind.Sequential)] struct Rect{public int L,T,R,B;public Rectangle Box{get{return Rectangle.FromLTRB(L,T,R,B);}}}
    delegate bool Each(IntPtr h,IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each e,IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h,Each e,IntPtr p);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int n);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c,string t);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect r);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
    static string exe,folder,settings;
    static string Text(IntPtr h){var s=new StringBuilder(300);GetWindowText(h,s,300);return s.ToString();}
    static string Class(IntPtr h){var s=new StringBuilder(300);GetClassName(h,s,300);return s.ToString();}
    static Rectangle Box(IntPtr h){Rect r;return GetWindowRect(h,out r)?r.Box:Rectangle.Empty;}
    static string Show(Rectangle r){return r.X+","+r.Y+" "+r.Width+"x"+r.Height;}
    static IntPtr Strip(){IntPtr found=IntPtr.Zero;EnumWindows(delegate(IntPtr h,IntPtr p){if(Text(h).StartsWith("QuietMetrics taskbar"))found=h;return true;},IntPtr.Zero);return found;}
    static void Shot(string name,Rectangle area){
        try{using(var b=new Bitmap(area.Width,area.Height,PixelFormat.Format24bppRgb))using(var g=Graphics.FromImage(b)){g.CopyFromScreen(area.Location,Point.Empty,area.Size);using(var m=new MemoryStream()){b.Save(m,ImageFormat.Png);string text=Convert.ToBase64String(m.ToArray());for(int i=0;i<text.Length;i+=8000)Console.WriteLine("IMG "+name+" "+text.Substring(i,Math.Min(8000,text.Length-i)));}}}
        catch(Exception ex){Console.WriteLine("SHOT FAILED "+ex.Message);}
    }
    static void Taskbar(IntPtr bar){
        Console.WriteLine("BAR "+Show(Box(bar))+" dpi "+GetDpiForWindow(bar)+" visible "+IsWindowVisible(bar));
        EnumChildWindows(bar,delegate(IntPtr h,IntPtr p){if(IsWindowVisible(h))Console.WriteLine("  child "+Class(h)+" "+Show(Box(h)));return true;},IntPtr.Zero);
        try{foreach(AutomationElement e in AutomationElement.FromHandle(bar).FindAll(TreeScope.Descendants,Condition.TrueCondition)){var r=e.Current.BoundingRectangle;if(!r.IsEmpty)Console.WriteLine("  uia "+e.Current.ControlType.ProgrammaticName.Replace("ControlType.","")+" '"+e.Current.Name.Replace("\n"," ")+"' "+(int)r.X+","+(int)r.Y+" "+(int)r.Width+"x"+(int)r.Height+(e.Current.IsOffscreen?" offscreen":""));}}catch(Exception ex){Console.WriteLine("  uia failed "+ex.Message);}
        EnumWindows(delegate(IntPtr h,IntPtr p){uint id;if(IsWindowVisible(h)&&Box(h).IntersectsWith(Box(bar))){GetWindowThreadProcessId(h,out id);string name="?";try{name=Process.GetProcessById((int)id).ProcessName;}catch{}Console.WriteLine("  over "+Class(h)+" '"+Text(h)+"' "+name+" "+Show(Box(h)));}return true;},IntPtr.Zero);
    }
    static void Case(string name,string json){
        Directory.CreateDirectory(folder);File.WriteAllText(settings,json);
        using(Process.Start(new ProcessStartInfo(exe,"--background"){UseShellExecute=false})){}
        var clock=Stopwatch.StartNew();IntPtr strip=IntPtr.Zero;while(clock.ElapsedMilliseconds<9000&&(strip==IntPtr.Zero||!IsWindowVisible(strip))){Thread.Sleep(50);strip=Strip();}
        long first=clock.ElapsedMilliseconds;int samples=0,hidden=0;var boxes=new List<string>();
        for(;samples<50;samples++){if(strip==IntPtr.Zero||!IsWindowVisible(strip))hidden++;else{string b=Show(Box(strip));if(boxes.Count==0||boxes[boxes.Count-1]!=b)boxes.Add(b);}Thread.Sleep(80);}
        Console.WriteLine("CASE "+name+" first "+first+"ms hidden "+hidden+"/"+samples+" boxes "+string.Join(" | ",boxes));
        var bar=Box(FindWindow("Shell_TrayWnd",null));Shot(name,bar);
        using(var p=Process.Start(new ProcessStartInfo(exe,"--exit"){UseShellExecute=false}))p.WaitForExit(5000);
        clock.Restart();while(Process.GetProcessesByName("QuietMetrics").Length>0&&clock.ElapsedMilliseconds<5000)Thread.Sleep(50);
        string log=Path.Combine(folder,"errors.log");if(File.Exists(log)){Console.WriteLine("ERRORS "+File.ReadAllText(log));File.Delete(log);}
    }
    static int Main(string[] args){
        SetProcessDpiAwarenessContext(new IntPtr(-4));exe=Path.GetFullPath(args[0]);folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QuietMetrics");settings=Path.Combine(folder,"settings.json");
        IntPtr bar=FindWindow("Shell_TrayWnd",null);Console.WriteLine("OS "+Environment.OSVersion+" interactive "+Environment.UserInteractive+" session "+Process.GetCurrentProcess().SessionId+" explorer "+Process.GetProcessesByName("explorer").Length+" screen "+Show(System.Windows.Forms.Screen.PrimaryScreen.Bounds));
        Shot("screen",System.Windows.Forms.Screen.PrimaryScreen.Bounds);if(bar==IntPtr.Zero){Console.WriteLine("NO TASKBAR");return 0;}
        Taskbar(bar);
        foreach(var line in File.ReadAllLines(args[1]).Where(x=>x.Contains("|"))){int cut=line.IndexOf('|');Case(line.Substring(0,cut).Trim(),line.Substring(cut+1).Trim());}
        return 0;
    }
}
