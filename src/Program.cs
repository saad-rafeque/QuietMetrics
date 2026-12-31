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
        // Kept apart, so the service never loads the desktop libraries.
        if(args.Contains("--cpu-service"))return CpuService.Start();
        if(args.Contains("--cpu-setup"))return CpuSetup.Install();
        if(args.Contains("--cpu-remove"))return CpuSetup.Remove();
        return Desktop(args);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] static int Desktop(string[] args) {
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
    ReleaseInfo availableUpdate;Notice notice;long nextUpdateCheck=Native.Now+15000,nextReminder;int updateBusy;
    internal ReleaseInfo AvailableUpdate {get{return availableUpdate;}}
    internal UpdateState UpdateState {get;private set;}
    internal string UpdateError {get;private set;}
    internal event Action UpdateChanged;
    long updateStateEnds=long.MaxValue;bool askedInMenu,askedInPanel;
    // An answer shows for a while, then the button offers the next check.
    internal void ShowUpdateState(UpdateState state,ReleaseInfo found){
        availableUpdate=found;UpdateState=state;updateStateEnds=state==UpdateState.Current||state==UpdateState.Failed?Native.Now+10000:long.MaxValue;var changed=UpdateChanged;if(changed!=null)changed();
    }
    public MonitorContext(bool background,bool testing=false,bool updated=false) {
        this.testing=testing;
        this.background=background;Theme.Read();Preferences=Config.Load();Preferences.StartWithWindows=Config.StartupEnabled();
        var handle=dispatcher.Handle;
        tray=new NotifyIcon{Icon=AppIcon,Text="QuietMetrics · click for live stats",ContextMenuStrip=MakeMenu(),Visible=!testing};
        tray.MouseClick+=delegate(object s,MouseEventArgs e){if(e.Button==MouseButtons.Left)ShowDashboard(null);};
        wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\QuietMetrics-Wake-"+Environment.UserName);
        quit=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\QuietMetrics-Quit-"+Environment.UserName);
        sampler=new Sampler(Preferences);if(!testing)sampler.Start();locator=new TaskbarLocator(!testing);
        // Clicking the taskbar raises it over the strip; put the strip back at once.
        locator.ForegroundChanged+=delegate{if(!first)UpdateUi(null,EventArgs.Empty);};
        if(!testing){SystemEvents.PowerModeChanged+=PowerChanged;SystemEvents.SessionSwitch+=SessionChanged;SystemEvents.DisplaySettingsChanged+=DisplayChanged;NetworkChange.NetworkAddressChanged+=NetworkChanged;}
        uiTimer.Interval=250;uiTimer.Tick+=UpdateUi;if(!testing)uiTimer.Start();
        if(!testing)dispatcher.BeginInvoke((Action)delegate { if(!background)ShowDashboard(null); first=false; if(updated)Notify("Update installed","QuietMetrics "+Updater.Current+" is running.");Updater.RemovePrevious(Application.ExecutablePath); });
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
        uiTimer.Interval=250;if(Native.Now>=updateStateEnds)ShowUpdateState(UpdateState.Idle,availableUpdate);if(Preferences.CheckForUpdates&&Native.Now>=nextUpdateCheck)CheckForUpdate();
        if(availableUpdate!=null&&Preferences.CheckForUpdates&&Native.Now>=nextReminder)OfferUpdate();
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
        foreach(var removed in bars.Where(x=>!desired.Any(s=>s.Screen==x.Device)).ToArray()){removed.Close();removed.Dispose();bars.Remove(removed);}
        foreach(var space in desired){var bar=bars.FirstOrDefault(x=>x.Device==space.Screen);if(bar==null){bar=new TaskbarForm(this,space.Screen);bars.Add(bar);}bar.UpdateSample(Latest,Preferences,space);}
        if(newSample||!fresh){string title="QuietMetrics · CPU "+Catalog.Value("cpu",Latest,Preferences)+" · RAM "+Catalog.Value("ram",Latest,Preferences);if(tray.Text!=title)tray.Text=title;}
    }
    internal ContextMenuStrip MakeMenu(){
        var menu=new ContextMenuStrip();menu.Items.Add("Open dashboard",null,delegate{ShowDashboard(null);});menu.Items.Add("Settings…",null,delegate{ShowSettings();});menu.Items.Add("Task Manager",null,delegate{OpenTaskManager();});var update=menu.Items.Add("Check for updates",null,delegate{if(availableUpdate!=null)InstallUpdate();else{askedInMenu=true;CheckForUpdate();}});menu.Opening+=delegate{update.Text=availableUpdate==null?"Check for updates":"Install update "+availableUpdate.Version+"";};menu.Items.Add(new ToolStripSeparator());menu.Items.Add("Exit QuietMetrics",null,delegate{ExitThread();});return menu;
    }
    void Tell(string title,string text,string action,Action accept,Action dismiss,int seconds){
        if(closing||testing)return;if(notice!=null&&!notice.IsDisposed)notice.Dispose();
        notice=new Notice(title,text,action,accept,dismiss,seconds);notice.Open();
    }
    void Notify(string title,string text){Tell(title,text,null,null,null,10);}
    // Stays until it is answered. "Later" brings it back in three days or at the next start.
    void OfferUpdate(){
        if(!Notice.Welcome){nextReminder=Native.Now+60000;return;}
        nextReminder=long.MaxValue;var release=availableUpdate;
        Tell("QuietMetrics "+release.Version+" is available","Installs in a few seconds and restarts QuietMetrics. Your settings are kept.","Install now",InstallUpdate,delegate{nextReminder=Native.Now+3*24*3600000L;},0);
    }
    // Network and disk work stays off the UI thread; results come back to it.
    bool UpdateWork(Func<Action> work,Action<Exception> failed){
        if(testing||Interlocked.CompareExchange(ref updateBusy,1,0)!=0)return false;
        Background(work,failed,delegate{Interlocked.Exchange(ref updateBusy,0);});return true;
    }
    void Background(Func<Action> work,Action<Exception> failed,Action done){
        ThreadPool.QueueUserWorkItem(delegate{
            Action finish;try{finish=work();}catch(Exception ex){Config.Log(ex);finish=()=>failed(ex);}
            try{dispatcher.BeginInvoke((Action)delegate{done();if(!closing)finish();});}catch(InvalidOperationException){}
        });
    }
    // From the button in the dashboard or settings, which shows the answer itself.
    internal void CheckNow(){if(testing||UpdateState==UpdateState.Installing)return;askedInPanel=true;ShowUpdateState(UpdateState.Checking,null);CheckForUpdate();}
    // A request made while a check is already running gets that check's answer.
    void CheckForUpdate(){
        if(UpdateState==UpdateState.Installing){askedInMenu=askedInPanel=false;return;}
        nextUpdateCheck=Native.Now+6*3600000L;
        UpdateWork(()=>{var found=Updater.Check();return()=>{
            bool menu=askedInMenu,panel=askedInPanel;askedInMenu=askedInPanel=false;bool fresh=found!=null&&(availableUpdate==null||found.Version.CompareTo(availableUpdate.Version)!=0);
            if(panel)nextReminder=Native.Now+3*24*3600000L;else if(fresh)nextReminder=0;
            ShowUpdateState(panel&&found==null?UpdateState.Current:UpdateState.Idle,found);
            if(menu&&found!=null)OfferUpdate();else if(menu)Notify("No update needed","QuietMetrics "+Updater.Current+" is the newest version.");
        };},
            ex=>{bool menu=askedInMenu,panel=askedInPanel;askedInMenu=askedInPanel=false;nextUpdateCheck=Native.Now+3600000L;UpdateError=ex.Message;if(panel)ShowUpdateState(UpdateState.Failed,availableUpdate);if(menu)Notify("Could not check for updates",ex.Message);});
    }
    internal void InstallUpdate(){
        var release=availableUpdate;if(release==null||testing||updateBusy!=0)return;ShowUpdateState(UpdateState.Installing,release);
        Tell("Installing "+release.Version+"…","Downloading from GitHub and checking the file.",null,null,null,60);
        string executable=Application.ExecutablePath;
        UpdateWork(()=>{Updater.Install(release,executable);return()=>{availableUpdate=null;int id;using(var current=Process.GetCurrentProcess())id=current.Id;Process.Start(new ProcessStartInfo(executable,"--background --after-update "+id){UseShellExecute=false}).Dispose();ExitThread();};},
            ex=>{ShowUpdateState(UpdateState.Idle,release);if(notice!=null)notice.Dispose();if(MessageBox.Show("The update was not installed. Your current version still works.\n\n"+ex.Message+"\n\nOpen the download page instead?","QuietMetrics update",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes)OpenPage(Updater.ReleasesPage);});
    }
    bool cpuBusy;
    // Offered when CPU temperature is wanted and nothing on this PC supplies it.
    internal void SetUpCpu(){
        if(testing||cpuBusy)return;
        if(!CpuModel.Read().Supported){Tell("Not supported on this processor","QuietMetrics can read Intel and AMD Ryzen processors.","More information",delegate{OpenPage(CpuTemperature.Help);},null,0);return;}
        if(MessageBox.Show("Windows doesn't let normal apps read the CPU temperature. This installs:\n\n•  PawnIO, a signed open-source driver, downloaded from its author's GitHub page\n•  a small QuietMetrics service that reads only the temperature\n\nWindows will ask for administrator permission. Some game anti-cheat systems may object to hardware drivers. You can turn this off again under Settings, Behavior.","Turn on CPU temperature?",MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK)return;
        cpuBusy=true;Notify("Turning on CPU temperature…","This can take a minute.");
        Background(()=>{int code=CpuSetup.Elevate(true);return()=>{
            if(code==CpuSetup.Ready)Notify("CPU temperature is on","Choose it under Settings, Metrics to see it in the taskbar.");
            else if(code==CpuSetup.Restart)Notify("Restart Windows to finish","CPU temperature starts working after the restart.");
            else if(code==CpuSetup.NoReading)Notify("This PC gives no CPU temperature","The sensor didn't answer, so everything was removed again.");
            else Notify("CPU temperature was not turned on","Details are in errors.log. You can try again.");
        };},CpuFailed,delegate{cpuBusy=false;});
    }
    internal void RemoveCpu(){
        if(testing||cpuBusy)return;cpuBusy=true;
        Background(()=>{int code=CpuSetup.Elevate(false);return()=>{if(code==CpuSetup.Ready)Notify("CPU temperature is off","The PawnIO driver stays for other apps. You can uninstall it in Windows under Apps.");else Notify("Could not turn it off","Details are in errors.log.");};},CpuFailed,delegate{cpuBusy=false;});
    }
    // 1223: the administrator prompt was declined.
    void CpuFailed(Exception ex){var windows=ex as System.ComponentModel.Win32Exception;Notify("Nothing was changed",windows!=null&&windows.NativeErrorCode==1223?"Administrator permission was not given.":ex.Message);}
    internal void OpenPage(string address){try{using(Process.Start(address)){}}catch(System.ComponentModel.Win32Exception ex){Config.Log(ex);}}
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
    protected override void ExitThreadCore(){if(closing)return;closing=true;uiTimer.Stop();tray.Visible=false;foreach(var bar in bars)bar.Dispose();if(dashboard!=null)dashboard.Dispose();if(settings!=null)settings.Dispose();if(notice!=null)notice.Dispose();base.ExitThreadCore();}
    protected override void Dispose(bool disposing){if(disposing){closing=true;if(!testing){SystemEvents.PowerModeChanged-=PowerChanged;SystemEvents.SessionSwitch-=SessionChanged;SystemEvents.DisplaySettingsChanged-=DisplayChanged;NetworkChange.NetworkAddressChanged-=NetworkChanged;}uiTimer.Dispose();sampler.Dispose();locator.Dispose();wake.Dispose();quit.Dispose();if(tray.ContextMenuStrip!=null)tray.ContextMenuStrip.Dispose();tray.Dispose();dispatcher.Dispose();AppIcon.Dispose();}base.Dispose(disposing);}
}
}
