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
    internal readonly float IconSize,TextGap,Padding,Overflow;
    internal readonly List<Tuple<RectangleF,string>> HitAreas=new List<Tuple<RectangleF,string>>();
    internal StripDrawing(Preferences p,float dpi,float availableHeight){
        Padding=3*dpi;Overflow=24*dpi;
        using(var bitmap=new Bitmap(1,1))using(var g=Graphics.FromImage(bitmap)){
            float natural;using(var font=Theme.Font(p.FontSize*dpi))natural=Math.Max(font.GetHeight(g),p.IconSize*dpi);
            float fit=Math.Min(1,Math.Max(1,availableHeight-2*Padding)/(p.LayoutRows*natural+(p.LayoutRows-1)*p.RowSpacing*dpi));
            Font=Theme.Font(p.FontSize*dpi*fit);IconSize=p.IconSize*dpi*fit;TextGap=6*dpi*fit;float rowHeight=Math.Max(Font.GetHeight(g),IconSize);
            Plan=MetricLayout.Measure(p,id=>{
                return (float)Math.Ceiling(Widest(id,p).Max(x=>g.MeasureString(p.ShowLabels?Catalog.ShortName(id)+" "+x:x,Font,int.MaxValue,StringFormat.GenericTypographic).Width))+1+IconSize+TextGap;
            },rowHeight,p.Spacing*dpi,p.RowSpacing*dpi*fit,64*dpi);
        }
    }
    // "99.9 MB/s" is wider than "999 MB/s", and unit prefixes differ in width.
    static IEnumerable<string> Widest(string id,Preferences p){
        if(id=="gputemp")return new[]{Catalog.Temperature(100)};
        if(id=="used"||id=="free")return from unit in new[]{1024d,1048576d,1073741824d,1099511627776d} from n in new[]{99.9,1023} select Catalog.Capacity(n*unit);
        bool network=id=="up"||id=="down",bits=network&&p.NetworkUnits=="bits";
        if(network||id=="read"||id=="write")return (from unit in new[]{1d,1e3,1e6,1e9} from n in new[]{99.9,999} select Catalog.Rate(bits?n*unit/8:n*unit,bits)).Concat(network?new[]{"Offline"}:new string[0]);
        return new[]{"100%"};
    }
    internal Bitmap Render(int width,int height,Snapshot s,Preferences p){
        var bitmap=new Bitmap(width,height,PixelFormat.Format32bppPArgb);HitAreas.Clear();
        using(var g=Graphics.FromImage(bitmap))using(var brush=new SolidBrush(Theme.Text))using(var sf=new StringFormat(StringFormat.GenericTypographic){LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap}){
            g.Clear(Color.FromArgb(1,0,0,0));g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            var visible=Plan.Fit(width-2*Padding,Overflow);float top=(height-Plan.Height)/2;
            foreach(var cell in visible){var area=cell.Bounds;area.Offset(Padding,top);Symbols.Draw(g,cell.Id,new RectangleF(area.X,area.Y+(area.Height-IconSize)/2,IconSize,IconSize),Theme.Text);string value=Catalog.StripValue(cell.Id,s,p);if(p.ShowLabels)value=Catalog.ShortName(cell.Id)+" "+value;
                g.DrawString(value,Font,brush,new RectangleF(area.X+IconSize+TextGap,area.Y,Math.Max(1,area.Width-IconSize-TextGap),area.Height),sf);HitAreas.Add(Tuple.Create(area,cell.Id));}
            if(visible.Length<Plan.Cells.Count){sf.Alignment=StringAlignment.Center;var area=new RectangleF(Math.Max(0,width-Overflow),0,Math.Min(width,Overflow),height);g.DrawString("···",Font,brush,area,sf);HitAreas.Add(Tuple.Create(area,"overflow"));}
        }
        return bitmap;
    }
    public void Dispose(){Font.Dispose();}
}
internal sealed class TaskbarForm : Form {
    readonly MonitorContext context;readonly ToolTip tip=new ToolTip{ShowAlways=true};
    Preferences prefs,lastPreferences;Snapshot sample=new Snapshot(),rendered;
    StripDrawing drawing;Rectangle renderedBounds;bool lastDark,lastFresh;float lastScale;int lastHeight;string hoverId;
    internal readonly string Device;
    public TaskbarForm(MonitorContext ctx,string device){
        context=ctx;Device=device;Text="QuietMetrics taskbar · "+device;FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;Cursor=Cursors.Hand;AccessibleRole=AccessibleRole.PushButton;
        ContextMenuStrip=context.MakeMenu();MouseMove+=HoverMetric;MouseLeave+=delegate{hoverId=null;};MouseUp+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)context.ShowDashboard(this);};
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
        if(!space.IsFresh||screen==null||p.Metrics.Count==0||!Native.GetWindowRect(space.Handle,out native)||native.Box.Size!=space.Bounds.Size){Hide();if(space.IsFresh)context.RefreshTaskbars();return;}
        Rectangle actual=native.Box;bool vertical=space.Vertical;
        if((p.HideFullscreen&&TaskbarLocator.Fullscreen(screen))||!Native.IsWindowVisible(space.Handle)||(vertical?Rectangle.Intersect(actual,screen.Bounds).Width<actual.Width*.8:Rectangle.Intersect(actual,screen.Bounds).Height<actual.Height*.8)){Hide();return;}
        int dx=actual.X-space.Bounds.X,dy=actual.Y-space.Bounds.Y;var gaps=space.Gaps.Select(x=>new Rectangle(x.X+dx,x.Y+dy,x.Width,x.Height)).ToArray();if(gaps.Length==0){Hide();return;}
        int availableHeight=vertical?gaps.Max(x=>x.Height):actual.Height;
        if(drawing==null||!ReferenceEquals(lastPreferences,p)||Math.Abs(lastScale-space.Scale)>.01||lastHeight!=availableHeight){if(drawing!=null)drawing.Dispose();drawing=new StripDrawing(p,space.Scale,availableHeight);lastPreferences=p;lastScale=space.Scale;lastHeight=availableHeight;rendered=null;}
        int wantedWidth=(int)Math.Ceiling(drawing.Plan.Width+2*drawing.Padding),wantedHeight=(int)Math.Ceiling(drawing.Plan.Height+2*drawing.Padding);
        Rectangle gap=gaps.LastOrDefault(x=>x.Width>=wantedWidth&&x.Height>=wantedHeight);if(gap.IsEmpty)gap=gaps.OrderByDescending(x=>x.Width*x.Height).First();
        int width=Math.Min(wantedWidth,gap.Width),height=Math.Min(wantedHeight,gap.Height);if(width<24*space.Scale||height<8*space.Scale){Hide();return;}
        int left=p.Alignment=="left"?gap.Left:p.Alignment=="center"?gap.Left+(gap.Width-width)/2:gap.Right-width;
        int top=gap.Top+(gap.Height-height)/2;left=Math.Max(gap.Left,Math.Min(gap.Right-width,left+p.Offset));top=Math.Max(gap.Top,Math.Min(gap.Bottom-height,top+p.VerticalOffset));var target=new Rectangle(left,top,width,height);
        bool raise;if(!context.CanPlaceStrip(space,target,Handle,out raise)){Hide();return;}
        bool wasVisible=Visible;if(Bounds!=target)Bounds=target;if(!Visible)Show();
        // Explorer can reassert topmost after resume or a taskbar interaction.
        // Recover only when it is actually above us, without stealing focus.
        if(raise)Native.SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,0x13);
        bool fresh=s.Fresh;if(!wasVisible||!ReferenceEquals(rendered,s)||renderedBounds!=target||lastDark!=Theme.Dark||lastFresh!=fresh){RenderLayer();rendered=s;renderedBounds=target;lastDark=Theme.Dark;lastFresh=fresh;AccessibleName=string.Join(" · ",p.Metrics.Select(id=>Catalog.Items.First(m=>m.Id==id).Name+": "+Catalog.StripValue(id,s,p)))+". Click for details.";}
    }
    void HoverMetric(object sender,MouseEventArgs e){
        if(drawing==null)return;var hit=drawing.HitAreas.FirstOrDefault(x=>x.Item1.Contains(e.Location));string id=hit==null?"":hit.Item2;if(id==hoverId)return;hoverId=id;var metric=Catalog.Items.FirstOrDefault(x=>x.Id==id);
        tip.SetToolTip(this,metric==null?(id=="overflow"?"More readings · click for the dashboard":"QuietMetrics · click for the dashboard"):metric.Name+": "+Catalog.StripValue(id,sample,prefs)+" · sampled "+sample.Time.ToString("HH:mm:ss")+"\nClick for details · Right-click for settings");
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
