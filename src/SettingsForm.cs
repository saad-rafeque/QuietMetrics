using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace QuietMetrics {
internal sealed class SettingsForm : GlassWindow {
    readonly MonitorContext context;readonly Preferences original,draft;readonly ContentControl content=new ContentControl();
    readonly List<Button> tabs=new List<Button>();readonly TextBlock status=Glass.Text("Changes preview live. Save to keep them.",12,false,true);
    readonly ScrollViewer bodyScroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    bool saved;
    public SettingsForm(MonitorContext ctx){
        context=ctx;original=ctx.Preferences.Copy();draft=original.Copy();draft.StartWithWindows=Config.StartupEnabled();
        Title="QuietMetrics · Settings";Width=640;Height=Math.Min(720,SystemParameters.WorkArea.Height);WindowStartupLocation=WindowStartupLocation.CenterScreen;
        var root=new DockPanel();Surface.Child=root;var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);top.Children.Add(Header("Settings","QuietMetrics"));
        var nav=new Grid{Margin=new Thickness(0,0,0,22)};for(int i=0;i<4;i++)nav.ColumnDefinitions.Add(new ColumnDefinition());string[] labels={"Appearance","Layout","Metrics","Behavior"};
        for(int i=0;i<4;i++){int tab=i;var b=Glass.Button(labels[i],delegate{ShowTab(tab);});b.Margin=new Thickness(i==0?0:4,0,i==3?0:4,0);tabs.Add(b);Grid.SetColumn(b,i);nav.Children.Add(b);}top.Children.Add(nav);
        var bottom=new StackPanel{Margin=new Thickness(0,18,0,0)};DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);bottom.Children.Add(status);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};var cancel=Glass.Button("Cancel",Close);cancel.Margin=new Thickness(0,0,8,0);actions.Children.Add(cancel);var save=Glass.Button("Save changes",Save);save.IsDefault=true;save.SetResourceReference(Control.ForegroundProperty,"Accent");actions.Children.Add(save);bottom.Children.Add(actions);
        bodyScroll.Content=content;root.Children.Add(bodyScroll);
        Closed+=delegate{if(!saved)context.PreviewPreferences(original);};ShowTab(0);
    }
    void Preview(){context.PreviewPreferences(draft);}
    void ShowTab(int index){for(int i=0;i<tabs.Count;i++){tabs[i].SetResourceReference(Control.ForegroundProperty,i==index?"Accent":"Muted");if(i==index)tabs[i].SetResourceReference(Control.BackgroundProperty,"Card");else tabs[i].Background=Brushes.Transparent;}var stack=new StackPanel();content.Content=stack;if(index==0)Appearance(stack);else if(index==1)stack.Children.Add(new LayoutEditor(draft,Preview));else if(index==2)Metrics(stack);else Behavior(stack);bodyScroll.ScrollToTop();Glass.Entrance(stack);}
    void Appearance(StackPanel stack){
        stack.Children.Add(Glass.Text("Taskbar readings",16,true));stack.Children.Add(Glass.Text("Size, spacing and position.",12,false,true,new Thickness(0,6,0,14)));
        AddRange(stack,"Text size",7,18,draft.FontSize," pt",delegate(int v){draft.FontSize=v;Preview();});
        AddRange(stack,"Icon size",14,28,draft.IconSize," px",delegate(int v){draft.IconSize=v;Preview();});
        AddRange(stack,"Space between metrics",0,48,draft.Spacing," px",delegate(int v){draft.Spacing=v;Preview();});
        AddRange(stack,"Move left / right",-2000,2000,draft.Offset," px",delegate(int v){draft.Offset=v;Preview();},10);
        stack.Children.Add(Toggle("Show short labels","CPU, RAM, UP… next to each icon",draft.ShowLabels,delegate(bool v){draft.ShowLabels=v;Preview();}));
        stack.Children.Add(Glass.Text("Taskbar height limits text and icon size. Use one row for the largest.",12,false,true,new Thickness(0,18,0,0)));
    }
    static void AddRange(StackPanel stack,string name,int min,int max,int value,string suffix,Action<int> change,int step=1){
        var label=Glass.Text(value+suffix,12,false,true);stack.Children.Add(Glass.Pair(Glass.Text(name),label));var slider=new Slider{Minimum=min,Maximum=max,Value=value,TickFrequency=step,IsSnapToTickEnabled=true,SmallChange=step,LargeChange=step,Height=26,Margin=new Thickness(0,6,0,10)};
        System.Windows.Automation.AutomationProperties.SetName(slider,name);slider.ValueChanged+=delegate{label.Text=((int)slider.Value)+suffix;change((int)slider.Value);};stack.Children.Add(slider);
    }
    static CheckBox Toggle(string name,string description,bool value,Action<bool> changed,string icon=null){
        var labels=new StackPanel();labels.Children.Add(Glass.Text(name));if(description.Length>0)labels.Children.Add(Glass.Text(description,12,false,true,new Thickness(0,4,0,0)));
        UIElement body=labels;if(icon!=null){var g=new Grid();g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(34)});g.ColumnDefinitions.Add(new ColumnDefinition());var symbol=Glass.Icon(icon,20);symbol.HorizontalAlignment=HorizontalAlignment.Left;g.Children.Add(symbol);Grid.SetColumn(labels,1);g.Children.Add(labels);body=g;}
        var check=new CheckBox{Content=body,IsChecked=value,MinHeight=44};System.Windows.Automation.AutomationProperties.SetName(check,name);check.Checked+=delegate{changed(true);};check.Unchecked+=delegate{changed(false);};return check;
    }
    void Metrics(StackPanel stack){
        stack.Children.Add(Glass.Text("Choose your readings",16,true));stack.Children.Add(Glass.Text("Hover a taskbar icon to see its name and value.",12,false,true,new Thickness(0,6,0,14)));
        foreach(var metric in Catalog.Items){var m=metric;stack.Children.Add(Toggle(m.Name,m.Id=="cputemp"?"Needs a one-time setup":"",draft.Metrics.Contains(m.Id),delegate(bool v){if(v&&!draft.Metrics.Contains(m.Id))draft.Metrics.Add(m.Id);if(!v)draft.Metrics.Remove(m.Id);if(v&&m.Id=="cputemp"&&double.IsNaN(context.Latest.CpuTemp)&&!CpuSetup.Installed)Dispatcher.BeginInvoke((Action)context.SetUpCpu);draft.Metrics=Catalog.Items.Where(x=>draft.Metrics.Contains(x.Id)).Select(x=>x.Id).ToList();Preview();},m.Id));}
    }
    void Behavior(StackPanel stack){
        stack.Children.Add(Toggle("Hide in fullscreen","Keep games and videos clear",draft.HideFullscreen,delegate(bool v){draft.HideFullscreen=v;Preview();}));
        stack.Children.Add(Toggle("Start with Windows","Off by default. Applied only when you save.",draft.StartWithWindows,delegate(bool v){draft.StartWithWindows=v;}));
        stack.Children.Add(Toggle("Check for updates automatically","Asks GitHub a few times a day and tells you. Nothing installs without your click.",draft.CheckForUpdates,delegate(bool v){draft.CheckForUpdates=v;Preview();}));
        var version=new StackPanel();version.Children.Add(Glass.Text("Version "+Updater.Current));version.Children.Add(Glass.Text("Look for a newer version right away.",12,false,true,new Thickness(0,4,0,0)));var check=new UpdateButton(context,"Check now"){VerticalAlignment=VerticalAlignment.Center};var versionRow=Glass.Pair(version,check);versionRow.Margin=new Thickness(0,8,0,8);stack.Children.Add(versionRow);
        bool on=CpuSetup.Installed;var cpu=Glass.Button(on?"Turn off CPU temperature":"Turn on CPU temperature",delegate{if(CpuSetup.Installed)context.RemoveCpu();else context.SetUpCpu();});cpu.Content=on?"Turn off…":"Turn on…";cpu.VerticalAlignment=VerticalAlignment.Center;
        var about=new StackPanel();about.Children.Add(Glass.Text("CPU temperature"));about.Children.Add(Glass.Text("Uses the PawnIO driver. Needs administrator permission once.",12,false,true,new Thickness(0,4,0,0)));var cpuRow=Glass.Pair(about,cpu);cpuRow.Margin=new Thickness(0,8,0,0);stack.Children.Add(cpuRow);
        var units=new ComboBox{ItemsSource=new[]{"KB/s · MB/s","Kbps · Mbps"},SelectedIndex=draft.NetworkUnits=="bits"?1:0,MinWidth=160,Padding=new Thickness(6)};units.SelectionChanged+=delegate{draft.NetworkUnits=units.SelectedIndex==1?"bits":"bytes";Preview();};var unitsRow=Glass.Pair(Glass.Text("Network units"),units);unitsRow.Margin=new Thickness(0,24,0,18);stack.Children.Add(unitsRow);
        var drives=DriveInfo.GetDrives().Where(x=>x.DriveType==DriveType.Fixed).Select(x=>x.Name).ToList();if(!drives.Contains(draft.Drive))drives.Add(draft.Drive);var drive=new ComboBox{ItemsSource=drives,SelectedItem=draft.Drive,MinWidth=160,Padding=new Thickness(6)};drive.SelectionChanged+=delegate{draft.Drive=(string)drive.SelectedItem;Preview();};stack.Children.Add(Glass.Pair(Glass.Text("Storage drive"),drive));
        stack.Children.Add(Glass.Text("Screens",14,true,false,new Thickness(0,26,0,6)));stack.Children.Add(Glass.Text("No selection follows the primary screen.",12,false,true));
        foreach(var screen in System.Windows.Forms.Screen.AllScreens){var s=screen;stack.Children.Add(Toggle(s.DeviceName+(s.Primary?" · Primary":""),s.Bounds.Width+" × "+s.Bounds.Height,draft.Screens.Contains(s.DeviceName),delegate(bool v){if(v&&!draft.Screens.Contains(s.DeviceName))draft.Screens.Add(s.DeviceName);if(!v)draft.Screens.Remove(s.DeviceName);Preview();}));}
    }
    void Save(){try{context.SavePreferences(draft);saved=true;Close();}catch(Exception ex){status.Text="Could not save: "+ex.Message;Config.Log(ex);}}
}
}
