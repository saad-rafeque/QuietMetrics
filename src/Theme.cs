using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Microsoft.Win32;

namespace QuietMetrics {
internal static class Theme {
    internal static bool Dark=true,Transparent=true;
    internal static Color Background {get{return Dark?Color.FromArgb(23,26,31):Color.FromArgb(246,247,249);}}
    internal static Color Card {get{return Dark?Color.FromArgb(32,36,43):Color.White;}}
    internal static Color Text {get{return Dark?Color.FromArgb(235,240,246):Color.FromArgb(27,34,44);}}
    internal static Color Muted {get{return Dark?Color.FromArgb(151,163,180):Color.FromArgb(92,105,121);}}
    // Names and units on the taskbar itself, which can be tinted by the wallpaper.
    internal static Color StripMuted {get{return Dark?Color.FromArgb(196,205,217):Color.FromArgb(70,81,96);}}
    internal static Color Border {get{return Dark?Color.FromArgb(49,56,67):Color.FromArgb(222,227,234);}}
    internal static Color Accent=Color.FromArgb(80,199,174);
    internal static Color Blue=Color.FromArgb(107,167,245);
    internal static bool Read() {
        bool old=Dark,oldTransparent=Transparent;
        try{using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")){Dark=key==null||Convert.ToInt32(key.GetValue("SystemUsesLightTheme",0))==0;Transparent=key==null||Convert.ToInt32(key.GetValue("EnableTransparency",1))!=0;}}catch{Dark=Transparent=true;}
        return old!=Dark||oldTransparent!=Transparent;
    }
    // Points at 96 DPI. Callers apply the display scale. A point-sized GDI+ font would
    // scale a second time with the resolution of the bitmap it is drawn on.
    internal static Font Font(float size, bool bold=false){return new Font(bold?"Segoe UI Semibold":"Segoe UI",size*96f/72f,FontStyle.Regular,GraphicsUnit.Pixel);}
    internal static void Apply(Control c) {
        c.BackColor=c is Button?Card:Background;c.ForeColor=Text;
        var b=c as Button;if(b!=null){b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderColor=Border;}
        foreach(Control child in c.Controls)Apply(child);
    }
    internal static void DrawText(Graphics g,string text,float size,Color color,RectangleF rect,bool bold=false) {
        using(var f=Font(size,bold))using(var brush=new SolidBrush(color))using(var format=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap})g.DrawString(text,f,brush,rect,format);
    }
    internal static GraphicsPath Rounded(RectangleF r,float radius){var p=new GraphicsPath();float d=radius*2;p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;}
    internal static void FillRound(Graphics g,RectangleF r,Color c,float radius){using(var p=Rounded(r,radius))using(var b=new SolidBrush(c))g.FillPath(b,p);}
    internal static Icon MakeIcon() {
        using(var bmp=new Bitmap(32,32))using(var g=Graphics.FromImage(bmp)) {
            g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Color.Transparent);FillRound(g,new RectangleF(1,1,30,30),Color.FromArgb(25,38,43),8);
            using(var p=new Pen(Accent,3)){p.StartCap=p.EndCap=LineCap.Round;g.DrawLines(p,new[]{new Point(6,19),new Point(11,19),new Point(14,10),new Point(18,23),new Point(21,15),new Point(26,15)});}
            IntPtr h=bmp.GetHicon();try{return (Icon)Icon.FromHandle(h).Clone();}finally{Native.DestroyIcon(h);}
        }
    }
}
}
