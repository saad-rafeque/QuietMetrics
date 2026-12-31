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
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f,int x,int y,uint d,UIntPtr e);
    [DllImport("user32.dll")] static extern void keybd_event(byte k,byte s,uint f,UIntPtr e);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int n);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Mode{[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string Name;public ushort Spec,Driver,Size,Extra;public uint Fields;public int X,Y;public uint Orientation,Fixed;public short Color,Duplex,YRes,TT,Collate;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string Form;public ushort Log;public uint Bits,Width,Height,Flags,Frequency,I1,I2,I3,I4,I5,I6,I7,I8;}
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool EnumDisplaySettings(string d,int n,ref Mode m);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int ChangeDisplaySettings(ref Mode m,uint f);
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint f,out uint p,out uint m);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint f,ref uint p,byte[] paths,ref uint m,byte[] modes,IntPtr t);
    [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(int[] packet);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(int[] packet);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
    static string exe,folder,settings;
    static int failures;
    static void Require(bool ok,string what){Console.WriteLine((ok?"PASS: ":"FAIL: ")+what);if(!ok)failures++;}
    static Rectangle At(){return Box(Strip());}
    static Rectangle Tray(){return Box(FindWindowEx(Bar,IntPtr.Zero,"TrayNotifyWnd",null));}
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p,IntPtr a,string c,string t);
    // Windows itself moves the free space when a notification icon comes or goes, and the
    // clock changes width by a pixel or two. Any other movement is the app's own fault.
    static bool Explained(int moved,int tray){return Math.Abs(moved)<=3||Math.Abs(moved-tray)<=3;}
    static bool Stayed(Rectangle home,int tray){var now=At();bool ok=now.Size==home.Size&&Explained(now.X-home.X,Tray().Left-tray);if(now!=home)Console.WriteLine("MOVED "+Show(home)+" to "+Show(now)+", notification area "+tray+" to "+Tray().Left);return ok;}
    static IntPtr Bar{get{return FindWindow("Shell_TrayWnd",null);}}
    static void Resolution(uint w,uint h){
        var m=new Mode();m.Size=(ushort)Marshal.SizeOf(typeof(Mode));var seen=new HashSet<string>();bool found=false;var pick=m;for(int i=0;EnumDisplaySettings(null,i,ref m);i++){seen.Add(m.Width+"x"+m.Height);if(m.Width==w&&m.Height==h&&!found){found=true;pick=m;}}
        Console.WriteLine("MODES "+string.Join(" ",seen));if(found)Console.WriteLine("RESOLUTION "+w+"x"+h+" result "+ChangeDisplaySettings(ref pick,0));Thread.Sleep(2500);
    }
    // The Settings app changes scaling with these request types; steps are relative to the recommended scale.
    static void Scale(int percent){
        int[] steps={100,125,150,175,200,225,250,300,350,400,450,500};uint p,m;GetDisplayConfigBufferSizes(2,out p,out m);var paths=new byte[p*72];var modes=new byte[m*64];int q=QueryDisplayConfig(2,ref p,paths,ref m,modes,IntPtr.Zero);
        int low=BitConverter.ToInt32(paths,0),high=BitConverter.ToInt32(paths,4),id=BitConverter.ToInt32(paths,8);
        var get=new[]{-3,32,low,high,id,0,0,0};int g=DisplayConfigGetDeviceInfo(get);int target=Array.IndexOf(steps,percent)+get[5];int set=DisplayConfigSetDeviceInfo(new[]{-4,24,low,high,id,target});
        Thread.Sleep(3500);Console.WriteLine("SCALE "+percent+" query "+q+" get "+g+" min "+get[5]+" cur "+get[6]+" max "+get[7]+" set "+set+" bar dpi "+GetDpiForWindow(Bar)+" bar "+Show(Box(Bar)));
    }
    static void Click(int x,int y,bool right=false){SetCursorPos(x,y);Thread.Sleep(120);mouse_event(right?8u:2u,0,0,0,UIntPtr.Zero);mouse_event(right?16u:4u,0,0,0,UIntPtr.Zero);}
    static void Key(byte k){keybd_event(k,0,0,UIntPtr.Zero);keybd_event(k,0,2,UIntPtr.Zero);}
    static int Watch(string name,int ms,bool shot=true){
        var clock=Stopwatch.StartNew();int n=0,hidden=0,covered=0;var log=new List<string>();string last=null,seen=null;IntPtr strip=IntPtr.Zero;
        while(clock.ElapsedMilliseconds<ms){strip=Strip();bool visible=strip!=IntPtr.Zero&&IsWindowVisible(strip);string state;n++;if(!visible){hidden++;state="hidden";}else{var b=Box(strip);IntPtr top=WindowFromPoint(new Point(b.X+b.Width/2,b.Y+b.Height/2));if(top!=strip){covered++;state=Show(b)+" under "+Class(top);}else state=Show(b);seen=state;}
            if(state!=last){log.Add(clock.ElapsedMilliseconds+"ms "+state);last=state;}Thread.Sleep(40);}
        Console.WriteLine("WATCH "+name+" samples "+n+" hidden "+hidden+" covered "+covered+" | "+string.Join(" | ",log));if(shot)Shot(name,Box(Bar));
        if(strip!=IntPtr.Zero&&IsWindowVisible(strip)){var b=Box(strip);if(!Box(Bar).Contains(b)||b.IntersectsWith(Tray()))Require(false,name+": the strip must stay on the taskbar and clear of the clock");}return hidden;
    }
    static void Start(string json){Directory.CreateDirectory(folder);if(json!=null)File.WriteAllText(settings,json);using(Process.Start(new ProcessStartInfo(exe,"--background"){UseShellExecute=false})){}var clock=Stopwatch.StartNew();IntPtr s;while(clock.ElapsedMilliseconds<30000&&((s=Strip())==IntPtr.Zero||!IsWindowVisible(s)))Thread.Sleep(50);}
    static void Stop(){using(var p=Process.Start(new ProcessStartInfo(exe,"--exit"){UseShellExecute=false}))p.WaitForExit(5000);var clock=Stopwatch.StartNew();while(Process.GetProcessesByName("QuietMetrics").Length>0&&clock.ElapsedMilliseconds<5000)Thread.Sleep(50);string log=Path.Combine(folder,"errors.log");if(File.Exists(log)){Console.WriteLine("ERRORS "+File.ReadAllText(log));File.Delete(log);}}
    static void Dynamic(){
        Start("{}");Require(Watch("idle",4000)==0,"the strip stays visible while idle");var home=At();int homeTray=Tray().Left;
        var pads=new List<Process>();for(int i=0;i<6;i++){pads.Add(Process.Start(new ProcessStartInfo(i%2==0?"charmap.exe":"mspaint.exe")));Thread.Sleep(500);}Require(Watch("apps-opening",5000)==0&&Stayed(home,homeTray),"opening apps neither hides nor moves the strip");
        var hit=Box(Bar);Key(0x5B);Watch("start-open",3000);Console.WriteLine("START foreground "+Class(GetForegroundWindow()));Taskbar(Bar);Shot("start-full",System.Windows.Forms.Screen.PrimaryScreen.Bounds);Key(0x5B);Require(Watch("start-closed",3000)==0&&Stayed(home,homeTray),"the strip is back as soon as Start closes");
        var strip=Box(Strip());Click(strip.Right+3,strip.Y+strip.Height/2);Require(Watch("taskbar-clicked",2500)==0,"clicking the taskbar does not hide the strip");
        SetCursorPos(hit.X+hit.Width/2,hit.Y+hit.Height/2);Require(Watch("hover-apps",2500)==0,"hovering over apps does not hide the strip");SetCursorPos(5,5);
        IntPtr max=IntPtr.Zero;EnumWindows(delegate(IntPtr h,IntPtr p){if(Class(h)=="MSPaintApp"||Text(h).Contains("Paint"))max=h;return true;},IntPtr.Zero);if(max!=IntPtr.Zero){ShowWindow(max,3);SetForegroundWindow(max);Require(Watch("maximized",3000)==0,"a maximized window does not hide the strip");}
        foreach(var name in new[]{"charmap","mspaint"})foreach(var p in Process.GetProcessesByName(name))try{p.Kill();}catch{}
        Require(Watch("apps-closed",4000)==0&&Stayed(home,homeTray),"closing apps neither hides nor moves the strip");Stop();
    }
    static AutomationElement Find(AutomationElement root,string name,int ms=4000){var clock=Stopwatch.StartNew();do{try{var e=root.FindFirst(TreeScope.Descendants,new AndCondition(new PropertyCondition(AutomationElement.NameProperty,name),new NotCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text))));if(e!=null)return e;}catch{}Thread.Sleep(80);}while(clock.ElapsedMilliseconds<ms);Console.WriteLine("NOT FOUND "+name);return null;}
    static void Press(AutomationElement root,string name){var e=Find(root,name);if(e==null)return;object p;if(e.TryGetCurrentPattern(InvokePattern.Pattern,out p))((InvokePattern)p).Invoke();else if(e.TryGetCurrentPattern(TogglePattern.Pattern,out p))((TogglePattern)p).Toggle();else if(e.TryGetCurrentPattern(SelectionItemPattern.Pattern,out p))((SelectionItemPattern)p).Select();Thread.Sleep(700);}
    static void Slide(AutomationElement root,string name,double v){var e=Find(root,name);if(e!=null){((RangeValuePattern)e.GetCurrentPattern(RangeValuePattern.Pattern)).SetValue(v);Thread.Sleep(700);}}
    static void Choose(AutomationElement root,string name,int index){var e=Find(root,name);if(e==null)return;((ExpandCollapsePattern)e.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();Thread.Sleep(400);var items=e.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem));if(items.Count<=index){Console.WriteLine("NO ITEM "+name+" "+items.Count);return;}((SelectionItemPattern)items[index].GetCurrentPattern(SelectionItemPattern.Pattern)).Select();((ExpandCollapsePattern)e.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse();Thread.Sleep(700);}
    static void SettingsRun(){
        Start("{}");Watch("before",1500);var b=Box(Strip());Click(b.X+b.Width/2,b.Y+b.Height/2,true);Thread.Sleep(900);Shot("menu",System.Windows.Forms.Screen.PrimaryScreen.Bounds);
        Press(AutomationElement.RootElement,"Settings…");var window=Find(AutomationElement.RootElement,"QuietMetrics · Settings");if(window==null){Stop();return;}
        Press(window,"Behavior");Press(window,"Check now");Require(Find(window,"Up to date",60000)!=null,"the settings button reports that this version is the newest");Shot("settings-update",System.Windows.Forms.Screen.PrimaryScreen.Bounds);Press(window,"Appearance");
        Shot("settings-open",System.Windows.Forms.Screen.PrimaryScreen.Bounds);Press(window,"Layout");
        var seen=new Dictionary<string,Rectangle>();foreach(string align in new[]{"0 left","1 center","2 right"}){Choose(window,"Taskbar alignment",align[0]-'0');Watch("ui-align-"+align.Substring(2),900);seen[align.Substring(2)]=At();}
        Require(seen["left"].Left<seen["center"].Left&&seen["center"].Left<seen["right"].Left&&seen["right"].Right>Tray().Left-20,"left, center and right are three places in that order");
        foreach(int off in new[]{-600,-300,-100,100,300}){Slide(window,"Move left / right",off);Watch("ui-offset"+off,900,off==-300);}Slide(window,"Move left / right",0);
        foreach(int off in new[]{-20,20}){Slide(window,"Move up / down",off);Watch("ui-vertical"+off,900);}Slide(window,"Move up / down",0);
        for(int r=0;r<4;r++){Choose(window,"Layout rows",r);Watch("ui-rows-"+(r+1),900);seen["rows"+(r+1)]=At();}
        Require(seen["rows1"].Width>seen["rows2"].Width&&seen["rows2"].Width>seen["rows3"].Width&&seen["rows3"].Width>seen["rows4"].Width&&seen["rows1"].Height<seen["rows2"].Height,"each row count stacks the readings higher and narrower");
        Press(window,"Single row");Watch("ui-single-row",900);Require(At().Size==seen["rows1"].Size,"Single row matches 1 row");Press(window,"Stacked pairs");Watch("ui-stacked",900);Require(At().Size==seen["rows2"].Size,"Stacked pairs matches 2 rows");
        foreach(int v in new[]{0,48}){Slide(window,"Horizontal spacing",v);Watch("ui-hspace"+v,900);seen["h"+v]=At();}Require(seen["h48"].Width==seen["h0"].Width+48,"horizontal spacing changes the width by exactly that much");Slide(window,"Horizontal spacing",14);
        foreach(int v in new[]{0,16}){Slide(window,"Vertical spacing",v);Watch("ui-vspace"+v,900);}Slide(window,"Vertical spacing",2);
        foreach(var d in new[]{"right","down","left","up"}){Press(window,"Move reading "+d);Watch("ui-move-"+d,900);}
        Shot("settings-layout",System.Windows.Forms.Screen.PrimaryScreen.Bounds);
        Press(window,"Appearance");foreach(int v in new[]{7,12,18}){Slide(window,"Text size",v);Watch("ui-text"+v,900);}Slide(window,"Text size",9);foreach(int v in new[]{14,28}){Slide(window,"Icon size",v);Watch("ui-icon"+v,900);}Slide(window,"Icon size",18);
        Press(window,"Show short labels");Watch("ui-labels",900);Press(window,"Show short labels");
        Press(window,"Metrics");Press(window,"Network upload");Press(window,"Network download");Watch("ui-cpu-ram-only",900);Press(window,"GPU utilization");Press(window,"GPU temperature");Watch("ui-cpu-ram-gpu",900);Press(window,"RAM usage");Press(window,"GPU temperature");Watch("ui-cpu-gpu",900);Press(window,"RAM usage");Press(window,"Network upload");Press(window,"Network download");Press(window,"GPU temperature");Watch("ui-six",900);
        Press(window,"Layout");Choose(window,"Taskbar alignment",0);Slide(window,"Move left / right",60);Watch("ui-final",900);Press(window,"Save changes");Watch("saved",1500);var kept=At();int keptTray=Tray().Left;Stop();Start(null);Watch("restarted",2500);Require(Stayed(kept,keptTray),"saved settings give the same strip after a restart");Console.WriteLine("JSON "+File.ReadAllText(settings));Stop();
    }
    static AutomationElement Top(string name,int ms){var clock=Stopwatch.StartNew();do{try{var e=AutomationElement.RootElement.FindFirst(TreeScope.Children,new PropertyCondition(AutomationElement.NameProperty,name));if(e!=null)return e;}catch{}Thread.Sleep(100);}while(clock.ElapsedMilliseconds<ms);return null;}
    static string Words(AutomationElement e){var all=new List<string>();foreach(AutomationElement t in e.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text)))all.Add(t.Current.Name);return string.Join(" / ",all);}
    static string Version(){return FileVersionInfo.GetVersionInfo(exe).ProductVersion;}
    // The app given here is an older version, so GitHub has a newer one.
    static void Update(){
        // The button works even with automatic checks turned off.
        Start("{\"CheckForUpdates\":false}");using(Process.Start(new ProcessStartInfo(exe){UseShellExecute=false})){}var panel=Top("QuietMetrics",5000);Press(panel,"Check for updates");
        Require(Find(panel,"Install update",60000)!=null,"the dashboard button finds the new version and offers to install it");Shot("update-button",System.Windows.Forms.Screen.PrimaryScreen.Bounds);Require(Top("QuietMetrics · Notice",1500)==null,"the button answers in place");Stop();
        string before=Version();var pad=Process.Start("notepad.exe");Thread.Sleep(2000);SetForegroundWindow(pad.MainWindowHandle);Thread.Sleep(300);IntPtr typing=GetForegroundWindow();Start("{}");
        var notice=Top("QuietMetrics · Notice",60000);Shot("update-notice",System.Windows.Forms.Screen.PrimaryScreen.Bounds);Require(notice!=null,"a new version announces itself without being asked");if(notice==null){Stop();return;}
        Console.WriteLine("NOTICE "+Words(notice)+" at "+notice.Current.BoundingRectangle);Require(GetForegroundWindow()==typing,"the notice does not take the keyboard from another app");
        var box=notice.Current.BoundingRectangle;Require(System.Windows.Forms.Screen.PrimaryScreen.WorkingArea.Contains(new Rectangle((int)box.X,(int)box.Y,(int)box.Width,(int)box.Height)),"the notice stays clear of the taskbar");Thread.Sleep(15000);Require(Top("QuietMetrics · Notice",500)!=null,"the notice waits for an answer");
        Press(notice,"Later");Require(Top("QuietMetrics · Notice",500)==null,"Later closes the notice");
        using(Process.Start(new ProcessStartInfo(exe){UseShellExecute=false})){}var dash=Top("QuietMetrics",5000);Thread.Sleep(1500);Shot("update-dashboard",System.Windows.Forms.Screen.PrimaryScreen.Bounds);Require(dash!=null&&Find(dash,"Install update")!=null,"the dashboard keeps offering the update");
        Press(dash,"Install update");var clock=Stopwatch.StartNew();while(Version()==before&&clock.ElapsedMilliseconds<60000)Thread.Sleep(200);Require(Version()!=before,"one click installs "+Version()+" over "+before);
        Thread.Sleep(6000);Shot("update-done",System.Windows.Forms.Screen.PrimaryScreen.Bounds);Require(Process.GetProcessesByName("QuietMetrics").Length==1&&Strip()!=IntPtr.Zero,"the new version is running");try{pad.Kill();}catch{}Stop();
    }
    static void Cpu(){
        Start("{}");Watch("before",1500);var b=Box(Strip());Click(b.X+b.Width/2,b.Y+b.Height/2,true);Thread.Sleep(900);Press(AutomationElement.RootElement,"Settings…");var window=Find(AutomationElement.RootElement,"QuietMetrics · Settings");Press(window,"Behavior");Shot("cpu-settings",System.Windows.Forms.Screen.PrimaryScreen.Bounds);
        ((InvokePattern)Find(window,"Turn on CPU temperature").GetCurrentPattern(InvokePattern.Pattern)).Invoke();var ask=Find(AutomationElement.RootElement,"Turn on CPU temperature?");Require(ask!=null,"the setup explains itself first");Shot("cpu-question",System.Windows.Forms.Screen.PrimaryScreen.Bounds);
        Press(ask,"OK");string words="";var clock=Stopwatch.StartNew();while(clock.ElapsedMilliseconds<150000){var n=Top("QuietMetrics · Notice",1000);if(n!=null){try{words=Words(n);}catch{}if(!words.Contains("Turning on")&&words.Length>0)break;}}
        Shot("cpu-result",System.Windows.Forms.Screen.PrimaryScreen.Bounds);Console.WriteLine("RESULT after "+clock.ElapsedMilliseconds+" ms: "+words);bool on=words.Contains("temperature is on");
        Require(on||words.Contains("gives no CPU temperature")||words.Contains("Not supported"),"the setup ends with a clear answer");
        bool service=System.ServiceProcess.ServiceController.GetServices().Any(x=>x.ServiceName=="QuietMetricsCpu");string files=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"QuietMetrics");
        Require(service==on&&Directory.Exists(files)==on,on?"the service is installed":"a computer without a sensor is left clean");Stop();if(on)return;
        // Virtual machines have no sensor, so stand in for the service.
        using(var map=System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(@"Global\QuietMetrics-CpuTemperature",128))using(var view=map.CreateViewAccessor()){
            bool run=true;var feed=new Thread(delegate(){while(run){view.Write(4,1);view.Write(16,61.2);view.WriteArray(24,Encoding.ASCII.GetBytes("CPU package"),0,11);view.Write(0,0x31434D51);view.Write(8,(long)GetTickCount64());Thread.Sleep(1000);}});feed.Start();
            Start("{\"Metrics\":[\"cpu\",\"ram\",\"cputemp\"]}");Watch("cpu-strip",2500);using(Process.Start(new ProcessStartInfo(exe){UseShellExecute=false})){}var dash=Top("QuietMetrics",5000);Thread.Sleep(2500);Shot("cpu-dashboard",System.Windows.Forms.Screen.PrimaryScreen.Bounds);string shown=Words(dash);Console.WriteLine("DASHBOARD "+shown);Require(shown.Contains("61 °C · CPU package"),"the service's temperature is shown");
            run=false;feed.Join();Thread.Sleep(10500);shown=Words(dash);Require(!shown.Contains("61 °C")&&shown.Contains("N/A · turn on"),"a stopped service leaves no old temperature");Stop();
        }
    }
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
        long first=clock.ElapsedMilliseconds;int samples=0,hidden=0;var boxes=new List<string>();var trays=new List<int>();
        for(;samples<50;samples++){if(strip==IntPtr.Zero||!IsWindowVisible(strip))hidden++;else{string b=Show(Box(strip));if(boxes.Count==0||boxes[boxes.Count-1]!=b){boxes.Add(b);trays.Add(Tray().Left);}}Thread.Sleep(80);}
        Console.WriteLine("CASE "+name+" first "+first+"ms hidden "+hidden+"/"+samples+" boxes "+string.Join(" | ",boxes)+" notification area "+string.Join(" | ",trays));
        var bar=Box(FindWindow("Shell_TrayWnd",null));Shot(name,bar);
        using(var p=Process.Start(new ProcessStartInfo(exe,"--exit"){UseShellExecute=false}))p.WaitForExit(5000);
        clock.Restart();
        var lefts=boxes.Select(x=>int.Parse(x.Split(',')[0])).ToArray();if(hidden>0||lefts.Length==0||Enumerable.Range(1,Math.Max(0,lefts.Length-1)).Any(i=>!Explained(lefts[i]-lefts[0],trays[i]-trays[0])))Require(false,name+": the strip must be visible and still");while(Process.GetProcessesByName("QuietMetrics").Length>0&&clock.ElapsedMilliseconds<5000)Thread.Sleep(50);
        string log=Path.Combine(folder,"errors.log");if(File.Exists(log)){Console.WriteLine("ERRORS "+File.ReadAllText(log));File.Delete(log);}
    }
    static int Main(string[] args){
        SetProcessDpiAwarenessContext(new IntPtr(-4));exe=Path.GetFullPath(args[0]);folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QuietMetrics");settings=Path.Combine(folder,"settings.json");
        IntPtr bar=FindWindow("Shell_TrayWnd",null);Console.WriteLine("OS "+Environment.OSVersion+" interactive "+Environment.UserInteractive+" session "+Process.GetCurrentProcess().SessionId+" explorer "+Process.GetProcessesByName("explorer").Length+" screen "+Show(System.Windows.Forms.Screen.PrimaryScreen.Bounds));
        Shot("screen",System.Windows.Forms.Screen.PrimaryScreen.Bounds);if(bar==IntPtr.Zero){Console.WriteLine("NO TASKBAR");return 0;}
        Taskbar(bar);
        Resolution(1920,1080);string part=args[2];
        if(part=="dynamic")Dynamic();else if(part=="settings")SettingsRun();else if(part=="update")Update();else if(part=="cpu")Cpu();
        else{var cases=File.ReadAllLines(args[1]).Where(x=>x.Contains("|")).ToArray();foreach(var line in cases){int cut=line.IndexOf('|');Case(line.Substring(0,cut).Trim(),line.Substring(cut+1).Trim());}
            Resolution(1366,768);foreach(var line in cases){int cut=line.IndexOf('|');Case(line.Substring(0,cut).Trim()+"-small",line.Substring(cut+1).Trim());}Resolution(1920,1080);
            foreach(int scale in new[]{125,150,200}){Scale(scale);foreach(var line in cases.Where(x=>x.StartsWith("default")||x.StartsWith("big-text"))){int cut=line.IndexOf('|');Case(line.Substring(0,cut).Trim()+"-"+scale,line.Substring(cut+1).Trim());}}}
        Console.WriteLine(failures+" failures");return failures==0?0:1;
    }
}
