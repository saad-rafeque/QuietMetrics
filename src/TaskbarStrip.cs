using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;
namespace QuietMetrics {
internal sealed class StripDrawing : IDisposable {
    internal readonly GridPlan Plan;
    internal readonly Font Font;
    readonly Font light;
    internal readonly float IconSize,TextGap,Padding,Overflow;
    internal readonly List<Tuple<RectangleF,string>> HitAreas=new List<Tuple<RectangleF,string>>();
    internal StripDrawing(Preferences p,float dpi,float availableHeight){
        Padding=3*dpi;Overflow=24*dpi;
        using(var bitmap=new Bitmap(1,1))using(var g=Graphics.FromImage(bitmap)){
            // Text and icons are limited separately, so one never shrinks the other.
            int rows=MetricLayout.UsedRows(p);float space=Math.Max(1,availableHeight-2*Padding),rowGap=Math.Min(p.RowSpacing*dpi,.3f*space/rows),limit=(space-(rows-1)*rowGap)/rows;
            float natural;using(var font=Theme.Font(p.FontSize*dpi,true))natural=font.GetHeight(g);
            float size=p.FontSize*dpi*Math.Min(1,limit/natural);Font=Theme.Font(size,true);light=Theme.Font(size);
            // Whole pixels keep the icon edges sharp.
            IconSize=(float)Math.Max(1,Math.Floor(Math.Min(p.IconSize*dpi,limit)));TextGap=Math.Min(6*dpi,IconSize/2);float rowHeight=Math.Max(Font.GetHeight(g),IconSize);
            Plan=MetricLayout.Measure(p,id=>{
                return (float)Math.Ceiling(Widest(id,p).Max(x=>TextWidth(g,id,x,p)))+1+IconSize+TextGap;
            },rowHeight,p.Spacing*dpi,rowGap);SmallestGap=Math.Min(4*dpi,p.Spacing*dpi);
        }
    }
    readonly float SmallestGap;
    // The number stands out; its name and unit are lighter.
    IEnumerable<Tuple<string,bool>> Parts(string id,string value,Preferences p){
        if(p.ShowLabels)yield return Tuple.Create(Catalog.ShortName(id),false);
        int cut=value.LastIndexOf(' ');yield return Tuple.Create(cut<0?value:value.Substring(0,cut),true);
        if(cut>=0)yield return Tuple.Create(value.Substring(cut+1),false);
    }
    float Gap {get{return Font.Size*.28f;}}
    // Measured the way it is drawn, so no value is cut off.
    float PartWidth(Graphics g,Tuple<string,bool> part){g.TextRenderingHint=TextRenderingHint.AntiAlias;return g.MeasureString(part.Item1,part.Item2?Font:light,int.MaxValue,StringFormat.GenericTypographic).Width;}
    internal float TextWidth(Graphics g,string id,string value,Preferences p){var parts=Parts(id,value,p).ToArray();return parts.Sum(x=>PartWidth(g,x))+(parts.Length-1)*Gap;}
    internal int WantedWidth {get{return (int)Math.Ceiling(Plan.Width+2*Padding);}}
    internal int SmallestWidth {get{return (int)Math.Ceiling(Plan.Squeeze(0,SmallestGap).Width+2*Padding);}}
    // The width needed for the readings that fit, including the overflow mark.
    internal int WidthWithin(int available){
        if(available>=SmallestWidth)return Math.Min(available,WantedWidth);
        var shown=Plan.Squeeze(available-2*Padding,SmallestGap).Fit(available-2*Padding,Overflow);return Math.Min(available,(int)Math.Ceiling((shown.Length==0?0:shown.Max(x=>x.Bounds.Right))+2*Padding+Overflow));
    }
    // "99.9 MB/s" is wider than "999 MB/s", and unit prefixes differ in width.
    static IEnumerable<string> Widest(string id,Preferences p){
        if(id=="gputemp"||id=="cputemp")return new[]{Catalog.Temperature(100)};
        if(id=="used"||id=="free")return from unit in new[]{1024d,1048576d,1073741824d,1099511627776d} from n in new[]{99.9,1023} select Catalog.Capacity(n*unit);
        bool network=id=="up"||id=="down",bits=network&&p.NetworkUnits=="bits";
        if(network||id=="read"||id=="write")return (from unit in new[]{1d,1e3,1e6,1e9} from n in new[]{99.9,999} select Catalog.Rate(bits?n*unit/8:n*unit,bits)).Concat(network?new[]{"Offline"}:new string[0]);
        return new[]{"100%"};
    }
    internal Bitmap Render(int width,int height,Snapshot s,Preferences p){
        var bitmap=new Bitmap(width,height,PixelFormat.Format32bppPArgb);HitAreas.Clear();
        using(var g=Graphics.FromImage(bitmap))using(var brush=new SolidBrush(Theme.Text))using(var muted=new SolidBrush(Theme.StripMuted))using(var sf=new StringFormat(StringFormat.GenericTypographic){LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap}){
            g.Clear(Color.FromArgb(1,0,0,0));g.TextRenderingHint=TextRenderingHint.AntiAlias;
            var visible=Plan.Squeeze(width-2*Padding,SmallestGap).Fit(width-2*Padding,Overflow);float top=(height-Plan.Height)/2;
            foreach(var cell in visible){var area=cell.Bounds;area.Offset(Padding,top);Symbols.Draw(g,cell.Id,new RectangleF((float)Math.Round(area.X),(float)Math.Round(area.Y+(area.Height-IconSize)/2),IconSize,IconSize),Theme.Text);float x=area.X+IconSize+TextGap;
                foreach(var part in Parts(cell.Id,Catalog.StripValue(cell.Id,s,p),p)){g.DrawString(part.Item1,part.Item2?Font:light,part.Item2?brush:muted,new RectangleF(x,area.Y,Math.Max(1,area.Right-x),area.Height),sf);x+=PartWidth(g,part)+Gap;}HitAreas.Add(Tuple.Create(area,cell.Id));}
            if(visible.Length<Plan.Cells.Count){sf.Alignment=StringAlignment.Center;var area=new RectangleF(Math.Max(0,width-Overflow),0,Math.Min(width,Overflow),height);g.DrawString("···",Font,brush,area,sf);HitAreas.Add(Tuple.Create(area,"overflow"));}
        }
        return bitmap;
    }
    public void Dispose(){Font.Dispose();light.Dispose();}
}
internal static class StripPlacement {
    // Alignment is relative to the whole taskbar. The offset then moves the strip
    // from there, and it lands on the nearest free position.
    internal static Rectangle Place(IList<Rectangle> gaps,Rectangle bar,Size wanted,int smallest,Func<int,int> within,string alignment,int offset,int vertical){
        var usable=gaps.Where(x=>x.Width>=smallest&&x.Height>=wanted.Height).ToArray();if(usable.Length==0)usable=new[]{gaps.OrderByDescending(x=>(long)x.Width*x.Height).First()};
        double anchor=alignment=="left"?bar.Left:alignment=="center"?bar.Left+bar.Width/2.0:bar.Right,share=alignment=="left"?0:alignment=="center"?.5:1;
        // Centred apps leave equal space on both sides. Prefer the clock's side, so the
        // strip does not switch sides whenever an app opens.
        var start=Nearest(usable,wanted,within,anchor,share,alignment=="center"?bar.Width/8.0:0);var box=offset==0?start:Nearest(usable,wanted,within,start.Left+share*start.Width+offset,share,0);
        int top=box.Top+(box.Height-Math.Min(wanted.Height,box.Height))/2,height=Math.Min(wanted.Height,box.Height);
        return new Rectangle(box.Left,Math.Max(box.Top,Math.Min(box.Bottom-height,top+vertical)),box.Width,height);
    }
    static Rectangle Nearest(Rectangle[] gaps,Size wanted,Func<int,int> within,double anchor,double share,double slack){
        var found=gaps.Select(gap=>{int width=Math.Min(gap.Width,within(Math.Min(gap.Width,wanted.Width))),left=(int)Math.Max(gap.Left,Math.Min(gap.Right-width,Math.Round(anchor-share*width)));return new{Distance=Math.Abs(left+share*width-anchor),Box=new Rectangle(left,gap.Top,width,gap.Height)};}).ToArray();
        double limit=found.Min(x=>x.Distance)+slack;return found.Last(x=>x.Distance<=limit).Box;
    }
}
internal sealed class TaskbarForm : Form {
    readonly MonitorContext context;readonly ToolTip tip=new ToolTip{ShowAlways=true};
    Preferences prefs,lastPreferences;Snapshot sample=new Snapshot(),rendered;
    StripDrawing drawing,placed;Rectangle renderedBounds;bool lastDark,lastFresh;float lastScale;int lastHeight;string hoverId;long lastClear;
    internal readonly string Device;
    public TaskbarForm(MonitorContext ctx,string device){
        context=ctx;Device=device;Text="QuietMetrics taskbar · "+device;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;Cursor=Cursors.Hand;AccessibleRole=AccessibleRole.PushButton;
        ContextMenuStrip=context.MakeMenu();MouseMove+=HoverMetric;MouseLeave+=delegate{hoverId=null;tip.Hide(this);};MouseUp+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)context.ShowDashboard(this);};
    }
    protected override bool ShowWithoutActivation{get{return true;}}
    protected override CreateParams CreateParams{get{var cp=base.CreateParams;cp.ExStyle|=0x80|0x08000000|0x80000;return cp;}}
    protected override void WndProc(ref Message m){if(m.Msg==0x21){m.Result=new IntPtr(3);return;}base.WndProc(ref m);}
    public void UpdateSample(Snapshot s,Preferences p,TaskbarSpace space){
        sample=s;prefs=p;
        // Do not flash incomplete rows during startup or resume while taking
        // a new baseline. The tray/dashboard remain available while warming up.
        if(!ReadingValidity.StripReady(s,p)){Hide();return;}
        var screen=Screen.AllScreens.FirstOrDefault(x=>x.DeviceName==Device);Native.Rect native;
        if(screen==null||!Native.GetWindowRect(space.Handle,out native)){Hide();return;}
        if(!space.IsFresh||native.Box.Size!=space.Bounds.Size){if(space.IsFresh)context.RefreshTaskbars();Hold(space);return;}
        Rectangle actual=native.Box;bool vertical=space.Vertical;
        if((p.HideFullscreen&&TaskbarLocator.Fullscreen(screen))||!Native.IsWindowVisible(space.Handle)||(vertical?Rectangle.Intersect(actual,screen.Bounds).Width<actual.Width*.8:Rectangle.Intersect(actual,screen.Bounds).Height<actual.Height*.8)){Hide();return;}
        int dx=actual.X-space.Bounds.X,dy=actual.Y-space.Bounds.Y;var gaps=space.Gaps.Select(x=>new Rectangle(x.X+dx,x.Y+dy,x.Width,x.Height)).ToArray();if(gaps.Length==0){Hold(space);return;}
        int availableHeight=vertical?gaps.Max(x=>x.Height):actual.Height;
        if(drawing==null||!ReferenceEquals(lastPreferences,p)||Math.Abs(lastScale-space.Scale)>.01||lastHeight!=availableHeight){if(drawing!=null)drawing.Dispose();drawing=new StripDrawing(p,space.Scale,availableHeight);lastPreferences=p;lastScale=space.Scale;lastHeight=availableHeight;rendered=null;}
        int wantedWidth=drawing.WantedWidth,wantedHeight=(int)Math.Ceiling(drawing.Plan.Height+2*drawing.Padding);
        Rectangle target;if(!vertical)target=StripPlacement.Place(gaps,actual,new Size(wantedWidth,Math.Min(wantedHeight,actual.Height)),drawing.SmallestWidth,drawing.WidthWithin,p.Alignment,p.Offset,p.VerticalOffset);else{
        Rectangle gap=gaps.LastOrDefault(x=>x.Width>=wantedWidth&&x.Height>=wantedHeight);if(gap.IsEmpty)gap=gaps.OrderByDescending(x=>x.Width*x.Height).First();
        int width=Math.Min(wantedWidth,gap.Width),height=Math.Min(wantedHeight,gap.Height);
        int left=p.Alignment=="left"?gap.Left:p.Alignment=="center"?gap.Left+(gap.Width-width)/2:gap.Right-width;
        int top=gap.Top+(gap.Height-height)/2;left=Math.Max(gap.Left,Math.Min(gap.Right-width,left+p.Offset));top=Math.Max(gap.Top,Math.Min(gap.Bottom-height,top+p.VerticalOffset));target=new Rectangle(left,top,width,height);}
        if(target.Width<24*space.Scale||target.Height<8*space.Scale){Hide();return;}
        bool raise;var state=context.CheckStrip(space,target,Handle,out raise);if(state==StripState.Checking||state==StripState.Lifted){Hold(space);return;}if(state==StripState.Blocked){Hide();return;}
        bool wasVisible=Visible;if(Bounds!=target){tip.Hide(this);hoverId=null;Bounds=target;}if(!Visible)Show();lastClear=Native.Now;
        // Explorer can reassert topmost after resume or a taskbar interaction.
        // Recover only when it is actually above us, without stealing focus.
        if(raise)Native.SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);
        placed=drawing;Redraw(wasVisible,target);
    }
    // Windows is rearranging its taskbar. Stay in place while the free space is
    // measured again, unless something now covers this spot or it takes too long.
    void Hold(TaskbarSpace space){
        if(!Visible||drawing==null)return;
        bool raise;var state=context.CheckStrip(space,Bounds,Handle,out raise);if(state==StripState.Lifted)lastClear=Native.Now;
        if(state==StripState.Blocked||Native.Now-lastClear>3000){Hide();return;}
        if(raise)Native.SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);
        if(ReferenceEquals(drawing,placed))Redraw(true,Bounds);
    }
    void Redraw(bool wasVisible,Rectangle target){
        var s=sample;var p=prefs;bool fresh=s.Fresh;if(!wasVisible||!ReferenceEquals(rendered,s)||renderedBounds!=target||lastDark!=Theme.Dark||lastFresh!=fresh){RenderLayer();rendered=s;renderedBounds=target;lastDark=Theme.Dark;lastFresh=fresh;AccessibleName=string.Join(" · ",p.Metrics.Select(id=>Catalog.Items.First(m=>m.Id==id).Name+": "+Catalog.StripValue(id,s,p)))+". Click for details.";}
    }
    void HoverMetric(object sender,MouseEventArgs e){
        if(drawing==null)return;var hit=drawing.HitAreas.FirstOrDefault(x=>x.Item1.Contains(e.Location));string id=hit==null?"":hit.Item2;if(id==hoverId)return;hoverId=id;ShowTip(id);}
    // Beside the taskbar, not on it, where it would hide the clock and the readings.
    void ShowTip(string id){var metric=Catalog.Items.FirstOrDefault(x=>x.Id==id);
        string text=metric==null?(id=="overflow"?"More readings · click for the dashboard":"QuietMetrics · click for the dashboard"):metric.Name+": "+Catalog.StripValue(id,sample,prefs)+" · sampled "+sample.Time.ToString("HH:mm:ss")+"\nClick for details · Right-click for settings";
        var size=TextRenderer.MeasureText(text,SystemFonts.StatusFont);int above=-size.Height-(int)(12*lastScale);tip.Show(text,this,0,Top+above>=Screen.FromControl(this).Bounds.Top?above:Height+4,8000);
    }
    void RenderLayer(){
        using(var bitmap=drawing.Render(Width,Height,sample,prefs)){
            IntPtr screen=IntPtr.Zero,dc=IntPtr.Zero,hbitmap=IntPtr.Zero,old=IntPtr.Zero;
            try{
                screen=Native.GetDC(IntPtr.Zero);if(screen==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
                dc=Native.CreateCompatibleDC(screen);if(dc==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
                hbitmap=bitmap.GetHbitmap(Color.FromArgb(0));if(hbitmap==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
                old=Native.SelectObject(dc,hbitmap);if(old==IntPtr.Zero||old==new IntPtr(-1))throw new System.ComponentModel.Win32Exception();
                var dest=new Native.Point(Left,Top);var origin=new Native.Point(0,0);var size=new Native.Size(Width,Height);var blend=new Native.Blend{Alpha=255,Format=1};if(!Native.UpdateLayeredWindow(Handle,screen,ref dest,ref size,dc,ref origin,0,ref blend,2))throw new System.ComponentModel.Win32Exception();
            }finally{if(old!=IntPtr.Zero&&old!=new IntPtr(-1))Native.SelectObject(dc,old);if(hbitmap!=IntPtr.Zero)Native.DeleteObject(hbitmap);if(dc!=IntPtr.Zero)Native.DeleteDC(dc);if(screen!=IntPtr.Zero)Native.ReleaseDC(IntPtr.Zero,screen);}
        }
    }
    protected override void Dispose(bool disposing){if(disposing){tip.Dispose();if(drawing!=null)drawing.Dispose();if(ContextMenuStrip!=null)ContextMenuStrip.Dispose();}base.Dispose(disposing);}
}
}
