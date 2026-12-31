using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace QuietMetrics {
internal class GlassWindow : Window,IDisposable {
    protected readonly Border Surface=new Border{CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),Padding=new Thickness(24)};
    bool disposing;
    public bool IsDisposed {get;private set;}
    public bool Visible {get{return IsVisible;}}
    public bool AcrylicActive {get;private set;}
    protected GlassWindow(){
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;Background=Brushes.Transparent;FontFamily=new FontFamily("Segoe UI");FontSize=13;
        Icon=AppBrand.WpfIcon;
        // Display mode places small text on whole pixels, so it is not blurred.
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);UseLayoutRounding=true;SnapsToDevicePixels=true;ShowInTaskbar=true;
        Resources=(ResourceDictionary)XamlReader.Parse(Styles.Replace("ANIMATION_DURATION",SystemParameters.ClientAreaAnimation?"0:0:0.16":"0:0:0"));SetResourceReference(ForegroundProperty,"Text");Content=Surface;
        SourceInitialized+=delegate{ReTheme();};Closed+=delegate{IsDisposed=true;};
        // Bubbling, so an open drop-down consumes Escape before the window closes.
        KeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape){Close();e.Handled=true;}};
        ReTheme();
        IsVisibleChanged+=delegate{if(IsVisible)Glass.Entrance(Surface);};
    }
    public void ReTheme(){
        Resources["Text"]=Glass.Brush(Theme.Dark?"#F1F5FB":"#17243A");Resources["Muted"]=Glass.Brush(Theme.Dark?"#AEBFD1":"#52647B");
        Resources["Line"]=Glass.Brush(Theme.Dark?"#30FFFFFF":"#2617243A");Resources["Card"]=Glass.Brush(Theme.Dark?"#382A394B":"#80FFFFFF");
        Resources["Hover"]=Glass.Brush(Theme.Dark?"#40536C87":"#C5FFFFFF");Resources["Accent"]=Glass.Brush(Theme.Dark?"#7BE3CD":"#087E71");
        Resources["Blue"]=Glass.Brush(Theme.Dark?"#91BEFF":"#2B65B5");Resources["Track"]=Glass.Brush(Theme.Dark?"#62778D":"#A8B8C8");
        Resources["Popup"]=Glass.Brush(Theme.Dark?"#FF22364C":"#FFF0F5FB");
        var hwnd=new WindowInteropHelper(this).Handle;AcrylicActive=false;
        if(hwnd!=IntPtr.Zero){
            int dark=Theme.Dark?1:0,corner=2;Native.DwmSetWindowAttribute(hwnd,20,ref dark,4);Native.DwmSetWindowAttribute(hwnd,33,ref corner,4);
            int backdrop=Theme.Transparent&&!SystemParameters.HighContrast?3:1;
            AcrylicActive=Native.DwmSetWindowAttribute(hwnd,38,ref backdrop,4)==0&&backdrop==3;
            var margins=new Native.Margins{Left=AcrylicActive?-1:0,Right=AcrylicActive?-1:0,Top=AcrylicActive?-1:0,Bottom=AcrylicActive?-1:0};Native.DwmExtendFrameIntoClientArea(hwnd,ref margins);
            var source=HwndSource.FromHwnd(hwnd);if(source!=null)source.CompositionTarget.BackgroundColor=Colors.Transparent;
        }
        Surface.Background=new LinearGradientBrush(Glass.Color(AcrylicActive?(Theme.Dark?"#301C293B":"#35FFFFFF"):(Theme.Dark?"#FF172535":"#FFF0F5FB")),Glass.Color(AcrylicActive?(Theme.Dark?"#80304861":"#90DDEAF6"):(Theme.Dark?"#FF22364C":"#FFE0EBF6")),65);
        Surface.BorderBrush=new LinearGradientBrush(Glass.Color(Theme.Dark?"#7CAEC4DD":"#EFFFFFFF"),Glass.Color(Theme.Dark?"#25485A72":"#709AB0CB"),90);
    }
    protected Grid Header(string title,string subtitle){
        var header=new Grid{Margin=new Thickness(0,0,0,24),Background=Brushes.Transparent};header.ColumnDefinitions.Add(new ColumnDefinition());header.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var labels=new StackPanel();labels.Children.Add(Glass.Text(title,24,true));labels.Children.Add(Glass.Text(subtitle,12,false,true,new Thickness(0,5,0,0)));header.Children.Add(labels);
        var close=Glass.IconButton("close","Close",delegate{Close();});close.VerticalAlignment=VerticalAlignment.Top;Grid.SetColumn(close,1);header.Children.Add(close);
        header.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){if(e.OriginalSource is TextBlock || e.OriginalSource==header){DragMove();e.Handled=true;}};return header;
    }
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e){base.OnClosing(e);if(disposing)e.Cancel=false;}
    public void Dispose(){disposing=true;Close();}
    internal void PlaceNear(System.Windows.Forms.Form anchor){
        var screen=anchor==null?System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position):System.Windows.Forms.Screen.FromControl(anchor);var area=screen.WorkingArea;
        var handle=new WindowInteropHelper(this).EnsureHandle();float scale=Native.MonitorScale(new System.Drawing.Point(area.Left+area.Width/2,area.Top+area.Height/2),handle);double w=Width*scale,h=Height*scale;
        double x=anchor==null?area.Right-w-20:anchor.Right-w,y=anchor==null?area.Bottom-h-20:anchor.Top-h-10;
        if(anchor!=null&&anchor.Top<area.Top)y=area.Top+10;
        x=Math.Max(area.Left,Math.Min(area.Right-w,x));y=Math.Max(area.Top,Math.Min(area.Bottom-h,y));
        // Crossing to a monitor with another scale resizes the window and can shift it.
        for(int pass=0;pass<2;pass++)Native.SetWindowPos(handle,IntPtr.Zero,(int)x,(int)y,0,0,0x0015);
    }
    const string Styles=@"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style TargetType='TextBlock'><Setter Property='Foreground' Value='{DynamicResource Text}'/></Style>
