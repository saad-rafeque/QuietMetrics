using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace QuietMetrics {
internal sealed class LayoutEditor : StackPanel {
    readonly Preferences draft;readonly Action preview;readonly Canvas canvas=new Canvas{Focusable=true,AllowDrop=true,Background=Brushes.Transparent};
    readonly TextBlock selection=Glass.Text("",12,false,true);readonly ComboBox rows;string selected,dragCandidate;Point dragStart;
    const double CellWidth=102,CellHeight=54;
    internal LayoutEditor(Preferences p,Action changed){
        draft=p;preview=changed;selected=p.Metrics.FirstOrDefault();Children.Add(Glass.Text("Your taskbar, your arrangement",17,true));
        var help=Glass.Text("Drag a reading to any cell, or select it and use the arrows. Occupied cells swap places.",12,false,true,new Thickness(0,6,0,14));help.TextWrapping=TextWrapping.Wrap;Children.Add(help);
        var presets=new StackPanel{Orientation=Orientation.Horizontal};var single=Glass.Button("Single row",()=>Preset(false));single.Margin=new Thickness(0,0,8,0);presets.Children.Add(single);presets.Children.Add(Glass.Button("Stacked pairs",()=>Preset(true)));
        rows=new ComboBox{ItemsSource=new[]{"1 row","2 rows","3 rows","4 rows"},SelectedIndex=p.LayoutRows-1,Width=105};System.Windows.Automation.AutomationProperties.SetName(rows,"Layout rows");rows.SelectionChanged+=delegate{if(rows.SelectedIndex<0)return;int count=rows.SelectedIndex+1;if(count==draft.LayoutRows)return;MetricLayout.Reflow(draft,count);Refresh();preview();};
        var top=Glass.Pair(presets,rows);top.Margin=new Thickness(0,0,0,14);Children.Add(top);
        var scroll=new ScrollViewer{Content=canvas,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,0,0,12)};Children.Add(scroll);
        canvas.Drop+=DropMetric;canvas.DragOver+=delegate(object sender,DragEventArgs e){e.Effects=e.Data.GetDataPresent("QuietMetrics.Metric")?DragDropEffects.Move:DragDropEffects.None;e.Handled=true;};
        canvas.PreviewMouseLeftButtonUp+=delegate{dragCandidate=null;};canvas.MouseLeave+=delegate{dragCandidate=null;};
        canvas.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Left)Move(0,-1);else if(e.Key==Key.Right)Move(0,1);else if(e.Key==Key.Up)Move(-1,0);else if(e.Key==Key.Down)Move(1,0);else return;e.Handled=true;};
        var arrows=new StackPanel{Orientation=Orientation.Horizontal};foreach(var direction in new[]{new[]{"←","0","-1"},new[]{"↑","-1","0"},new[]{"↓","1","0"},new[]{"→","0","1"}}){int dy=int.Parse(direction[1]),dx=int.Parse(direction[2]);var button=Glass.Button(direction[0],()=>Move(dy,dx));button.Width=38;button.Height=34;button.Padding=new Thickness(0);button.Margin=new Thickness(4,0,0,0);System.Windows.Automation.AutomationProperties.SetName(button,"Move reading "+(dx<0?"left":dx>0?"right":dy<0?"up":"down"));arrows.Children.Add(button);}
        selection.VerticalAlignment=VerticalAlignment.Center;Children.Add(Glass.Pair(selection,arrows));
        Children.Add(Glass.Text("Readings fill the rows in order. More rows make them smaller.",11,false,true,new Thickness(0,10,0,16)));
        AddRange("Horizontal spacing",0,48,draft.Spacing,v=>draft.Spacing=v);
        AddRange("Vertical spacing",0,16,draft.RowSpacing,v=>draft.RowSpacing=v);
        var alignment=new ComboBox{ItemsSource=new[]{"Left","Center","Right"},SelectedIndex=draft.Alignment=="left"?0:draft.Alignment=="center"?1:2,Width=150};System.Windows.Automation.AutomationProperties.SetName(alignment,"Taskbar alignment");alignment.SelectionChanged+=delegate{draft.Alignment=alignment.SelectedIndex==0?"left":alignment.SelectedIndex==1?"center":"right";preview();};Children.Add(Glass.Pair(Glass.Text("Position on the taskbar"),alignment));
        AddRange("Move left / right",-2000,2000,draft.Offset,v=>draft.Offset=v,10);
        AddRange("Move up / down",-40,40,draft.VerticalOffset,v=>draft.VerticalOffset=v);
        Children.Add(Glass.Text("Readings move to the nearest free space, so they never cover apps or the clock.",11,false,true,new Thickness(0,6,0,0)));
        Refresh();
    }
    void AddRange(string name,int min,int max,int value,Action<int> set,int step=1){var amount=Glass.Text(value+" px",11,false,true);var label=Glass.Pair(Glass.Text(name,12),amount);label.Margin=new Thickness(0,12,0,0);Children.Add(label);var slider=new Slider{Minimum=min,Maximum=max,Value=value,TickFrequency=step,IsSnapToTickEnabled=true,SmallChange=step,LargeChange=step,Margin=new Thickness(0,4,0,3)};System.Windows.Automation.AutomationProperties.SetName(slider,name);slider.ValueChanged+=delegate{amount.Text=((int)slider.Value)+" px";set((int)slider.Value);preview();};Children.Add(slider);}
    void Preset(bool stacked){draft.LayoutRows=stacked?2:1;draft.Placements=MetricLayout.Preset(stacked);rows.SelectedIndex=draft.LayoutRows-1;MetricLayout.Normalize(draft);Refresh();preview();}
    void Move(int dy,int dx){if(selected==null)return;var item=draft.Placements.First(x=>x.Id==selected);MetricLayout.Move(draft,selected,item.Row+dy,item.Column+dx);Refresh();preview();}
    void DropMetric(object sender,DragEventArgs e){if(!e.Data.GetDataPresent("QuietMetrics.Metric"))return;string id=(string)e.Data.GetData("QuietMetrics.Metric");if(!draft.Metrics.Contains(id))return;var point=e.GetPosition(canvas);MetricLayout.Move(draft,id,(int)(point.Y/CellHeight),(int)(point.X/CellWidth));selected=id;Refresh();preview();e.Handled=true;}
    void Refresh(){
        MetricLayout.Compact(draft);canvas.Children.Clear();int columns=Math.Min(MetricLayout.Columns,Math.Max(5,draft.Placements.Where(x=>draft.Metrics.Contains(x.Id)).Select(x=>x.Column+2).DefaultIfEmpty(5).Max()));canvas.Width=columns*CellWidth;canvas.Height=draft.LayoutRows*CellHeight;
        for(int row=0;row<draft.LayoutRows;row++)for(int col=0;col<columns;col++){if(draft.Placements.Any(x=>x.Row==row&&x.Column==col&&draft.Metrics.Contains(x.Id)))continue;var cell=new Border{Width=CellWidth-6,Height=CellHeight-6,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1)};cell.SetResourceReference(Border.BorderBrushProperty,"Line");cell.Child=Glass.Text("+",16,false,true);((TextBlock)cell.Child).HorizontalAlignment=HorizontalAlignment.Center;((TextBlock)cell.Child).VerticalAlignment=VerticalAlignment.Center;Canvas.SetLeft(cell,col*CellWidth);Canvas.SetTop(cell,row*CellHeight);canvas.Children.Add(cell);}
        foreach(var place in draft.Placements.Where(x=>draft.Metrics.Contains(x.Id))){string id=place.Id;var tile=new Border{Width=CellWidth-6,Height=CellHeight-6,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Cursor=Cursors.Hand};tile.SetResourceReference(Border.BackgroundProperty,id==selected?"Hover":"Card");tile.SetResourceReference(Border.BorderBrushProperty,id==selected?"Accent":"Line");var label=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};var icon=Glass.Icon(id,17);icon.Margin=new Thickness(0,0,7,0);label.Children.Add(icon);label.Children.Add(Glass.Text(Catalog.ShortName(id),12,true));tile.Child=label;tile.ToolTip=Catalog.Items.First(x=>x.Id==id).Name;System.Windows.Automation.AutomationProperties.SetName(tile,(string)tile.ToolTip);
            tile.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){selected=id;dragCandidate=id;dragStart=e.GetPosition(canvas);canvas.Focus();UpdateSelection();foreach(Border candidate in canvas.Children)if(candidate.Tag is string){candidate.SetResourceReference(Border.BorderBrushProperty,(string)candidate.Tag==selected?"Accent":"Line");candidate.SetResourceReference(Border.BackgroundProperty,(string)candidate.Tag==selected?"Hover":"Card");}e.Handled=true;};
            tile.MouseMove+=delegate(object sender,MouseEventArgs e){if(e.LeftButton!=MouseButtonState.Pressed||dragCandidate!=id)return;var point=e.GetPosition(canvas);if((point-dragStart).Length>6){dragCandidate=null;var data=new DataObject("QuietMetrics.Metric",id);DragDrop.DoDragDrop(tile,data,DragDropEffects.Move);}};
            tile.Tag=id;Canvas.SetLeft(tile,place.Column*CellWidth);Canvas.SetTop(tile,place.Row*CellHeight);canvas.Children.Add(tile);
        }
        UpdateSelection();
    }
    void UpdateSelection(){var item=draft.Placements.FirstOrDefault(x=>x.Id==selected);selection.Text=item==null?"Enable readings in Metrics first":Catalog.ShortName(selected)+" · row "+(item.Row+1)+", column "+(item.Column+1);}
}
}
