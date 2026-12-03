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
            var plan=MetricLayout.Measure(settings,id=>30+id.Length*11,18,7,2,64);foreach(var cell in plan.Cells){Require(cell.Bounds.Left>=0&&cell.Bounds.Top>=0&&cell.Bounds.Right<=plan.Width+.01&&cell.Bounds.Bottom<=plan.Height+.01,"Grid cell must stay in plan bounds");foreach(var other in plan.Cells)if(!ReferenceEquals(cell,other))Require(!cell.Bounds.IntersectsWith(other.Bounds),"Grid metric rectangles may not overlap");}
            float available=random.Next(24,800);var visible=plan.Fit(available,24);foreach(var cell in visible)Require(cell.Bounds.Right<=(plan.Width<=available?available:available-24)+.01,"Overflow indicator must have its own space");
        }
        yield return "PASS: 1,000 randomized layouts, invalid preferences, metric rectangles and overflow bounds";
    }
}
}
