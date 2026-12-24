using static AnikiVisualPackCreator.Localization.ExpertPaletteText;
using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Markup;
using TextBox = System.Windows.Controls.TextBox;
using Keyboard = System.Windows.Input.Keyboard;
using ModifierKeys = System.Windows.Input.ModifierKeys;
using Slider = System.Windows.Controls.Slider;
namespace AnikiVisualPackCreator;
public sealed class ColorStudioControl : UserControl
{
    readonly Grid square = new() { Height = 122, ClipToBounds = true, Focusable = true };
    readonly Border hueLayer = new();
    readonly Canvas cursorLayer = new() { IsHitTestVisible = false };
    readonly Grid cursor = new() { Width = 15, Height = 15 };
    readonly Slider hue = new() { Minimum = 0, Maximum = 360, IsMoveToPointEnabled = true, SmallChange = 1, LargeChange = 10 };
    readonly Slider alpha = new() { Minimum = 0, Maximum = 100, IsMoveToPointEnabled = true };
    readonly TextBox hex = new() { MinWidth = 80, Height = 32 };
    readonly TextBlock alphaValue = new() { VerticalAlignment = VerticalAlignment.Center };
    double h, s, v;
    byte a;
    bool syncing;
    public event Action<Color>? ColorChanged;
    public ColorStudioControl(Color initial, bool allowOpacity = true, StackPanel? opacityHost = null, double? pickerHeight = null, bool expertButtons = false)
    {
        var root = new StackPanel { Margin = new Thickness(0,4,0,3) };
        if (opacityHost != null) square.Height = 150;
        if (pickerHeight.HasValue) square.Height = pickerHeight.Value;
        root.Children.Add(square);
        square.Children.Add(hueLayer);
        square.Children.Add(new Border { Background = new LinearGradientBrush(Colors.White, Colors.Transparent, 0) });
        square.Children.Add(new Border { Background = new LinearGradientBrush(Colors.Transparent, Colors.Black, 90) });
        cursor.Children.Add(new Ellipse { Stroke = Brushes.Black, StrokeThickness = 2 });
        cursor.Children.Add(new Ellipse { Stroke = Brushes.White, StrokeThickness = 2, Margin = new Thickness(2) });
        cursorLayer.Children.Add(cursor); square.Children.Add(cursorLayer);
        square.MouseLeftButtonDown += (_, e) => { square.Focus(); square.CaptureMouse(); Move(e.GetPosition(square)); e.Handled = true; };
        square.MouseMove += (_, e) => { if (square.IsMouseCaptured) Move(e.GetPosition(square)); };
        square.MouseLeftButtonUp += (_, e) => { if (square.IsMouseCaptured) { square.ReleaseMouseCapture(); e.Handled = true; } };
        square.SizeChanged += (_, _) => Draw();
        square.KeyDown += (_, e) =>
        {
            var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? .05 : .01;
            switch (e.Key)
            {
                case Key.Left: s = Math.Clamp(s-step,0,1); break;
                case Key.Right: s = Math.Clamp(s+step,0,1); break;
                case Key.Up: v = Math.Clamp(v+step,0,1); break;
                case Key.Down: v = Math.Clamp(v-step,0,1); break;
                default: return;
            }
            Commit(); e.Handled = true;
        };
        root.Children.Add(new TextBlock { Text=T("Teinte"), Margin=new Thickness(0,6,0,0) });
        hue.Template = (ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>
          <Grid Height='23' Background='Transparent'>
            <Border Height='9' Margin='7,0' CornerRadius='4.5'>
              <Border.Background><LinearGradientBrush StartPoint='0,0.5' EndPoint='1,0.5'><GradientStop Color='Red' Offset='0'/><GradientStop Color='Yellow' Offset='0.166667'/><GradientStop Color='Lime' Offset='0.333333'/><GradientStop Color='Cyan' Offset='0.5'/><GradientStop Color='Blue' Offset='0.666667'/><GradientStop Color='Magenta' Offset='0.833333'/><GradientStop Color='Red' Offset='1'/></LinearGradientBrush></Border.Background>
            </Border>
            <Track x:Name='PART_Track'>
              <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
              <Track.Thumb><Thumb Width='16' Height='20' Background='{Binding Foreground, RelativeSource={RelativeSource AncestorType={x:Type Slider}}}'><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Width='14' Height='17' Fill='{TemplateBinding Background}' Stroke='White' StrokeThickness='2'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
              <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
            </Track>
          </Grid></ControlTemplate>");
        root.Children.Add(hue);
        var top = new DockPanel { Margin = new Thickness(0,3,0,3) };
        var copy = new Button { Content = Loc.Get("ColorStudioCopy"), Margin=new Thickness(6,0,0,0), Padding=new Thickness(8,3,8,3) };
        if (expertButtons)
        {
            copy.SetResourceReference(StyleProperty,"ExpertUtilityButton");
            ExpertPaletteWindow.SetButtonIcon(copy,"M 8,8 H 20 V 21 H 8 Z M 16,8 V 3 H 3 V 16 H 8");
        }
        copy.Click += (_, _) => { CommitHex(); try { System.Windows.Clipboard.SetText(hex.Text); } catch { } };
        DockPanel.SetDock(copy,Dock.Right); top.Children.Add(copy); top.Children.Add(hex); root.Children.Add(top);
        if (allowOpacity)
        {
            var opacity = new DockPanel { Margin=new Thickness(0,4,0,0) };
            DockPanel.SetDock(alphaValue,Dock.Right); opacity.Children.Add(alphaValue);
            opacity.Children.Add(new TextBlock { Text=T("Opacité de la couleur"),  VerticalAlignment=VerticalAlignment.Center });
            var host = opacityHost ?? root;
            host.Children.Add(opacity); host.Children.Add(alpha);
        }
        Content = root; Set(initial);
        hue.ValueChanged += (_, _) => { if (!syncing) { h=hue.Value; Commit(); } };
        alpha.ValueChanged += (_, _) => { if (!syncing) { a=(byte)Math.Round(alpha.Value/100.0*255,MidpointRounding.AwayFromZero); Commit(); } };
        hex.LostKeyboardFocus += (_, _) => CommitHex();
        hex.KeyDown += (_, e) => { if (e.Key==Key.Enter) { CommitHex(); e.Handled=true; } else if (e.Key==Key.Escape) { Draw(); e.Handled=true; } };
    }
    void CommitHex()
    {
        if (syncing) return;
        var text=hex.Text.Trim();
        var old=Hsv(h,s,v,a);
        if (!System.Text.RegularExpressions.Regex.IsMatch(text,@"^#[0-9a-fA-F]{6}$")) { Draw(); return; }
        var color=(Color)ColorConverter.ConvertFromString(text); color.A=a;
        if (color!=old) { Set(color); ColorChanged?.Invoke(color); } else Draw();
    }
    void Move(Point point) { s=Math.Clamp(point.X/Math.Max(1,square.ActualWidth),0,1); v=1-Math.Clamp(point.Y/Math.Max(1,square.ActualHeight),0,1); Commit(); }
    void Set(Color color)
    {
        a=color.A; double r=color.R/255.0,g=color.G/255.0,b=color.B/255.0;
        var max=Math.Max(r,Math.Max(g,b)); var min=Math.Min(r,Math.Min(g,b)); var d=max-min; v=max; s=max==0?0:d/max;
        h=d==0?0:max==r?60*((g-b)/d%6):max==g?60*((b-r)/d+2):60*((r-g)/d+4); if(h<0)h+=360; Draw();
    }
    static Color Hsv(double h,double s,double v,byte a)
    {
        h=(h%360+360)%360;
        var c=v*s; var x=c*(1-Math.Abs(h/60%2-1)); var m=v-c;
        var rgb=h<60?(c,x,0d):h<120?(x,c,0d):h<180?(0d,c,x):h<240?(0d,x,c):h<300?(x,0d,c):(c,0d,x);
        return Color.FromArgb(a,(byte)Math.Round((rgb.Item1+m)*255),(byte)Math.Round((rgb.Item2+m)*255),(byte)Math.Round((rgb.Item3+m)*255));
    }
    void Commit() { Draw(); ColorChanged?.Invoke(Hsv(h,s,v,a)); }
    void Draw()
    {
        syncing=true;
        var color=Hsv(h,s,v,a); var pure=new SolidColorBrush(Hsv(h,1,1,255));
        hueLayer.Background=pure; hue.Foreground=pure;
        hex.Text=$"#{color.R:X2}{color.G:X2}{color.B:X2}"; hue.Value=h; alpha.Value=a/2.55; alphaValue.Text=$"{a/2.55:0} %";
        Canvas.SetLeft(cursor,Math.Clamp(s*square.ActualWidth-7.5,0,Math.Max(0,square.ActualWidth-15)));
        Canvas.SetTop(cursor,Math.Clamp((1-v)*square.ActualHeight-7.5,0,Math.Max(0,square.ActualHeight-15)));
        syncing=false;
    }
}
