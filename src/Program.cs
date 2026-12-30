using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Net.NetworkInformation;

namespace QuietMetrics {
internal static class Program {
    [STAThread] static int Main(string[] args) {
        if(args.Contains("--self-test"))return Checks.Run();
        if(args.Contains("--ui-test"))return UiChecks.Run();
        if(args.Contains("--exit")){try{using(var quit=EventWaitHandle.OpenExisting(@"Local\QuietMetrics-Quit-"+Environment.UserName))quit.Set();}catch(WaitHandleCannotBeOpenedException){}return 0;}
        if(args.Contains("--diagnose"))return Checks.Diagnose();
        if(args.Contains("--update"))return Updater.Run();
        int marker=Array.IndexOf(args,"--after-update"),previous;bool updated=marker>=0;
        // The replaced copy still owns the single-instance lock until it has closed.
        if(updated&&marker+1<args.Length&&int.TryParse(args[marker+1],out previous)){try{using(var process=Process.GetProcessById(previous))process.WaitForExit(15000);}catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}}
        bool owner;
        using(var mutex=new Mutex(true,@"Local\QuietMetrics-"+Environment.UserName,out owner)) {
            if(!owner){try{using(var wake=EventWaitHandle.OpenExisting(@"Local\QuietMetrics-Wake-"+Environment.UserName))wake.Set();}catch(WaitHandleCannotBeOpenedException){}return 0;}
            try {Native.SetProcessDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){}
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException+=delegate(object sender,ThreadExceptionEventArgs e){Config.Log(e.Exception);};
            try{var app=new System.Windows.Application{ShutdownMode=System.Windows.ShutdownMode.OnExplicitShutdown};app.DispatcherUnhandledException+=delegate(object sender,System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e){Config.Log(e.Exception);e.Handled=true;};using(var context=new MonitorContext(args.Contains("--background"),false,updated)){context.ThreadExit+=delegate{app.Shutdown();};app.Run();}}
            catch(Exception ex){Config.Log(ex);MessageBox.Show("QuietMetrics could not start.\n\n"+ex.Message,"QuietMetrics",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
        }
        return 0;
    }
}
internal sealed class MonitorContext : ApplicationContext {
    internal Preferences Preferences;
    internal Snapshot Latest=new Snapshot();
    internal readonly Queue<Snapshot> History=new Queue<Snapshot>();
    internal readonly Icon AppIcon=AppBrand.NewIcon();
    readonly NotifyIcon tray;
    readonly Form dispatcher=new Form();
    readonly Sampler sampler;
    readonly TaskbarLocator locator;
    readonly System.Windows.Forms.Timer uiTimer=new System.Windows.Forms.Timer();
    readonly List<TaskbarForm> bars=new List<TaskbarForm>();
    readonly EventWaitHandle wake,quit;
    Dashboard dashboard;
    SettingsForm settings;
    volatile bool closing,suspended,locked;
    bool first=true,background,lastFresh;
    int refreshDesktop;
    int uiTicks;
    readonly bool testing;
    ReleaseInfo availableUpdate;long nextUpdateCheck=Native.Now+60000;int updateBusy;
    public MonitorContext(bool background,bool testing=false,bool updated=false) {
        this.testing=testing;
        this.background=background;Theme.Read();Preferences=Config.Load();Preferences.StartWithWindows=Config.StartupEnabled();
        var handle=dispatcher.Handle;
        tray=new NotifyIcon{Icon=AppIcon,Text="QuietMetrics · click for live stats",ContextMenuStrip=MakeMenu(),Visible=!testing};
        tray.MouseClick+=delegate(object s,MouseEventArgs e){if(e.Button==MouseButtons.Left)ShowDashboard(null);};
        tray.BalloonTipClicked+=delegate{if(availableUpdate!=null)InstallUpdate();};
        wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\QuietMetrics-Wake-"+Environment.UserName);
        quit=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\QuietMetrics-Quit-"+Environment.UserName);
        sampler=new Sampler(Preferences);if(!testing)sampler.Start();locator=new TaskbarLocator(!testing);
        // Clicking the taskbar raises it over the strip; put the strip back at once.
        locator.ForegroundChanged+=delegate{if(!first)UpdateUi(null,EventArgs.Empty);};
        if(!testing){SystemEvents.PowerModeChanged+=PowerChanged;SystemEvents.SessionSwitch+=SessionChanged;SystemEvents.DisplaySettingsChanged+=DisplayChanged;NetworkChange.NetworkAddressChanged+=NetworkChanged;}
        uiTimer.Interval=250;uiTimer.Tick+=UpdateUi;if(!testing)uiTimer.Start();
        if(!testing)dispatcher.BeginInvoke((Action)delegate { if(!background)ShowDashboard(null); first=false; if(updated)Notify("QuietMetrics "+Updater.Current+" is installed.");Updater.RemovePrevious(Application.ExecutablePath); });
    }
    void PowerChanged(object sender,PowerModeChangedEventArgs e){if(closing||e.Mode==PowerModes.StatusChange)return;suspended=e.Mode==PowerModes.Suspend;ApplyPause();}
    void SessionChanged(object sender,SessionSwitchEventArgs e){if(closing)return;if(e.Reason==SessionSwitchReason.SessionLock||e.Reason==SessionSwitchReason.RemoteDisconnect||e.Reason==SessionSwitchReason.ConsoleDisconnect)locked=true;else if(e.Reason==SessionSwitchReason.SessionUnlock||e.Reason==SessionSwitchReason.RemoteConnect||e.Reason==SessionSwitchReason.ConsoleConnect)locked=false;else return;ApplyPause();}
    void ApplyPause(){sampler.SetPaused(suspended||locked);locator.SetPaused(suspended||locked);Interlocked.Exchange(ref refreshDesktop,1);}
    void DisplayChanged(object sender,EventArgs e){if(!closing)Interlocked.Exchange(ref refreshDesktop,1);}
    void NetworkChanged(object sender,EventArgs e){if(!closing)sampler.InvalidateNetwork();}
    void UpdateUi(object sender,EventArgs e) {
        if(closing||testing)return;
        if(quit.WaitOne(0)){ExitThread();return;}
        if(Interlocked.Exchange(ref refreshDesktop,0)!=0){History.Clear();locator.RequestRefresh();if(dashboard!=null&&dashboard.Visible)dashboard.PlaceNear(null);}
        if(suspended||locked){foreach(var bar in bars)bar.Hide();uiTimer.Interval=1000;return;}
        uiTimer.Interval=250;if(Preferences.CheckForUpdates&&Native.Now>=nextUpdateCheck)CheckForUpdate(false);
        locator.AllowFullscreen=!Preferences.HideFullscreen;
        if(first){first=false;if(!background)ShowDashboard(null);}
        if(wake.WaitOne(0))ShowDashboard(null);
        if(uiTicks++%20==0 && Theme.Read()){if(dashboard!=null)dashboard.ReTheme();if(settings!=null&&!settings.IsDisposed)settings.ReTheme();}
        sampler.DetailsOpen=dashboard!=null&&dashboard.Visible&&dashboard.WindowState!=System.Windows.WindowState.Minimized;
        var next=sampler.Latest;bool newSample=!ReferenceEquals(next,Latest),fresh=next.Fresh;
        if(newSample){if(next.Generation!=Latest.Generation)History.Clear();Latest=next;History.Enqueue(next);while(History.Count>60)History.Dequeue();}
        if((newSample||fresh!=lastFresh)&&dashboard!=null&&dashboard.Visible)dashboard.RefreshSample();lastFresh=fresh;
        var spaces=locator.Spaces;
        var primary=Screen.PrimaryScreen;string primaryName=primary==null?null:primary.DeviceName;bool selectedAvailable=spaces.Any(x=>Preferences.Screens.Contains(x.Screen));
        var desired=spaces.Where(x=>!selectedAvailable?x.Screen==primaryName:Preferences.Screens.Contains(x.Screen)).ToArray();
        foreach(var removed in bars.Where(x=>!desired.Any(s=>s.Screen==x.Device)).ToArray()){Config.Log(new Exception("TRACE removed, spaces "+spaces.Length));removed.Close();removed.Dispose();bars.Remove(removed);}
        foreach(var space in desired){var bar=bars.FirstOrDefault(x=>x.Device==space.Screen);if(bar==null){bar=new TaskbarForm(this,space.Screen);bars.Add(bar);}bar.UpdateSample(Latest,Preferences,space);}
        if(newSample||!fresh){string title="QuietMetrics · CPU "+Catalog.Value("cpu",Latest,Preferences)+" · RAM "+Catalog.Value("ram",Latest,Preferences);if(tray.Text!=title)tray.Text=title;}
    }
    internal ContextMenuStrip MakeMenu(){
        var menu=new ContextMenuStrip();menu.Items.Add("Open dashboard",null,delegate{ShowDashboard(null);});menu.Items.Add("Settings…",null,delegate{ShowSettings();});menu.Items.Add("Task Manager",null,delegate{OpenTaskManager();});var update=menu.Items.Add("Check for updates",null,delegate{if(availableUpdate!=null)InstallUpdate();else CheckForUpdate(true);});menu.Opening+=delegate{update.Text=availableUpdate==null?"Check for updates":"Install update "+availableUpdate.Version+"…";};menu.Items.Add(new ToolStripSeparator());menu.Items.Add("Exit QuietMetrics",null,delegate{ExitThread();});return menu;
    }
    void Notify(string text){if(!closing&&!testing)tray.ShowBalloonTip(10000,"QuietMetrics",text,ToolTipIcon.Info);}
    // Network and disk work stays off the UI thread; results come back to it.
    void UpdateWork(Func<Action> work,Action<Exception> failed){
        if(testing||Interlocked.CompareExchange(ref updateBusy,1,0)!=0)return;
        ThreadPool.QueueUserWorkItem(delegate{
            Action finish;try{finish=work();}catch(Exception ex){Config.Log(ex);finish=()=>failed(ex);}
            try{dispatcher.BeginInvoke((Action)delegate{Interlocked.Exchange(ref updateBusy,0);if(!closing)finish();});}catch(InvalidOperationException){}
        });
    }
    void CheckForUpdate(bool asked){
        nextUpdateCheck=Native.Now+24*3600000L;
        UpdateWork(()=>{var found=Updater.Check();return()=>{availableUpdate=found;if(found!=null)Notify("Version "+found.Version+" is available. Click here to install it.");else if(asked)Notify("QuietMetrics "+Updater.Current+" is up to date.");};},
            ex=>{nextUpdateCheck=Native.Now+3600000L;if(asked)Notify("Could not check for updates: "+ex.Message);});
    }
    void InstallUpdate(){
        var release=availableUpdate;if(release==null)return;
        if(MessageBox.Show("Install QuietMetrics "+release.Version+"?\n\nIt will be downloaded from GitHub and checked. QuietMetrics then restarts. Your settings are kept.","QuietMetrics update",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
        string executable=Application.ExecutablePath;
        UpdateWork(()=>{Updater.Install(release,executable);return()=>{availableUpdate=null;int id;using(var current=Process.GetCurrentProcess())id=current.Id;Process.Start(new ProcessStartInfo(executable,"--background --after-update "+id){UseShellExecute=false}).Dispose();ExitThread();};},
            ex=>{if(MessageBox.Show("The update was not installed. Your current version still works.\n\n"+ex.Message+"\n\nOpen the download page instead?","QuietMetrics update",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes)using(Process.Start(Updater.ReleasesPage)){}});
    }
    internal void RefreshTaskbars(){locator.RequestRefresh();}
    internal StripState CheckStrip(TaskbarSpace space,Rectangle target,IntPtr strip,out bool raise){return locator.CheckPlace(space,target,strip,out raise);}
    internal void ShowDashboard(Form anchor){if(dashboard==null||dashboard.IsDisposed)dashboard=new Dashboard(this);dashboard.OpenNear(anchor);sampler.DetailsOpen=true;}
    internal void ShowSettings(){if(settings==null||settings.IsDisposed)settings=new SettingsForm(this);settings.Show();settings.Activate();}
    internal void OpenTaskManager(){
        try {
            var taskManager = Path.Combine(Environment.SystemDirectory, "Taskmgr.exe");
            Process.Start(new ProcessStartInfo(taskManager) { UseShellExecute = false });
        } catch(Exception ex) { MessageBox.Show(ex.Message,"Could not open Task Manager"); }
    }
    internal void SavePreferences(Preferences p){
        p=p.Copy();p.Normalize();bool was=Config.StartupEnabled();
        if(was!=p.StartWithWindows)Config.Startup(p.StartWithWindows);
        try{Config.Save(p);}catch{if(was!=p.StartWithWindows)Config.Startup(was);throw;}
        Preferences=p.Copy();sampler.Preferences=p.Copy();UpdateUi(null,EventArgs.Empty);if(dashboard!=null)dashboard.RefreshSample();
    }
    internal void PreviewPreferences(Preferences p){if(closing)return;Preferences=p.Copy();sampler.Preferences=p.Copy();UpdateUi(null,EventArgs.Empty);if(dashboard!=null)dashboard.RefreshSample();}
    protected override void ExitThreadCore(){if(closing)return;closing=true;uiTimer.Stop();tray.Visible=false;foreach(var bar in bars)bar.Dispose();if(dashboard!=null)dashboard.Dispose();if(settings!=null)settings.Dispose();base.ExitThreadCore();}
    protected override void Dispose(bool disposing){if(disposing){closing=true;if(!testing){SystemEvents.PowerModeChanged-=PowerChanged;SystemEvents.SessionSwitch-=SessionChanged;SystemEvents.DisplaySettingsChanged-=DisplayChanged;NetworkChange.NetworkAddressChanged-=NetworkChanged;}uiTimer.Dispose();sampler.Dispose();locator.Dispose();wake.Dispose();quit.Dispose();if(tray.ContextMenuStrip!=null)tray.ContextMenuStrip.Dispose();tray.Dispose();dispatcher.Dispose();AppIcon.Dispose();}base.Dispose(disposing);}
}
}