<Style TargetType='Button'>
  <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Background' Value='{DynamicResource Card}'/><Setter Property='Padding' Value='14,8'/><Setter Property='Cursor' Value='Hand'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
    <Border x:Name='b' CornerRadius='8' Background='{TemplateBinding Background}' BorderBrush='{DynamicResource Line}' BorderThickness='1' RenderTransformOrigin='0.5,0.5'>
      <Border.RenderTransform><ScaleTransform/></Border.RenderTransform>
      <Grid><Border x:Name='hover' CornerRadius='7' Background='{DynamicResource Hover}' Opacity='0'/><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' Margin='{TemplateBinding Padding}'/></Grid>
    </Border>
    <ControlTemplate.Triggers>
      <Trigger Property='IsMouseOver' Value='True'>
        <Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='hover' Storyboard.TargetProperty='Opacity' To='1' Duration='ANIMATION_DURATION'/></Storyboard></BeginStoryboard></Trigger.EnterActions>
        <Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='hover' Storyboard.TargetProperty='Opacity' To='0' Duration='ANIMATION_DURATION'/></Storyboard></BeginStoryboard></Trigger.ExitActions>
      </Trigger>
      <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
      <Trigger Property='IsPressed' Value='True'>
        <Setter TargetName='b' Property='Opacity' Value='0.75'/>
        <Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='b' Storyboard.TargetProperty='(UIElement.RenderTransform).(ScaleTransform.ScaleX)' To='0.97' Duration='ANIMATION_DURATION'/><DoubleAnimation Storyboard.TargetName='b' Storyboard.TargetProperty='(UIElement.RenderTransform).(ScaleTransform.ScaleY)' To='0.97' Duration='ANIMATION_DURATION'/></Storyboard></BeginStoryboard></Trigger.EnterActions>
        <Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='b' Storyboard.TargetProperty='(UIElement.RenderTransform).(ScaleTransform.ScaleX)' To='1' Duration='ANIMATION_DURATION'/><DoubleAnimation Storyboard.TargetName='b' Storyboard.TargetProperty='(UIElement.RenderTransform).(ScaleTransform.ScaleY)' To='1' Duration='ANIMATION_DURATION'/></Storyboard></BeginStoryboard></Trigger.ExitActions>
      </Trigger>
    </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType='CheckBox'>
  <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'>
    <Grid Background='Transparent' Margin='0,8'><Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition Width='48'/></Grid.ColumnDefinitions>
      <ContentPresenter VerticalAlignment='Center' Margin='0,0,10,0'/>
      <Border x:Name='rail' Grid.Column='1' Width='36' Height='20' HorizontalAlignment='Right' CornerRadius='10' Background='{DynamicResource Track}'>
        <Ellipse x:Name='knob' Width='14' Height='14' Margin='3' Fill='White' HorizontalAlignment='Left'><Ellipse.RenderTransform><TranslateTransform/></Ellipse.RenderTransform></Ellipse>
      </Border>
    </Grid>
    <ControlTemplate.Triggers>
      <Trigger Property='IsChecked' Value='True'>
        <Setter TargetName='rail' Property='Background' Value='{DynamicResource Accent}'/>
        <Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='knob' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' To='16' Duration='ANIMATION_DURATION'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation></Storyboard></BeginStoryboard></Trigger.EnterActions>
        <Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='knob' Storyboard.TargetProperty='(UIElement.RenderTransform).(TranslateTransform.X)' To='0' Duration='ANIMATION_DURATION'><DoubleAnimation.EasingFunction><CubicEase EasingMode='EaseOut'/></DoubleAnimation.EasingFunction></DoubleAnimation></Storyboard></BeginStoryboard></Trigger.ExitActions>
      </Trigger>
      <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='rail' Property='BorderBrush' Value='{DynamicResource Text}'/><Setter TargetName='rail' Property='BorderThickness' Value='1'/></Trigger>
    </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
