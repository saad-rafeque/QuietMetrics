using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
namespace QuietMetrics {
internal static class LayoutChecks {
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    internal static IEnumerable<string> Run(){
        var p=new Preferences();p.Normalize();var cpu=p.Placements.First(x=>x.Id=="cpu");var ram=p.Placements.First(x=>x.Id=="ram");var up=p.Placements.First(x=>x.Id=="up");var down=p.Placements.First(x=>x.Id=="down");Require(cpu.Row==0&&ram.Row==1&&cpu.Column==ram.Column&&up.Row==0&&down.Row==1&&up.Column==down.Column&&up.Column==cpu.Column+1,"Default must match stacked CPU/RAM and network design");
        MetricLayout.Move(p,"cpu",ram.Row,ram.Column);Require(cpu.Row==1&&ram.Row==0,"Occupied cell movement must swap");var copy=p.Copy();copy.Placements.First(x=>x.Id=="cpu").Column=8;Require(cpu.Column==0,"Layout preview must deep-copy positions");
        yield return "PASS: stacked layout defaults, two-dimensional swaps, independent layout preferences";
        var random=new Random(227);for(int test=0;test<1000;test++){
            var settings=new Preferences{LayoutRows=random.Next(-3,9),Metrics=Catalog.Items.Where(x=>random.Next(2)==0).Select(x=>x.Id).ToList(),Placements=Catalog.Items.Select(x=>new MetricPlacement{Id=x.Id,Row=random.Next(-4,9),Column=random.Next(-4,20)}).ToList()};settings.Normalize();
            Require(settings.Placements.Select(x=>x.Row+","+x.Column).Distinct().Count()==Catalog.Items.Length,"No duplicate cells after migration/normalization");
            var plan=MetricLayout.Measure(settings,id=>30+id.Length*11,18,7,2);foreach(var cell in plan.Cells){Require(cell.Bounds.Left>=0&&cell.Bounds.Top>=0&&cell.Bounds.Right<=plan.Width+.01&&cell.Bounds.Bottom<=plan.Height+.01,"Grid cell must stay in plan bounds");foreach(var other in plan.Cells)if(!ReferenceEquals(cell,other))Require(!cell.Bounds.IntersectsWith(other.Bounds),"Grid metric rectangles may not overlap");}
            float available=random.Next(24,800);var visible=plan.Fit(available,24);foreach(var cell in visible)Require(cell.Bounds.Right<=(plan.Width<=available?available:available-24)+.02,"Overflow indicator must have its own space");
            var tight=plan.Squeeze(available,3);Require(tight.Fit(available,24).Length>=visible.Length&&tight.Width>=Math.Min(plan.Width,available)-.02,"Closing up columns must never hide more readings");foreach(var cell in tight.Cells)foreach(var other in tight.Cells)if(!ReferenceEquals(cell,other))Require(!cell.Bounds.IntersectsWith(other.Bounds),"Closed-up readings may not overlap");
            var before=string.Join(" ",plan.Cells.OrderBy(x=>x.Id).Select(x=>x.Id+x.Row+","+x.Column));MetricLayout.Compact(settings);var compact=MetricLayout.Measure(settings,id=>30+id.Length*11,18,7,2);
            Require(settings.Placements.Select(x=>x.Row+","+x.Column).Distinct().Count()==Catalog.Items.Length&&before==string.Join(" ",compact.Cells.OrderBy(x=>x.Id).Select(x=>x.Id+x.Row+","+x.Column))&&compact.Cells.All(x=>settings.Placements.First(y=>y.Id==x.Id).Column==x.Column),"The editor grid must show the taskbar's columns without changing them");
            int rows=random.Next(1,5);MetricLayout.Reflow(settings,rows);var flowed=MetricLayout.Measure(settings,id=>30+id.Length*11,18,7,2);
            Require(settings.Placements.Select(x=>x.Row+","+x.Column).Distinct().Count()==Catalog.Items.Length&&(settings.Metrics.Count==0||flowed.Cells.Max(x=>x.Row)+1==Math.Min(rows,settings.Metrics.Count)&&flowed.Columns==(settings.Metrics.Count+rows-1)/rows),"Choosing a row count must fill exactly that many rows");
        }
        // Windows 11: Start and apps in the middle. Windows 10: apps on the left.
        var bar=new Rectangle(0,1032,1920,48);var middle=new[]{new Rectangle(60,1032,680,48),new Rectangle(1210,1032,470,48)};var wide=new[]{new Rectangle(650,1032,1050,48)};var size=new Size(150,44);
        Func<Rectangle[],string,int,int> at=(gaps,align,offset)=>StripPlacement.Place(gaps,bar,size,60,w=>w,align,offset,0).Left;
        Require(at(middle,"left",0)==60&&at(middle,"right",0)==1530&&at(middle,"center",0)==1210,"Alignment must refer to the whole taskbar");Require(at(wide,"left",0)==650&&at(wide,"right",0)==1550&&at(wide,"center",0)==885,"Alignment on a left-aligned taskbar");
        Require(at(middle,"right",-100)==1430&&at(middle,"right",-1400)==130&&at(middle,"right",-2000)==60&&at(middle,"right",500)==1530&&at(middle,"left",1200)==1260,"Move left / right must reach every free area");
        for(int offset=-2000;offset<=2000;offset+=10){var box=StripPlacement.Place(middle,bar,size,60,w=>w,"center",offset,offset/10);Require(middle.Any(x=>x.Contains(box))&&box.Size==size,"Placement must stay whole and inside free space");Require(offset==-2000||at(middle,"center",offset)>=at(middle,"center",offset-10),"Moving right must never jump left");}
        Require(StripPlacement.Place(new[]{new Rectangle(60,1032,400,48),new Rectangle(1500,1032,100,48)},bar,size,90,w=>w,"right",0,0)==new Rectangle(1500,1034,100,44),"A strip that still fits closed up must not jump to the other side");
        yield return "PASS: taskbar alignment, offsets across free areas and stable placement";
        yield return "PASS: 1,000 randomized layouts, invalid preferences, metric rectangles and overflow bounds";
    }
}
}
