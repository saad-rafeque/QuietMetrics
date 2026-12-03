using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;
namespace QuietMetrics {
internal static class AppBrand {
    static readonly byte[] Data=Read();
    static byte[] Read(){using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("QuietMetrics.AppIcon")){if(stream==null)throw new InvalidOperationException("Application icon resource is missing");using(var copy=new MemoryStream()){stream.CopyTo(copy);return copy.ToArray();}}}
    internal static Icon NewIcon(){using(var stream=new MemoryStream(Data))using(var icon=new Icon(stream,32,32))return(Icon)icon.Clone();}
    internal static BitmapSource WpfIcon {get{using(var stream=new MemoryStream(Data)){var image=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);image.Freeze();return image;}}}
}
}