</Style>
<ControlTemplate x:Key='HorizontalScrollTemplate' TargetType='ScrollBar'>
  <Track x:Name='PART_Track' Orientation='Horizontal'>
    <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageLeftCommand' Focusable='False'><RepeatButton.Template><ControlTemplate><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
    <Track.Thumb><Thumb MinWidth='24'><Thumb.Template><ControlTemplate><Border Height='4' VerticalAlignment='Center' CornerRadius='2' Background='{DynamicResource Track}'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
    <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageRightCommand' Focusable='False'><RepeatButton.Template><ControlTemplate><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
  </Track>
</ControlTemplate>
<Style TargetType='ScrollBar'>
  <Setter Property='Width' Value='6'/><Setter Property='Background' Value='Transparent'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
    <Track x:Name='PART_Track' Orientation='Vertical' IsDirectionReversed='True'>
      <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Focusable='False'><RepeatButton.Template><ControlTemplate><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
      <Track.Thumb><Thumb MinHeight='24'><Thumb.Template><ControlTemplate><Border Width='4' HorizontalAlignment='Center' CornerRadius='2' Background='{DynamicResource Track}'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
      <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Focusable='False'><RepeatButton.Template><ControlTemplate><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
    </Track>
  </ControlTemplate></Setter.Value></Setter>
  <Style.Triggers><Trigger Property='Orientation' Value='Horizontal'><Setter Property='Width' Value='Auto'/><Setter Property='Height' Value='6'/><Setter Property='Template' Value='{StaticResource HorizontalScrollTemplate}'/></Trigger></Style.Triggers>
