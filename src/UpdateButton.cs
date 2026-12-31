using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
namespace QuietMetrics {
internal enum UpdateState {Idle,Checking,Current,Failed,Installing}
// One button for the whole update: it checks, reports the answer in place and
// turns into the install button when there is a newer version.
internal sealed class UpdateButton : Button {
    readonly MonitorContext context;readonly string idle;string shown;
    internal UpdateButton(MonitorContext ctx,string label){
        context=ctx;idle=label;SetResourceReference(StyleProperty,typeof(Button));
        Click+=delegate{if(context.AvailableUpdate!=null)context.InstallUpdate();else context.CheckNow();};
        Loaded+=delegate{context.UpdateChanged-=Refresh;context.UpdateChanged+=Refresh;Refresh();};Unloaded+=delegate{context.UpdateChanged-=Refresh;};Refresh();
    }
    internal void Refresh(){
        var found=context.AvailableUpdate;var state=context.UpdateState;string text,icon="refresh";bool install=false;
        if(state==UpdateState.Installing){text="Installing…";icon="read";}
        else if(found!=null){text="Install "+found.Version;icon="read";install=true;}
        else if(state==UpdateState.Checking)text="Checking…";
        else if(state==UpdateState.Current){text="Up to date";icon="free";}
        else if(state==UpdateState.Failed)text="Check failed, retry";
        else text=idle;
        ToolTip=state==UpdateState.Failed?context.UpdateError:"Installed version: "+Updater.Current;
        if(text==shown)return;shown=text;
        string color=install||state==UpdateState.Current?"Accent":"Text";
        var symbol=Glass.Icon(icon,16);symbol.VerticalAlignment=VerticalAlignment.Center;symbol.Margin=new Thickness(0,0,8,0);symbol.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,install||state==UpdateState.Current?"Accent":"Muted");
        var label=Glass.Text(text,13);label.SetResourceReference(TextBlock.ForegroundProperty,color);
        var row=new StackPanel{Orientation=Orientation.Horizontal};row.Children.Add(symbol);row.Children.Add(label);Content=row;
        AutomationProperties.SetName(this,install?"Install update":text);
    }
}
}
