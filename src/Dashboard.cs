using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace QuietMetrics {
internal sealed class Dashboard : GlassWindow {
    readonly MonitorContext context;
    readonly Dictionary<string,TextBlock> values=new Dictionary<string,TextBlock>();
    readonly Dictionary<string,Sparkline> plots=new Dictionary<string,Sparkline>();
    readonly Button update;readonly TextBlock live,networkUnits=Glass.Text("",11,false,true);
    public Dashboard(MonitorContext ctx){
        context=ctx;Title="QuietMetrics";Width=480;Height=Math.Min(670,SystemParameters.WorkArea.Height);
        var layout=new Grid();Surface.Child=layout;foreach(double h in new[]{48d,142,12,116,14,-1,14,36})layout.RowDefinitions.Add(new RowDefinition{Height=h<0?new GridLength(1,GridUnitType.Star):new GridLength(h)});
        var brand=new StackPanel();brand.Children.Add(Glass.Text("QuietMetrics",18,true));brand.Children.Add(Glass.Text("System overview",12,false,true,new Thickness(0,3,0,0)));
        var controls=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Top};live=Glass.Text("● LIVE",11,true,true);live.Margin=new Thickness(0,8,14,0);controls.Children.Add(live);var close=Glass.IconButton("close","Close",Close);close.Background=Brushes.Transparent;controls.Children.Add(close);
        var header=Glass.Pair(brand,controls);header.Background=Brushes.Transparent;header.MouseLeftButtonDown+=delegate(object sender,System.Windows.Input.MouseButtonEventArgs e){if(e.OriginalSource is TextBlock){DragMove();e.Handled=true;}};layout.Children.Add(header);
        var pair=new Grid();pair.ColumnDefinitions.Add(new ColumnDefinition());pair.ColumnDefinitions.Add(new ColumnDefinition());var cpu=UsageCard("cpu","CPU","Total utilization");cpu.Margin=new Thickness(0,0,6,0);pair.Children.Add(cpu);var ram=UsageCard("ram","RAM","");ram.Margin=new Thickness(6,0,0,0);Grid.SetColumn(ram,1);pair.Children.Add(ram);Grid.SetRow(pair,1);layout.Children.Add(pair);
        var network=new Grid();network.ColumnDefinitions.Add(new ColumnDefinition());network.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(25)});network.ColumnDefinitions.Add(new ColumnDefinition());network.Children.Add(NetworkCell("up","Upload"));var separator=new Border{Width=1,Margin=new Thickness(0,4,0,4)};separator.SetResourceReference(Border.BackgroundProperty,"Line");Grid.SetColumn(separator,1);network.Children.Add(separator);var down=NetworkCell("down","Download");Grid.SetColumn(down,2);network.Children.Add(down);var networkCard=Glass.Card(network);networkCard.Padding=new Thickness(16,12,16,12);Grid.SetRow(networkCard,3);layout.Children.Add(networkCard);
        network.RowDefinitions.Add(new RowDefinition());network.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});networkUnits.Margin=new Thickness(0,3,0,0);Grid.SetRow(networkUnits,1);Grid.SetColumnSpan(networkUnits,3);network.Children.Add(networkUnits);
        var details=new Grid();Grid.SetRow(details,5);layout.Children.Add(details);int index=0;
        foreach(var item in new[]{new[]{"cputemp","CPU temperature"},new[]{"disk","Disk activity"},new[]{"used","Storage"},new[]{"page","Pagefile"},new[]{"gpu","Graphics"},new[]{"gputemp","GPU temperature"},new[]{"vram","Video memory"},new[]{"temperature","Hottest sensor"}}){details.RowDefinitions.Add(new RowDefinition());var label=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};var icon=Glass.Icon(item[0]=="vram"?"ram":item[0],18);icon.Margin=new Thickness(0,0,10,0);label.Children.Add(icon);label.Children.Add(Glass.Text(item[1],13,false,true));var value=Glass.Text("—",13);value.MaxWidth=295;value.VerticalAlignment=VerticalAlignment.Center;value.HorizontalAlignment=HorizontalAlignment.Right;values[item[0]]=value;var row=Glass.Pair(label,value);Grid.SetRow(row,index++);details.Children.Add(row);}
        var settings=Glass.Button("Settings",ctx.ShowSettings);var settingsLabel=new StackPanel{Orientation=Orientation.Horizontal};var settingsIcon=Glass.Icon("settings",16);settingsIcon.Margin=new Thickness(0,0,8,0);settingsLabel.Children.Add(settingsIcon);settingsLabel.Children.Add(Glass.Text("Settings",13));settings.Content=settingsLabel;settings.HorizontalAlignment=HorizontalAlignment.Left;var task=Glass.Button("Task Manager",ctx.OpenTaskManager);var taskLabel=new StackPanel{Orientation=Orientation.Horizontal};taskLabel.Children.Add(Glass.Text("Task Manager",13));var taskIcon=Glass.Icon("open",14);taskIcon.VerticalAlignment=VerticalAlignment.Center;taskIcon.Margin=new Thickness(8,0,0,0);taskLabel.Children.Add(taskIcon);task.Content=taskLabel;update=Glass.Button("",ctx.InstallUpdate);update.FontSize=13;update.Margin=new Thickness(0,0,8,0);update.SetResourceReference(Control.ForegroundProperty,"Accent");var actions=new StackPanel{Orientation=Orientation.Horizontal};actions.Children.Add(update);actions.Children.Add(task);var footer=Glass.Pair(settings,actions);Grid.SetRow(footer,7);layout.Children.Add(footer);
        values["cputemp"].MouseLeftButtonUp+=delegate{if(values["cputemp"].Cursor!=null)ctx.SetUpCpu();};
        Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){e.Cancel=true;Hide();};RefreshSample();
    }
    Border UsageCard(string id,string name,string sub){var stack=new StackPanel();var icon=Glass.Icon(id,20);icon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,id=="cpu"?"Blue":"Accent");icon.Margin=new Thickness(0,0,8,0);var heading=new StackPanel{Orientation=Orientation.Horizontal};heading.Children.Add(icon);heading.Children.Add(Glass.Text(name,13,true,true));stack.Children.Add(heading);var value=Glass.Text("—",28,true);value.Margin=new Thickness(0,3,0,0);values[id]=value;stack.Children.Add(value);var subtitle=Glass.Text(sub,12,false,true);values[id+"-sub"]=subtitle;stack.Children.Add(subtitle);AddPlot(stack,id,100,17);return Glass.Card(stack);}
    StackPanel NetworkCell(string id,string title){var stack=new StackPanel();var heading=new StackPanel{Orientation=Orientation.Horizontal};var icon=Glass.Icon(id,18);icon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,id=="up"?"Blue":"Accent");icon.Margin=new Thickness(0,0,7,0);heading.Children.Add(icon);heading.Children.Add(Glass.Text(title,12,false,true));stack.Children.Add(heading);var value=Glass.Text("—",20,true);value.Margin=new Thickness(0,2,0,0);values[id]=value;stack.Children.Add(value);AddPlot(stack,id,0,14);return stack;}
    void AddPlot(StackPanel panel,string id,double max,double height){var plot=new Sparkline{Height=height,Margin=new Thickness(0,5,0,0),Max=max};plot.SetResourceReference(Sparkline.LineBrushProperty,id=="cpu"||id=="up"?"Blue":"Accent");plots[id]=plot;panel.Children.Add(plot);}
    public void RefreshSample(){
        RefreshUpdate();
        var s=context.Latest;var p=context.Preferences;bool stale=!s.Fresh;live.Text=stale?"● PAUSED":"● "+s.Status.ToUpperInvariant();
        if(stale){foreach(var value in values)if(value.Key!="cpu-sub")value.Value.Text="—";foreach(var plot in plots.Values)plot.UpdateSamples(new TimedValue[0]);return;}
        foreach(string id in new[]{"cpu","ram","up","down"})values[id].Text=stale?"—":Catalog.Value(id,s,p);
        values["ram-sub"].Text=Catalog.Capacity(s.RamUsed)+" / "+Catalog.Capacity(s.RamTotal);values["ram-sub"].ToolTip="Physical memory · binary units (GiB), using the same scaling as Windows";networkUnits.Text=p.NetworkUnits=="bits"?"Bits/s · 8 Kbps = 1 KB/s":"Bytes/s · 1 KB/s = 8 Kbps";
        values["up"].ToolTip=s.Adapter+" · "+Catalog.Rate(s.Up,false)+" = "+Catalog.Rate(s.Up,true);values["down"].ToolTip=s.Adapter+" · "+Catalog.Rate(s.Down,false)+" = "+Catalog.Rate(s.Down,true);
        values["disk"].Text=Catalog.Percent(s.Disk)+" · R "+Catalog.Rate(s.Read,false)+" · W "+Catalog.Rate(s.Write,false);values["disk"].ToolTip="All physical disks · "+values["disk"].Text;
        values["used"].Text=p.Drive+"  "+Catalog.Capacity(s.StorageTotal-s.StorageFree)+" used · "+Catalog.Capacity(s.StorageFree)+" free";
        values["page"].Text=Catalog.Percent(s.Page)+" used";values["gpu"].Text=double.IsNaN(s.Gpu)?"Unavailable / warming up":Catalog.Percent(s.Gpu)+" · busiest engine";RefreshGpu(s);RefreshCpu(s);values["temperature"].Text=s.Temperature.Replace("Unavailable — no hardware monitor","No hardware monitor");values["temperature"].ToolTip=s.Temperature;
        foreach(var plot in plots)plot.Value.UpdateSamples(context.History.Select(x=>new TimedValue{Stamp=x.Stamp,Value=plot.Key=="cpu"?x.Cpu:plot.Key=="ram"?x.Ram:plot.Key=="up"?x.Up:x.Down}).ToArray());
    }
    void RefreshCpu(Snapshot s){
        bool found=!double.IsNaN(s.CpuTemp);var value=values["cputemp"];value.Text=found?Catalog.Temperature(s.CpuTemp)+" · "+s.CpuSource:"N/A · turn on…";
        value.Cursor=found?null:System.Windows.Input.Cursors.Hand;value.ToolTip=found?value.Text:"Windows has no accurate CPU temperature for normal apps. Click to set it up.";
    }
    void RefreshUpdate(){var found=context.AvailableUpdate;update.Visibility=found==null?Visibility.Collapsed:Visibility.Visible;if(found!=null){update.Content="Update to "+found.Version;System.Windows.Automation.AutomationProperties.SetName(update,"Install update");}}
    void RefreshGpu(Snapshot s){
        var gpu=GpuReading.Primary(s.Gpus);bool memory=gpu!=null&&!double.IsNaN(gpu.MemoryTotal);
        values["gputemp"].Text=gpu==null||double.IsNaN(gpu.Temperature)?"Not reported by the driver":gpu.Label+gpu.Describe();
        values["vram"].Text=memory?gpu.Label+Catalog.Capacity(gpu.MemoryUsed)+" / "+Catalog.Capacity(gpu.MemoryTotal):"—";
        string tip=s.Gpus.Length==0?"No hardware GPU found":string.Join("\n",s.Gpus.Select(x=>x.Label+x.Name+" · "+(double.IsNaN(x.Temperature)?"temperature not reported":x.Describe()+" · from "+x.Source)+(double.IsNaN(x.MemoryTotal)?"":" · "+Catalog.Capacity(x.MemoryUsed)+" / "+Catalog.Capacity(x.MemoryTotal))));
        values["gputemp"].ToolTip=values["vram"].ToolTip=tip;
    }
    public void OpenNear(System.Windows.Forms.Form anchor){if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Show();PlaceNear(anchor);Activate();}
}
internal struct TimedValue {public long Stamp;public double Value;}
internal sealed class Sparkline : FrameworkElement {
    TimedValue[] samples=new TimedValue[0],previous=new TimedValue[0];internal double Max;
    internal static readonly DependencyProperty LineBrushProperty=DependencyProperty.Register("LineBrush",typeof(Brush),typeof(Sparkline),new FrameworkPropertyMetadata(Brushes.Teal,FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly DependencyProperty ProgressProperty=DependencyProperty.Register("Progress",typeof(double),typeof(Sparkline),new FrameworkPropertyMetadata(1d,FrameworkPropertyMetadataOptions.AffectsRender));
    internal void UpdateSamples(TimedValue[] next){if(samples.Length>0&&next.Length>0&&samples.Last().Stamp==next.Last().Stamp)return;previous=samples;samples=next;if(IsVisible&&SystemParameters.ClientAreaAnimation&&previous.Length>1)BeginAnimation(ProgressProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(300)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});else{BeginAnimation(ProgressProperty,null);SetValue(ProgressProperty,1d);}InvalidateVisual();}
    protected override void OnRender(DrawingContext dc){
        base.OnRender(dc);if(samples.Length<2||ActualWidth<=0)return;double max=Max>0?Max:Math.Max(1024,samples.Concat(previous).Where(x=>!double.IsNaN(x.Value)).Select(x=>x.Value).DefaultIfEmpty(0).Max()*1.15);
        var geometry=new StreamGeometry();long now=samples.Last().Stamp,last=0;bool begin=true;double progress=(double)GetValue(ProgressProperty);
        using(var path=geometry.Open())for(int i=0;i<samples.Length;i++){var s=samples[i];if(double.IsNaN(s.Value)){begin=true;continue;}double age=(now-s.Stamp)/1000d;if(age>60)continue;int j=i+previous.Length-samples.Length;double old=j>=0&&j<previous.Length&&!double.IsNaN(previous[j].Value)?previous[j].Value:s.Value;double value=old+(s.Value-old)*progress;var pt=new Point(ActualWidth*(1-age/60),ActualHeight*(1-Math.Min(1,Math.Max(0,value/max))));if(begin||s.Stamp-last>2500)path.BeginFigure(pt,false,false);else path.LineTo(pt,true,false);begin=false;last=s.Stamp;}
        geometry.Freeze();dc.DrawGeometry(null,new Pen((Brush)GetValue(LineBrushProperty),1.45),geometry);
    }
}
}