</Style>
<Style TargetType='ComboBox'>
  <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Height' Value='34'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'>
    <Grid>
      <ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'>
        <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border x:Name='frame' Background='{DynamicResource Card}' BorderBrush='{DynamicResource Line}' BorderThickness='1' CornerRadius='8'/><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='frame' Property='Background' Value='{DynamicResource Hover}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template>
      </ToggleButton>
      <ContentPresenter Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' Margin='12,0,32,0' VerticalAlignment='Center' IsHitTestVisible='False'/>
      <Path Data='M0,0 L4,4 8,0' Stroke='{DynamicResource Muted}' StrokeThickness='1.5' StrokeStartLineCap='Round' StrokeEndLineCap='Round' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,12,0' IsHitTestVisible='False'/>
      <Popup x:Name='PART_Popup' IsOpen='{TemplateBinding IsDropDownOpen}' Placement='Bottom' AllowsTransparency='True' Focusable='False'>
        <Border Background='{DynamicResource Popup}' BorderBrush='{DynamicResource Track}' BorderThickness='1' CornerRadius='8' Padding='4' Margin='0,4,0,0' MinWidth='{TemplateBinding ActualWidth}'>
          <ScrollViewer MaxHeight='{TemplateBinding MaxDropDownHeight}' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer>
        </Border>
      </Popup>
    </Grid>
  </ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType='ComboBoxItem'>
  <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Padding' Value='10,7'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'><Border x:Name='item' CornerRadius='5' Padding='{TemplateBinding Padding}' Background='Transparent'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='item' Property='Background' Value='{DynamicResource Hover}'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='item' Property='Background' Value='{DynamicResource Card}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType='Slider'><Setter Property='Height' Value='30'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'><Grid Background='Transparent'><Border Height='3' CornerRadius='2' Background='{DynamicResource Track}' Margin='7,0'/><Track x:Name='PART_Track'><Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton><Track.Thumb><Thumb Width='14' Height='14'><Thumb.Template><ControlTemplate><Border CornerRadius='7' Background='{DynamicResource Accent}' BorderThickness='2' BorderBrush='{DynamicResource Card}'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton></Track></Grid></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>";
}
internal static class Glass {
    public static void Entrance(FrameworkElement element){if(!element.IsVisible||!SystemParameters.ClientAreaAnimation)return;var motion=new TranslateTransform();element.RenderTransform=motion;var ease=new CubicEase{EasingMode=EasingMode.EaseOut};motion.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(8,0,TimeSpan.FromMilliseconds(220)){EasingFunction=ease});element.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(180)));}
    public static Color Color(string hex){return (Color)ColorConverter.ConvertFromString(hex);}
    public static SolidColorBrush Brush(string hex){var b=new SolidColorBrush(Color(hex));b.Freeze();return b;}
    public static TextBlock Text(string text,double size=13,bool bold=false,bool muted=false,Thickness? margin=null){var t=new TextBlock{Text=text,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis,Margin=margin??new Thickness(0)};if(size>=18)TextOptions.SetTextFormattingMode(t,TextFormattingMode.Ideal);t.SetResourceReference(TextBlock.ForegroundProperty,muted?"Muted":"Text");return t;}
    public static Button Button(string title,Action action){var b=new Button{Content=title};System.Windows.Automation.AutomationProperties.SetName(b,title);b.Click+=delegate{action();};return b;}
    public static Button IconButton(string id,string name,Action action){var b=Button(name,action);var icon=Icon(id,16);icon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,"Text");b.Content=icon;b.Width=32;b.Height=32;b.Padding=new Thickness(0);return b;}
    public static System.Windows.Shapes.Path Icon(string id,double size=18){var data=Geometry.Parse(Symbols.Paths[id]).Clone();data.Transform=new ScaleTransform(size/24,size/24);var p=new System.Windows.Shapes.Path{Data=data,Width=size,Height=size};p.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,"Muted");return p;}
    public static Border Card(UIElement child,Thickness? margin=null){var b=new Border{Child=child,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1),Padding=new Thickness(16),Margin=margin??new Thickness(0)};b.SetResourceReference(Border.BackgroundProperty,"Card");b.SetResourceReference(Border.BorderBrushProperty,"Line");return b;}
    public static Grid Pair(UIElement left,UIElement right){var g=new Grid();g.ColumnDefinitions.Add(new ColumnDefinition());g.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});g.Children.Add(left);Grid.SetColumn(right,1);g.Children.Add(right);return g;}
}
}
