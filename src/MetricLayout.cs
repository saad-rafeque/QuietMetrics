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
    internal static readonly string[] Order={"cpu","ram","up","down","gpu","gputemp","page","disk","read","write","used","free","cputemp"};
    // One column per reading, so a single row can hold them all.
    internal static readonly int Columns=Order.Length;
    internal static List<MetricPlacement> Preset(bool stacked){return Order.Select((id,i)=>new MetricPlacement{Id=id,Row=stacked?i%2:0,Column=stacked?i/2:i}).ToList();}
    internal static void Normalize(Preferences p){
        p.LayoutRows=Math.Max(1,Math.Min(4,p.LayoutRows));p.RowSpacing=Math.Max(0,Math.Min(16,p.RowSpacing));p.VerticalOffset=Math.Max(-200,Math.Min(200,p.VerticalOffset));
        if(p.Alignment!="left"&&p.Alignment!="center")p.Alignment="right";
        if(p.Placements==null)p.Placements=Preset(true);
        var valid=p.Placements.Where(x=>x!=null&&Catalog.Items.Any(m=>m.Id==x.Id)).GroupBy(x=>x.Id).Select(x=>x.First()).ToList();
        var occupied=new HashSet<int>();
        foreach(var item in valid){item.Row=Math.Max(0,Math.Min(p.LayoutRows-1,item.Row));item.Column=Math.Max(0,Math.Min(Columns-1,item.Column));int cell=item.Column*p.LayoutRows+item.Row;if(occupied.Contains(cell)){cell=Enumerable.Range(0,Columns*p.LayoutRows).First(x=>!occupied.Contains(x));item.Row=cell%p.LayoutRows;item.Column=cell/p.LayoutRows;}occupied.Add(cell);}
        // A reading that is new to these settings goes next to the visible ones. A
        // hidden reading gives up its cell; a visible one never moves.
        var added=new HashSet<string>();foreach(string id in Order)if(!valid.Any(x=>x.Id==id)){
            var item=new MetricPlacement{Id=id};int spare=Enumerable.Range(0,Columns*p.LayoutRows).First(x=>!occupied.Contains(x));
            int cell=Enumerable.Range(0,Columns*p.LayoutRows).First(x=>!valid.Any(y=>(p.Metrics.Contains(y.Id)||added.Contains(y.Id))&&Cell(y,p)==x));
            var hidden=valid.FirstOrDefault(x=>Cell(x,p)==cell);if(hidden!=null){hidden.Row=spare%p.LayoutRows;hidden.Column=spare/p.LayoutRows;}
            item.Row=cell%p.LayoutRows;item.Column=cell/p.LayoutRows;occupied.Add(hidden==null?cell:spare);valid.Add(item);added.Add(id);
        }
        p.Placements=valid;
    }
    static IEnumerable<MetricPlacement> Shown(Preferences p){return p.Placements.Where(x=>p.Metrics.Contains(x.Id)).OrderBy(x=>x.Column).ThenBy(x=>x.Row);}
    // Columns without a visible reading go last, so the editor matches the taskbar.
    internal static void Compact(Preferences p){
        var order=Shown(p).Select(x=>x.Column).Concat(Enumerable.Range(0,Columns)).Distinct().ToList();foreach(var item in p.Placements)item.Column=order.IndexOf(item.Column);
    }
    // Fills the chosen number of rows, visible readings first, in their current order.
    internal static void Reflow(Preferences p,int rows){
        p.LayoutRows=Math.Max(1,Math.Min(4,rows));int cell=0;var shown=Shown(p).ToArray();
        foreach(var item in shown.Concat(p.Placements.Except(shown).OrderBy(x=>Array.IndexOf(Order,x.Id))).ToArray()){item.Row=cell%p.LayoutRows;item.Column=cell++/p.LayoutRows;}
    }
    internal static int UsedRows(Preferences p){return Math.Max(1,Shown(p).Select(x=>x.Row).Distinct().Count());}
    static int Cell(MetricPlacement item,Preferences p){return item.Column*p.LayoutRows+item.Row;}
    internal static void Move(Preferences p,string id,int row,int column){
        row=Math.Max(0,Math.Min(p.LayoutRows-1,row));column=Math.Max(0,Math.Min(Columns-1,column));var item=p.Placements.First(x=>x.Id==id);
        var other=p.Placements.FirstOrDefault(x=>x.Id!=id&&x.Row==row&&x.Column==column);if(other!=null){other.Row=item.Row;other.Column=item.Column;}item.Row=row;item.Column=column;
    }
    internal static GridPlan Measure(Preferences p,Func<string,float> width,float rowHeight,float columnGap,float rowGap){
        var active=p.Placements.Where(x=>p.Metrics.Contains(x.Id)).ToArray();var plan=new GridPlan();if(active.Length==0)return plan;
        // Only rows and columns that hold a visible reading take space.
        var used=active.Select(x=>x.Column).Distinct().OrderBy(x=>x).ToList();var rows=active.Select(x=>x.Row).Distinct().OrderBy(x=>x).ToList();
        int columns=used.Count;var widths=used.Select(c=>active.Where(x=>x.Column==c).Max(x=>width(x.Id))).ToArray();
        var starts=new float[columns];for(int i=1;i<columns;i++)starts[i]=starts[i-1]+widths[i-1]+columnGap;
        foreach(var item in active){int column=used.IndexOf(item.Column),row=rows.IndexOf(item.Row);plan.Cells.Add(new GridCell{Id=item.Id,Column=column,Row=row,Bounds=new RectangleF(starts[column],row*(rowHeight+rowGap),widths[column],rowHeight)});}
        plan.Width=starts[columns-1]+widths[columns-1];plan.Height=rows.Count*rowHeight+(rows.Count-1)*rowGap;plan.Gap=columnGap;plan.Columns=columns;return plan;
    }
}
internal sealed class GridCell {internal string Id;internal int Column,Row;internal RectangleF Bounds;}
internal sealed class GridPlan {
    internal readonly List<GridCell> Cells=new List<GridCell>();internal float Width,Height,Gap;internal int Columns;
    // Closes up the space between columns before any reading has to be left out.
    internal GridPlan Squeeze(float available,float smallestGap){
        if(Width<=available||Columns<2||Gap<=smallestGap)return this;
        float cut=Math.Min(Gap-smallestGap,(Width-available)/(Columns-1));var plan=new GridPlan{Width=Width-cut*(Columns-1),Height=Height,Gap=Gap-cut,Columns=Columns};
        foreach(var cell in Cells){var box=cell.Bounds;box.X-=cut*cell.Column;plan.Cells.Add(new GridCell{Id=cell.Id,Column=cell.Column,Row=cell.Row,Bounds=box});}
        return plan;
    }
    internal GridCell[] Fit(float available,float overflow){if(Width<=available+.01f)return Cells.ToArray();return Cells.Where(x=>x.Bounds.Right<=available-overflow).ToArray();}
}
}
