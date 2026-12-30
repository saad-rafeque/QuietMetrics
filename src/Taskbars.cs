using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace QuietMetrics {
internal sealed class TaskbarSpace {
    internal const int MaximumAge=2500;
    public IntPtr Handle;
    public Rectangle Bounds;
    public string Screen;
    public float Scale;
    public bool Vertical;
    public List<Rectangle> Gaps=new List<Rectangle>();
    internal long Stamp;
    internal volatile bool Invalidated;
    public bool IsFresh {get{return FreshAt(Native.Now);}}
    internal bool FreshAt(long now){return !Invalidated&&Stamp>0&&now>=Stamp&&now-Stamp<=MaximumAge;}
}

// Lifted: the taskbar is above every normal window because Start or Search is open.
internal enum StripState {Clear,Checking,Blocked,Lifted}
internal sealed class TaskbarLocator : IDisposable {
    const int PollInterval=500,ScanInterval=1000,MinimumScanInterval=250;
    readonly object gate=new object();
    readonly AutoResetEvent scanSignal=new AutoResetEvent(false);
    readonly System.Threading.Timer timer;
    readonly Thread worker;
    readonly uint ownProcess=CollisionNative.CurrentProcessId();
    readonly CollisionNative.WinEventProc eventCallback;
    GCHandle callbackRoot;
    IntPtr eventHook,foregroundHook;
    internal event Action ForegroundChanged;
    int pollBusy,revision;
    bool scanning,refreshRequested=true,allowFullscreen;
    volatile bool disposed,paused;
    long lastAttempt,nextErrorLog;
    CollisionScene scene;
    internal volatile TaskbarSpace[] Spaces=new TaskbarSpace[0];

    // This is a native-only guard on the UI thread. Accessibility always remains
    // on the bounded worker, so a slow Explorer provider cannot hang rendering.
    internal StripState CheckPlace(TaskbarSpace space,Rectangle target,IntPtr strip,out bool raise){
        raise=false;bool allow;CollisionScene expected;lock(gate){if(disposed||paused)return StripState.Blocked;allow=allowFullscreen;expected=scene;}
        try{
            var observed=CollisionScene.Capture(ownProcess,allow);
            bool changed=expected==null||!expected.SameGeometry(observed);
            if(changed){lock(gate){if(disposed||paused)return StripState.Blocked;scene=observed;refreshRequested=true;InvalidateLocked();}ChangeTimer(0);}
            var bar=observed.Bars.FirstOrDefault(x=>x.Handle==space.Handle);
            if(bar==null||!bar.Bounds.Contains(target))return StripState.Blocked;
            if(observed.TopLevelWindows.Any(x=>x.Handle==bar.Handle&&x.Order<0))return StripState.Lifted;
            int padding=(int)Math.Ceiling(8*bar.Scale);var expanded=target;expanded.Inflate(padding,padding);
            if(bar.Obstacles.Any(x=>CollisionGeometry.Intersects(expanded,x)))return StripState.Blocked;
            raise=CollisionGeometry.IsAbove(space.Handle,strip,observed.TopLevelWindows);
            // No free area at all usually means that the taskbar could not be read just now.
            if(changed||!space.IsFresh||bar.Bounds!=space.Bounds||space.Gaps.Count==0)return StripState.Checking;
            return space.Gaps.Any(x=>x.Contains(target))?StripState.Clear:StripState.Blocked;
        }catch(Exception ex){RequestRefresh();LogLimited(ex);return StripState.Blocked;}
    }

    internal bool AllowFullscreen {
        get{lock(gate)return allowFullscreen;}
        set{
            bool schedule;
            lock(gate){if(disposed||allowFullscreen==value)return;allowFullscreen=value;refreshRequested=true;InvalidateLocked();schedule=!paused&&worker!=null;}
            if(schedule)ChangeTimer(0);
        }
    }

    public TaskbarLocator(bool start=true){
        timer=new System.Threading.Timer(Poll,null,Timeout.Infinite,PollInterval);
        if(!start)return;
        // Out-of-context hooks use the application's existing UI message loop.
        // The periodic fallback also works in diagnostics without that loop.
        eventCallback=OnWindowEvent;callbackRoot=GCHandle.Alloc(eventCallback);
        eventHook=CollisionNative.SetWinEventHook(0x8000,0x800b,IntPtr.Zero,eventCallback,0,0,2);
        foregroundHook=CollisionNative.SetWinEventHook(3,3,IntPtr.Zero,eventCallback,0,0,2);
        worker=new Thread(ScanLoop){IsBackground=true,Name="QuietMetrics taskbar scan"};
        worker.SetApartmentState(ApartmentState.MTA);worker.Start();
        timer.Change(0,PollInterval);
    }
    internal void RequestRefresh(){
        bool schedule;
        lock(gate){if(disposed||paused)return;schedule=!refreshRequested;refreshRequested=true;InvalidateLocked();}
        if(schedule)ChangeTimer(0);
    }
    internal void SetPaused(bool value){
        lock(gate){if(disposed)return;paused=value;refreshRequested=true;InvalidateLocked();}
        ChangeTimer(value?Timeout.Infinite:0);
    }
    void ChangeTimer(int due){try{timer.Change(due,PollInterval);}catch(ObjectDisposedException){}}
    void InvalidateLocked(){revision++;foreach(var space in Spaces)space.Invalidated=true;}

    void OnWindowEvent(IntPtr hook,uint kind,IntPtr hwnd,int objectId,int childId,uint thread,uint time){
        if(kind==3){var changed=ForegroundChanged;if(!disposed&&!paused&&changed!=null)changed();return;}
        if(disposed||paused||hwnd==IntPtr.Zero||!CollisionGeometry.IsLayoutEvent(kind))return;
        try {
            var current=Spaces;IntPtr root=CollisionNative.GetAncestor(hwnd,2);
            bool relevant=current.Any(x=>x.Handle==hwnd||x.Handle==root);
            if(!relevant){
                CollisionScene observed;lock(gate)observed=scene;
                relevant=observed!=null&&observed.Windows.Any(x=>x.Handle==hwnd);
                if(!relevant){Native.Rect rect;if(Native.GetWindowRect(hwnd,out rect))relevant=current.Any(x=>CollisionGeometry.Intersects(x.Bounds,rect.Box));}
            }
            if(relevant){
                // A shell can emit show/reorder events for unchanged visual
                // children every frame. Schedule a scan without starving its
                // publication; native changes are invalidated by Poll/CanPlace.
                bool schedule;lock(gate){if(disposed||paused)return;schedule=!refreshRequested;refreshRequested=true;}
                if(schedule)ChangeTimer(0);
            }
        }catch(Exception ex){LogLimited(ex);}
    }
    void Poll(object state){
        if(disposed||paused||Interlocked.Exchange(ref pollBusy,1)!=0)return;
        try {
            bool allow;lock(gate)allow=allowFullscreen;
            var observed=CollisionScene.Capture(ownProcess,allow);bool signal=false;
            lock(gate){
                if(disposed||paused||allow!=allowFullscreen)return;
                if(scene==null||!scene.SameGeometry(observed)){scene=observed;refreshRequested=true;InvalidateLocked();}
                long elapsed=Native.Now-lastAttempt;
                if(!scanning&&worker!=null&&((refreshRequested&&elapsed>=MinimumScanInterval)||elapsed>=ScanInterval)){
                    scanning=true;refreshRequested=false;signal=true;
                }
            }
            if(signal)SignalScan();
        }catch(Exception ex){lock(gate){InvalidateLocked();refreshRequested=true;}LogLimited(ex);}
        finally{Interlocked.Exchange(ref pollBusy,0);}
    }
    void SignalScan(){try{scanSignal.Set();}catch(ObjectDisposedException){}}
    void ScanLoop(){
        try {
            while(true){
                scanSignal.WaitOne();
                CollisionScene observed;int epoch;long started;bool allow;
                lock(gate){if(disposed)return;if(paused){scanning=false;continue;}observed=scene;epoch=revision;started=lastAttempt=Native.Now;allow=allowFullscreen;}
                try {
                    if(observed==null||observed.AllowFullscreen!=allow)continue;
                    var spaces=new List<TaskbarSpace>();
                    foreach(var bar in observed.Bars){
                        var space=new TaskbarSpace{Handle=bar.Handle,Bounds=bar.Bounds,Screen=bar.Screen,Scale=bar.Scale,Vertical=bar.Vertical,Stamp=started};
                        List<Rectangle> controls;
                        // Partial or failed accessibility scans produce no usable gaps.
                        if(TryReadControls(bar,out controls)){
                            controls.AddRange(bar.Obstacles);
                            if(bar.Tray.HasValue)controls.Add(bar.Tray.Value);
                            int first=(int)Math.Ceiling(52*bar.Scale),last=(int)Math.Ceiling((bar.Vertical?180:220)*bar.Scale);
                            controls.Add(bar.Vertical?new Rectangle(bar.Bounds.Left,bar.Bounds.Top,bar.Bounds.Width,first):new Rectangle(bar.Bounds.Left,bar.Bounds.Top,first,bar.Bounds.Height));
                            if(!bar.Tray.HasValue)controls.Add(bar.Vertical?new Rectangle(bar.Bounds.Left,bar.Bounds.Bottom-last,bar.Bounds.Width,last):new Rectangle(bar.Bounds.Right-last,bar.Bounds.Top,last,bar.Bounds.Height));
                            space.Gaps=CollisionGeometry.Gaps(bar.Bounds,bar.Vertical,controls,(int)Math.Ceiling(8*bar.Scale));
                        }
                        spaces.Add(space);
                    }
                    // Native obstacles may change while an accessibility request is in flight.
                    var after=CollisionScene.Capture(ownProcess,allow);
                    lock(gate){
                        if(disposed||paused||allow!=allowFullscreen)continue;
                        if(!observed.SameGeometry(after)){scene=after;refreshRequested=true;InvalidateLocked();}
                        else if(epoch==revision&&Native.Now-started<=TaskbarSpace.MaximumAge)Spaces=spaces.ToArray();
                    }
                }catch(Exception ex){lock(gate){InvalidateLocked();}LogLimited(ex);}
                finally{lock(gate)scanning=false;}
            }
        }finally{scanSignal.Dispose();}
    }
    static bool TryReadControls(CollisionBar bar,out List<Rectangle> occupied){
        occupied=new List<Rectangle>();
        try {
            var element=AutomationElement.FromHandle(bar.Handle);if(element==null)return false;
            var condition=new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.CheckBox),new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.RadioButton),new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.MenuItem));
            var cache=new CacheRequest{AutomationElementMode=AutomationElementMode.None,TreeScope=TreeScope.Element};
            cache.Add(AutomationElement.BoundingRectangleProperty);cache.Add(AutomationElement.IsOffscreenProperty);
            AutomationElementCollection children;using(cache.Activate())children=element.FindAll(TreeScope.Descendants,condition);
            foreach(AutomationElement child in children){
                if(child.Cached.IsOffscreen)continue;
                var r=child.Cached.BoundingRectangle;if(r.IsEmpty||r.Width<=0||r.Height<=0)continue;
                if(double.IsNaN(r.X)||double.IsNaN(r.Y)||double.IsInfinity(r.X)||double.IsInfinity(r.Y)||double.IsInfinity(r.Right)||double.IsInfinity(r.Bottom))return false;
                var box=Rectangle.Intersect(bar.Bounds,Rectangle.FromLTRB((int)Math.Floor(r.Left),(int)Math.Floor(r.Top),(int)Math.Ceiling(r.Right),(int)Math.Ceiling(r.Bottom)));
                if(box.Width>0&&box.Height>0)occupied.Add(box);
            }
            return occupied.Count>0;
        }catch(ElementNotAvailableException){return false;}
        catch(COMException){return false;}
        catch(InvalidOperationException){return false;}
    }
    void LogLimited(Exception ex){lock(gate){if(disposed||Native.Now<nextErrorLog)return;nextErrorLog=Native.Now+60000;}Config.Log(ex);}
    internal static bool Fullscreen(Screen screen){
        IntPtr hwnd=Native.GetForegroundWindow();string cls=Native.ClassName(hwnd);
        if(cls=="Progman"||cls=="WorkerW"||cls=="Shell_TrayWnd"||cls=="Shell_SecondaryTrayWnd"||CollisionNative.ShellSurface(hwnd,cls))return false;
        if(CollisionGeometry.IsMaximizedNotFullscreen(CollisionNative.IsZoomed(hwnd),CollisionNative.Style(hwnd),cls))return false;
        Native.Rect r;if(Native.DwmGetWindowAttribute(hwnd,9,out r,Marshal.SizeOf(typeof(Native.Rect)))!=0&&!Native.GetWindowRect(hwnd,out r))return false;
        Rectangle b=screen.Bounds;return r.Left<=b.Left&&r.Top<=b.Top&&r.Right>=b.Right&&r.Bottom>=b.Bottom;
    }
    public void Dispose(){
        lock(gate){if(disposed)return;disposed=true;InvalidateLocked();}
        timer.Dispose();
        if(eventHook!=IntPtr.Zero){CollisionNative.UnhookWinEvent(eventHook);eventHook=IntPtr.Zero;}
        if(foregroundHook!=IntPtr.Zero){CollisionNative.UnhookWinEvent(foregroundHook);foregroundHook=IntPtr.Zero;}
        if(callbackRoot.IsAllocated)callbackRoot.Free();
        if(worker==null)scanSignal.Dispose();else SignalScan();
        // A stalled provider owns at most one background worker; shutdown does not wait.
    }
}
}
