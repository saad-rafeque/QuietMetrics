using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Media;
namespace QuietMetrics {
internal static class Symbols {
    // Lucide icons, ISC license; see assets/LUCIDE-LICENSE.
    internal static readonly Dictionary<string,string> Paths=new Dictionary<string,string>{
        {"cpu","M12 20v2 M12 2v2 M17 20v2 M17 2v2 M2 12h2 M2 17h2 M2 7h2 M20 12h2 M20 17h2 M20 7h2 M7 20v2 M7 2v2 M6.0,4.0 H18.0 Q20.0,4.0 20.0,6.0 V18.0 Q20.0,20.0 18.0,20.0 H6.0 Q4.0,20.0 4.0,18.0 V6.0 Q4.0,4.0 6.0,4.0 Z M9.0,8.0 H15.0 Q16.0,8.0 16.0,9.0 V15.0 Q16.0,16.0 15.0,16.0 H9.0 Q8.0,16.0 8.0,15.0 V9.0 Q8.0,8.0 9.0,8.0 Z"},
        {"ram","M12 12v-2 M12 18v-2 M16 12v-2 M16 18v-2 M2 11h1.5 M20 18v-2 M20.5 11H22 M4 18v-2 M8 12v-2 M8 18v-2 M4.0,6.0 H20.0 Q22.0,6.0 22.0,8.0 V14.0 Q22.0,16.0 20.0,16.0 H4.0 Q2.0,16.0 2.0,14.0 V8.0 Q2.0,6.0 4.0,6.0 Z"},
        {"page","M12.83 2.18a2 2 0 0 0-1.66 0L2.6 6.08a1 1 0 0 0 0 1.83l8.58 3.91a2 2 0 0 0 1.66 0l8.58-3.9a1 1 0 0 0 0-1.83z M2 12a1 1 0 0 0 .58.91l8.6 3.91a2 2 0 0 0 1.65 0l8.58-3.9A1 1 0 0 0 22 12 M2 17a1 1 0 0 0 .58.91l8.6 3.91a2 2 0 0 0 1.65 0l8.58-3.9A1 1 0 0 0 22 17"},
        {"disk","M10 16h.01 M2.212 11.577a2 2 0 0 0-.212.896V18a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2v-5.527a2 2 0 0 0-.212-.896L18.55 5.11A2 2 0 0 0 16.76 4H7.24a2 2 0 0 0-1.79 1.11z M21.946 12.013H2.054 M6 16h.01"},
        {"read","M12 17V3 M6,11 l 6 6 6-6 M19 21H5"},
        {"write","M18,9 l-6-6-6 6 M12 3v14 M5 21h14"},
        {"used","M21 12c.552 0 1.005-.449.95-.998a10 10 0 0 0-8.953-8.951c-.55-.055-.998.398-.998.95v8a1 1 0 0 0 1 1z M21.21 15.89A10 10 0 1 1 8 2.83"},
        {"free","M2.0,12.0 A10.0,10.0 0 1 0 22.0,12.0 A10.0,10.0 0 1 0 2.0,12.0 Z M16,9 l-5.5 5.5L8 12"},
        {"up","M5,12 l 7-7 7 7 M12 19V5"},
        {"down","M12 5v14 M19,12 l-7 7-7-7"},
        {"gpu","M2 17h18a2 2 0 0 0 2-2V7a2 2 0 0 0-2-2H2 M2 21V3 M7 17v3a1 1 0 0 0 1 1h5a1 1 0 0 0 1-1v-3 M14.0,11.0 A2.0,2.0 0 1 0 18.0,11.0 A2.0,2.0 0 1 0 14.0,11.0 Z M6.0,11.0 A2.0,2.0 0 1 0 10.0,11.0 A2.0,2.0 0 1 0 6.0,11.0 Z"},
        {"temperature","M14 4v10.54a4 4 0 1 1-4 0V4a2 2 0 0 1 4 0"},
        {"gputemp","M14 4v10.54a4 4 0 1 1-4 0V4a2 2 0 0 1 4 0"},
        {"cputemp","M12 20v2 M12 2v2 M17 20v2 M17 2v2 M2 12h2 M2 17h2 M2 7h2 M20 12h2 M20 17h2 M20 7h2 M7 20v2 M7 2v2 M6.0,4.0 H18.0 Q20.0,4.0 20.0,6.0 V18.0 Q20.0,20.0 18.0,20.0 H6.0 Q4.0,20.0 4.0,18.0 V6.0 Q4.0,4.0 6.0,4.0 Z M12 7.5v5 M10.2,14.5 A1.8,1.8 0 1 0 13.8,14.5 A1.8,1.8 0 1 0 10.2,14.5 Z"},
        {"settings","M10 5H3 M12 19H3 M14 3v4 M16 17v4 M21 12h-9 M21 19h-5 M21 5h-7 M8 10v4 M8 12H3"}
    };
    static readonly Dictionary<string,GraphicsPath> Cache=new Dictionary<string,GraphicsPath>();
    public static void Draw(Graphics g,string id,RectangleF box,System.Drawing.Color color){
        GraphicsPath path;if(!Cache.TryGetValue(id,out path)){
            path=new GraphicsPath();var geometry=Geometry.Parse(Paths[id]).GetFlattenedPathGeometry();
            foreach(var figure in geometry.Figures){path.StartFigure();var start=figure.StartPoint;foreach(var segment in figure.Segments){var line=segment as LineSegment;if(line!=null){path.AddLine((float)start.X,(float)start.Y,(float)line.Point.X,(float)line.Point.Y);start=line.Point;continue;}var poly=segment as PolyLineSegment;if(poly==null)continue;foreach(var p in poly.Points){path.AddLine((float)start.X,(float)start.Y,(float)p.X,(float)p.Y);start=p;}}if(figure.IsClosed)path.CloseFigure();}Cache[id]=path;
        }
        var state=g.Save();g.TranslateTransform(box.X,box.Y);g.ScaleTransform(box.Width/24,box.Height/24);g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var pen=new System.Drawing.Pen(color,2f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})g.DrawPath(pen,path);g.Restore(state);
    }
}
}
