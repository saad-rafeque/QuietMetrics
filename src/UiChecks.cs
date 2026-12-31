using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace QuietMetrics {
internal static class UiChecks {
    static string Output=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"verification");
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    internal static int Run(){
        Directory.CreateDirectory(Output);var report=new List<string>();bool audit=true;
        try{
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            using(var context=new MonitorContext(true,true)){
                context.Latest=new Snapshot{Status="Live",Cpu=28,Ram=62,RamUsed=10e9,RamTotal=16e9,Page=12,Disk=7,Read=1.2e6,Write=350e3,Up=38e3,Down=6.3e6,StorageTotal=500e9,StorageFree=220e9,Gpu=14,GpuTemp=54,CpuTemp=61,CpuSource="CPU package",Gpus=new[]{new GpuReading{Number=1,Name="Sample GPU",Temperature=49,Source="Windows"},new GpuReading{Number=2,Name="Sample GPU",Temperature=54,FanRpm=1240,PowerPercent=35,MemoryUsed=2.1*1073741824,MemoryTotal=8d*1073741824,Source="Windows"}},Adapter="Wi-Fi"};
                for(int i=0;i<60;i++)context.History.Enqueue(new Snapshot{Stamp=Native.Now+(i-60)*1000,Cpu=25+15*Math.Sin(i*.3),Ram=62+2*Math.Sin(i*.2),Up=30000+20000*Math.Sin(i*.5),Down=4e6+2e6*Math.Sin(i*.4)});
                foreach(bool dark in new[]{false,true}){Theme.Dark=dark;context.Latest.Stamp=Native.Now;using(var dash=new Dashboard(context)){dash.ReTheme();Render(dash,"dashboard-"+(dark?"dark":"light"));Require(!Descendants<ScrollViewer>((DependencyObject)dash.Content).Any(),"Dashboard must not scroll");CheckBounds((FrameworkElement)dash.Content);CheckTrimming((FrameworkElement)dash.Content);foreach(var plot in Descendants<Sparkline>((DependencyObject)dash.Content)){DependencyObject parent=plot;while(!(parent is Border))parent=VisualTreeHelper.GetParent(parent);var card=(Border)parent;Require(plot.TransformToAncestor(card).TransformBounds(new Rect(0,0,plot.ActualWidth,plot.ActualHeight)).Bottom<card.ActualHeight-8,"Chart clipped by card");}}}
                report.Add("PASS: light/dark dashboard renders; no scrollbar; text stays within panel bounds");
                context.Latest.CpuTemp=double.NaN;context.Latest.Stamp=Native.Now;using(var dash=new Dashboard(context)){Render(dash,"dashboard-no-cpu-temperature");Require(Descendants<TextBlock>((DependencyObject)dash.Content).Any(x=>x.Text=="N/A · turn on…"),"A missing CPU temperature must offer its setup");}context.Latest.CpuTemp=61;
                foreach(bool dark in new[]{false,true}){Theme.Dark=dark;foreach(bool offer in new[]{true,false})using(var note=new Notice(offer?"QuietMetrics 10.20.30-beta.10 is available":"This PC gives no CPU temperature",offer?"Installs in a few seconds and restarts QuietMetrics. Your settings are kept.":"The sensor didn't answer, so everything was removed again.",offer?"Install now":null,offer?(Action)delegate{}:null,offer?(Action)delegate{}:null,0)){Render(note,"notice-"+(offer?"update":"message")+(dark?"-dark":"-light"));CheckBounds((FrameworkElement)note.Content);Require(Descendants<Button>((DependencyObject)note.Content).Count()==(offer?3:1),"Notice buttons");}}Theme.Dark=false;
                report.Add("PASS: update and message notices fit; missing CPU temperature offers its setup");
                context.Latest.Stamp-=5000;using(var stale=new Dashboard(context)){Render(stale,"dashboard-stale");var texts=Descendants<TextBlock>((DependencyObject)stale.Content).Select(x=>x.Text).ToArray();Require(texts.Contains("● PAUSED")&&!texts.Contains("28%")&&!texts.Contains("62%")&&!texts.Any(x=>x.Contains("used ·")),"Stale dashboard must clear primary and detail readings");}context.Latest.Stamp=Native.Now;report.Add("PASS: stale dashboard blanks primary and detail values");
                Theme.Dark=false;using(var settings=new SettingsForm(context)){
                    Render(settings,"settings-appearance");var root=(DependencyObject)settings.Content;Require(Descendants<ScrollViewer>(root).First().ScrollableHeight==0,"Appearance must fit without scrolling");var sliders=Descendants<Slider>(root).ToArray();Require(sliders.Length==4,"Four independent appearance sliders");int original=context.Preferences.FontSize;sliders[0].Value=original==18?17:original+1;Require(context.Preferences.FontSize==(int)sliders[0].Value,"Live preview updates context");settings.Close();Require(context.Preferences.FontSize==original,"Cancel restores preferences");
                }
                report.Add("PASS: separate size/icon/spacing/position sliders; live preview and cancel restore");
                using(var settings=new SettingsForm(context)){var metrics=Descendants<Button>((DependencyObject)settings.Content).First(x=>Convert.ToString(x.Content)=="Metrics");metrics.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Render(settings,"settings-metrics");Require(Descendants<CheckBox>((DependencyObject)settings.Content).Count()==Catalog.Items.Length,"One toggle for each metric");}
                report.Add("PASS: every metric is independently selectable");
                using(var settings=new SettingsForm(context)){var layout=Descendants<Button>((DependencyObject)settings.Content).First(x=>Convert.ToString(x.Content)=="Layout");layout.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Render(settings,"settings-layout");Require(Descendants<LayoutEditor>((DependencyObject)settings.Content).Count()==1,"Layout editor appears");var move=Descendants<Button>((DependencyObject)settings.Content).First(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="Move reading right");int before=context.Preferences.Placements.First(x=>x.Id=="cpu").Column;move.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Require(context.Preferences.Placements.First(x=>x.Id=="cpu").Column==before+1,"Layout move previews immediately");}
                report.Add("PASS: layout editor opens; arrow movement previews immediately");
                using(var settings=new SettingsForm(context)){var behavior=Descendants<Button>((DependencyObject)settings.Content).First(x=>Convert.ToString(x.Content)=="Behavior");behavior.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Render(settings,"settings-behavior");Require(Descendants<ComboBox>((DependencyObject)settings.Content).Count()==2,"Units and storage controls");}
                Theme.Dark=true;context.Latest.Stamp=Native.Now;using(var dash=new Dashboard(context)){dash.ReTheme();Big(dash,"pic-dashboard");}
                var pp=new Preferences{Metrics=new List<string>{"cpu","ram","cputemp","gpu","gputemp","disk","up","down"}};pp.Normalize();context.PreviewPreferences(pp);using(var settings=new SettingsForm(context)){settings.ReTheme();var layout=Descendants<Button>((DependencyObject)settings.Content).First(x=>Convert.ToString(x.Content)=="Layout");layout.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Big(settings,"pic-settings");}
                var six=new List<string>{"cpu","ram","up","down","gpu","gputemp"};Strip("pic-one",six,1,true);Strip("pic-two",six,2,true);Strip("pic-all",Catalog.Items.Select(x=>x.Id).ToList(),2,true);Strip("pic-three",Catalog.Items.Select(x=>x.Id).ToList(),3,true);Strip("pic-light",six,2,false);Theme.Dark=false;
                audit=AuditChecks.Run(report,context);
            }
            RenderIcons(report);
            RenderStrips(report);
            File.WriteAllLines(Path.Combine(Output,"ui-checks.txt"),report);app.Shutdown();return audit?0:1;
        }catch(Exception ex){report.Add("FAIL: "+ex);File.WriteAllLines(Path.Combine(Output,"ui-checks.txt"),report);return 1;}
    }
    static void Big(GlassWindow w,string name){TextOptions.SetTextFormattingMode(w,TextFormattingMode.Ideal);Render(w,name+"-small");var root=(FrameworkElement)w.Content;var bmp=new RenderTargetBitmap((int)(w.Width*2.5),(int)(w.Height*2.5),240,240,PixelFormats.Pbgra32);bmp.Render(root);var e=new PngBitmapEncoder();e.Frames.Add(BitmapFrame.Create(bmp));using(var file=File.Create(Path.Combine(Output,name+".png")))e.Save(file);}
    static void Strip(string name,List<string> ids,int rows,bool dark){Theme.Dark=dark;var p=new Preferences{Metrics=ids};p.Normalize();MetricLayout.Reflow(p,rows);var s=new Snapshot{Stamp=Native.Now,Status="Live",NetworkState=NetworkReadingState.Live,Cpu=18,Ram=42,Page=12,Gpu=27,GpuTemp=54,CpuTemp=61,Disk=7,Read=1.2e6,Write=350e3,Up=384e3,Down=6.3e6,StorageTotal=500e9,StorageFree=220e9};using(var d=new StripDrawing(p,4f,192))using(var b=d.Render(d.WantedWidth,(int)Math.Ceiling(d.Plan.Height+2*d.Padding),s,p))b.Save(Path.Combine(Output,name+".png"),System.Drawing.Imaging.ImageFormat.Png);}
    static IEnumerable<T> Descendants<T>(DependencyObject parent)where T:DependencyObject{for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){var child=VisualTreeHelper.GetChild(parent,i);if(child is T)yield return(T)child;foreach(var nested in Descendants<T>(child))yield return nested;}}
    static void Render(GlassWindow window,string name){var root=(FrameworkElement)window.Content;root.Measure(new Size(window.Width,window.Height));root.Arrange(new Rect(0,0,window.Width,window.Height));root.UpdateLayout();var bmp=new RenderTargetBitmap((int)window.Width,(int)window.Height,96,96,PixelFormats.Pbgra32);bmp.Render(root);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));using(var file=File.Create(Path.Combine(Output,name+".png")))encoder.Save(file);}
    static void CheckBounds(FrameworkElement root){foreach(var t in Descendants<TextBlock>(root)){var box=t.TransformToAncestor(root).TransformBounds(new Rect(0,0,t.ActualWidth,t.ActualHeight));Require(box.Top>=0&&box.Bottom<=root.ActualHeight+1,"Text clipped vertically: "+t.Text);}}
    static void CheckTrimming(FrameworkElement root){foreach(var t in Descendants<TextBlock>(root)){var free=new TextBlock{Text=t.Text,FontSize=t.FontSize,FontWeight=t.FontWeight,FontFamily=t.FontFamily};TextOptions.SetTextFormattingMode(free,TextOptions.GetTextFormattingMode(t));free.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));Require(free.DesiredSize.Width<=t.ActualWidth+1,"Text cut off: "+t.Text);}}
    static void RenderIcons(List<string> report){
        foreach(var pair in Symbols.Paths){var bounds=Geometry.Parse(pair.Value).Bounds;Require(bounds.Left>=0&&bounds.Top>=0&&bounds.Right<=24&&bounds.Bottom<=24,"SVG paths escaped their view box: "+pair.Key);}
        using(var sheet=new System.Drawing.Bitmap(720,270))using(var g=System.Drawing.Graphics.FromImage(sheet))using(var f=new System.Drawing.Font("Segoe UI",9)){
            g.Clear(System.Drawing.Color.FromArgb(240,246,250));int index=0;var hashes=new HashSet<string>();
            foreach(var metric in Catalog.Items){using(var icon=new System.Drawing.Bitmap(24,24))using(var ig=System.Drawing.Graphics.FromImage(icon)){ig.Clear(System.Drawing.Color.Transparent);Symbols.Draw(ig,metric.Id,new System.Drawing.RectangleF(0,0,24,24),System.Drawing.Color.FromArgb(30,50,70));int filled=0;var bytes=new List<byte>();for(int y=0;y<24;y++)for(int x=0;x<24;x++){int alpha=icon.GetPixel(x,y).A;if(alpha>10)filled++;bytes.Add((byte)alpha);}Require(filled>20,"Icon did not render: "+metric.Id);Require(hashes.Add(Convert.ToBase64String(bytes.ToArray())),"Indistinguishable identical icons");if(metric.Id=="cpu")Require(icon.GetPixel(9,2).A>0,"CPU top pin missing");if(metric.Id=="up")Require(icon.GetPixel(12,12).A>0,"Upload arrow stem missing");}
                int x0=20+(index%5)*142,y0=14+(index/5)*85;Symbols.Draw(g,metric.Id,new System.Drawing.RectangleF(x0,y0,18,18),System.Drawing.Color.FromArgb(30,50,70));Symbols.Draw(g,metric.Id,new System.Drawing.RectangleF(x0+36,y0,28,28),System.Drawing.Color.FromArgb(30,50,70));g.DrawString(Catalog.ShortName(metric.Id),f,System.Drawing.Brushes.DarkSlateGray,x0,y0+36);index++;
            }
            sheet.Save(Path.Combine(Output,"icons-actual-size.png"),System.Drawing.Imaging.ImageFormat.Png);
        }
        report.Add("PASS: all metric icons rendered distinctly at native size; CPU pins and arrow stems preserved");
    }
    static void RenderStrips(List<string> report){
        var sample=new Snapshot{Status="Live",NetworkState=NetworkReadingState.Live,Cpu=18,Ram=76,Page=30,Gpu=12,Up=3100,Down=6500};foreach(float dpi in new[]{1f,1.25f,1.5f,2f}){var p=new Preferences{FontSize=8,Spacing=7};p.Normalize();using(var drawing=new StripDrawing(p,dpi,48*dpi)){int width=(int)Math.Ceiling(drawing.Plan.Width+2*drawing.Padding),height=(int)Math.Ceiling(drawing.Plan.Height+2*drawing.Padding);using(var bitmap=drawing.Render(width,height,sample,p)){foreach(var hit in drawing.HitAreas)Require(hit.Item1.Left>=0&&hit.Item1.Top>=0&&hit.Item1.Right<=width&&hit.Item1.Bottom<=height,"Rendered metrics must fit strip");bitmap.Save(Path.Combine(Output,"strip-stacked-"+dpi.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+".png"),System.Drawing.Imaging.ImageFormat.Png);}}}
        using(var icon=AppBrand.NewIcon())Require(icon.Width==32,"Native application icon is embedded");Require(AppBrand.WpfIcon.PixelWidth>0,"WPF taskbar icon is assigned");report.Add("PASS: actual strip renderer at 100/125/150/200% DPI; native and WPF application icons");
    }
}
}
