using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
internal static class IconBuilder {
    static void Main(string[] args){
        int[] sizes={16,20,24,32,48,64,128,256};var images=new List<byte[]>();
        foreach(int size in sizes)using(var bitmap=new Bitmap(size,size,PixelFormat.Format32bppArgb))using(var g=Graphics.FromImage(bitmap))using(var stream=new MemoryStream()){
            g.Clear(Color.Transparent);g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(size/32f,size/32f);
            using(var path=new GraphicsPath()){path.AddArc(1,1,12,12,180,90);path.AddArc(19,1,12,12,270,90);path.AddArc(19,19,12,12,0,90);path.AddArc(1,19,12,12,90,90);path.CloseFigure();using(var fill=new LinearGradientBrush(new Point(0,0),new Point(32,32),Color.FromArgb(35,62,77),Color.FromArgb(17,31,47)))g.FillPath(fill,path);}
            using(var pen=new Pen(Color.FromArgb(115,238,205),2.7f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})g.DrawLines(pen,new[]{new PointF(6,18),new PointF(10,18),new PointF(13.5f,9),new PointF(18,23),new PointF(21.5f,15),new PointF(26,15)});
            bitmap.Save(stream,ImageFormat.Png);images.Add(stream.ToArray());
        }
        using(var file=File.Create(args[0]))using(var writer=new BinaryWriter(file)){writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)sizes.Length);int offset=6+16*sizes.Length;for(int i=0;i<sizes.Length;i++){writer.Write((byte)(sizes[i]==256?0:sizes[i]));writer.Write((byte)(sizes[i]==256?0:sizes[i]));writer.Write((byte)0);writer.Write((byte)0);writer.Write((ushort)1);writer.Write((ushort)32);writer.Write(images[i].Length);writer.Write(offset);offset+=images[i].Length;}foreach(var bytes in images)writer.Write(bytes);}
    }
}
