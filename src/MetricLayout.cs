using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
namespace QuietMetrics {
public sealed class MetricPlacement {
    public string Id {get;set;}
    public int Row {get;set;}
    public int Column {get;set;}
}
internal static class MetricLayout {
    internal static readonly string[] Order={"cpu","ram","up","down","gpu","gputemp","page","disk","read","write","used","free"};
    internal static List<MetricPlacement> Preset(bool stacked){return Order.Select((id,i)=>new MetricPlacement{Id=id,Row=stacked?i%2:0,Column=stacked?i/2:i}).ToList();}
    internal static void Normalize(Preferences p){
        p.LayoutRows=Math.Max(1,Math.Min(4,p.LayoutRows));p.RowSpacing=Math.Max(0,Math.Min(16,p.RowSpacing));p.VerticalOffset=Math.Max(-200,Math.Min(200,p.VerticalOffset));
        if(p.Alignment!="left"&&p.Alignment!="center")p.Alignment="right";
        if(p.Placements==null)p.Placements=Preset(true);
        var valid=p.Placements.Where(x=>x!=null&&Catalog.Items.Any(m=>m.Id==x.Id)).GroupBy(x=>x.Id).Select(x=>x.First()).ToList();
        var occupied=new HashSet<int>();
        foreach(var item in valid){item.Row=Math.Max(0,Math.Min(p.LayoutRows-1,item.Row));item.Column=Math.Max(0,Math.Min(11,item.Column));int cell=item.Column*p.LayoutRows+item.Row;if(occupied.Contains(cell)){cell=Enumerable.Range(0,12*p.LayoutRows).First(x=>!occupied.Contains(x));item.Row=cell%p.LayoutRows;item.Column=cell/p.LayoutRows;}occupied.Add(cell);}
        // A reading that is new to these settings goes next to the visible ones. A
        // hidden reading gives up its cell; a visible one never moves.
        foreach(string id in Order)if(!valid.Any(x=>x.Id==id)){
            var item=new MetricPlacement{Id=id};int spare=Enumerable.Range(0,12*p.LayoutRows).First(x=>!occupied.Contains(x));
            int cell=Enumerable.Range(0,12*p.LayoutRows).First(x=>!valid.Any(y=>p.Metrics.Contains(y.Id)&&Cell(y,p)==x));
            var hidden=valid.FirstOrDefault(x=>Cell(x,p)==cell);if(hidden!=null){hidden.Row=spare%p.LayoutRows;hidden.Column=spare/p.LayoutRows;}
            item.Row=cell%p.LayoutRows;item.Column=cell/p.LayoutRows;occupied.Add(hidden==null?cell:spare);valid.Add(item);
        }
        p.Placements=valid;
    }
    static int Cell(MetricPlacement item,Preferences p){return item.Column*p.LayoutRows+item.Row;}
    internal static void Move(Preferences p,string id,int row,int column){
        row=Math.Max(0,Math.Min(p.LayoutRows-1,row));column=Math.Max(0,Math.Min(11,column));var item=p.Placements.First(x=>x.Id==id);
        var other=p.Placements.FirstOrDefault(x=>x.Id!=id&&x.Row==row&&x.Column==column);if(other!=null){other.Row=item.Row;other.Column=item.Column;}item.Row=row;item.Column=column;
    }
    internal static GridPlan Measure(Preferences p,Func<string,float> width,float rowHeight,float columnGap,float rowGap,float emptyWidth){
        var active=p.Placements.Where(x=>p.Metrics.Contains(x.Id)).ToArray();var plan=new GridPlan();if(active.Length==0)return plan;
        int columns=active.Max(x=>x.Column)+1;var widths=new float[columns];for(int i=0;i<columns;i++)widths[i]=active.Where(x=>x.Column==i).Select(x=>width(x.Id)).DefaultIfEmpty(emptyWidth).Max();
        var starts=new float[columns];for(int i=1;i<columns;i++)starts[i]=starts[i-1]+widths[i-1]+columnGap;
        foreach(var item in active)plan.Cells.Add(new GridCell{Id=item.Id,Column=item.Column,Row=item.Row,Bounds=new RectangleF(starts[item.Column],item.Row*(rowHeight+rowGap),widths[item.Column],rowHeight)});
        plan.Width=starts[columns-1]+widths[columns-1];plan.Height=p.LayoutRows*rowHeight+(p.LayoutRows-1)*rowGap;return plan;
    }
}
internal sealed class GridCell {internal string Id;internal int Column,Row;internal RectangleF Bounds;}
internal sealed class GridPlan {
    internal readonly List<GridCell> Cells=new List<GridCell>();internal float Width,Height;
    internal GridCell[] Fit(float available,float overflow){if(Width<=available)return Cells.ToArray();return Cells.Where(x=>x.Bounds.Right<=available-overflow).ToArray();}
}
}
