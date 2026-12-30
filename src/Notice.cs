using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace QuietMetrics {
// The app's own message above the notification area. Windows drops tray balloons
// without a trace when notifications are off, so an update could go unseen.
internal sealed class Notice : GlassWindow {
    readonly DispatcherTimer timeout=new DispatcherTimer();
    internal Notice(string title,string text,string action,Action accept,Action dismiss,int seconds){
        Title="QuietMetrics · Notice";Width=360;Height=accept==null?96:148;ShowActivated=false;ShowInTaskbar=false;Topmost=true;Surface.Padding=new Thickness(18,14,18,14);
        var root=new DockPanel();Surface.Child=root;
        if(accept!=null){
            var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};DockPanel.SetDock(buttons,Dock.Bottom);root.Children.Add(buttons);
            var later=Glass.Button(dismiss==null?"Close":"Later",delegate{Close();if(dismiss!=null)dismiss();});later.Margin=new Thickness(0,0,8,0);buttons.Children.Add(later);
            var install=Glass.Button(action,delegate{Close();accept();});install.SetResourceReference(Control.ForegroundProperty,"Accent");buttons.Children.Add(install);
        }
        var stack=new StackPanel();root.Children.Add(stack);
        var close=Glass.Button("×",delegate{Close();if(dismiss!=null)dismiss();});close.Width=close.Height=24;close.Padding=new Thickness(0);close.FontSize=15;close.Background=System.Windows.Media.Brushes.Transparent;stack.Children.Add(Glass.Pair(Glass.Text(title,14,true),close));
        var body=Glass.Text(text,12,false,true,new Thickness(0,2,0,0));body.TextWrapping=TextWrapping.Wrap;stack.Children.Add(body);
        System.Windows.Automation.AutomationProperties.SetLiveSetting(body,System.Windows.Automation.AutomationLiveSetting.Polite);
        if(seconds>0){timeout.Interval=TimeSpan.FromSeconds(seconds);timeout.Tick+=delegate{Close();};timeout.Start();}
        Closed+=delegate{timeout.Stop();};
    }
    internal void Open(){
        // Never take the keyboard from what the user is typing in.
        var handle=new WindowInteropHelper(this).EnsureHandle();SetWindowLong(handle,-20,GetWindowLong(handle,-20)|0x08000080);
        Show();var area=System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;float scale=Native.MonitorScale(new System.Drawing.Point(area.Left+area.Width/2,area.Top+area.Height/2),handle);
        for(int pass=0;pass<2;pass++)Native.SetWindowPos(handle,new IntPtr(-1),(int)(area.Right-(Width+16)*scale),(int)(area.Bottom-(Height+16)*scale),0,0,0x0011);
    }
    // False while locked and during full-screen apps and presentations.
    internal static bool Welcome {get{int state;return SHQueryUserNotificationState(out state)!=0||state>=5;}}
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window,int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window,int index,int value);
}
}
