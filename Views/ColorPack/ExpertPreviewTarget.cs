using System.Windows;
using System.Windows.Media;
using System.Text.RegularExpressions;
using AnikiVisualPackCreator.Services;
namespace AnikiVisualPackCreator;

// Metadata belongs to the Creator UI, not to the theme or its exported palette.
public static class ExpertPreviewTarget
{
    public static readonly DependencyProperty KeysProperty=DependencyProperty.RegisterAttached("Keys",typeof(string),typeof(ExpertPreviewTarget),new PropertyMetadata(""));
    public static readonly DependencyProperty SceneProperty=DependencyProperty.RegisterAttached("Scene",typeof(string),typeof(ExpertPreviewTarget),new FrameworkPropertyMetadata("",FrameworkPropertyMetadataOptions.Inherits));
    public static void SetKeys(DependencyObject element,string value)=>element.SetValue(KeysProperty,value);
    public static string GetKeys(DependencyObject element)=>(string)element.GetValue(KeysProperty);
    public static void SetScene(DependencyObject element,string value)=>element.SetValue(SceneProperty,value);
    public static string GetScene(DependencyObject element)=>(string)element.GetValue(SceneProperty);
    internal static IEnumerable<FrameworkElement> Elements(DependencyObject parent)
    {
        if(parent is FrameworkElement element)yield return element;
        foreach(var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
            foreach(var descendant in Elements(child))yield return descendant;
    }
    internal static HashSet<string> AffectedKeys(string xaml,string resource)
    {
        var keys=new HashSet<string>{resource};
        var resources=ExpertColorService.Resources(xaml);bool added;
        do
        {
            added=false;
            if(!resources.ContainsKey("CinematicOverlayTintBrush")&&keys.Contains("SecondaryViewBackground_Mid"))added|=keys.Add("CinematicOverlayTintBrush");
            foreach(var alias in new[]{("OverlayMenu_Mid","AnikiSettingsFlatRowBackground"),("OverlayMenu_Mid","AnikiCardBaseBrush"),("ShadeBottom","ShadeBackgroundDetails"),("OverlayMenu_Mid","AnikiCardBannerBrush"),("OverlayMenu_Mid","AnikiOverlayMid65Brush"),("OverlayMenu_Mid","AnikiSettingsFlatRowFocus"),("OverlayMenu_Bottom","AnikiSettingsChoiceBackground"),("OverlayMenu_Bottom","AnikiSettingsChoiceFocus"),("TextColor","AnikiSettingsFlatRowLine"),("TextColorDark","PreviewDarkTextBrush"),("OverlayMenu_Mid","ArtworkCardBaseBrush"),("TextBrush","OnArtworkBrush"),("TextHighlightBrush","OnArtworkHighlightBrush"),("TextHighlightBrush","HubCardLabelBrush"),("TextHubBannerCardTitleBrush","PreviewPlayerTitleBrush"),("TextHubBannerCardBottomBrush","PreviewPlayerTextBrush")})
                if(keys.Contains(alias.Item1))added|=keys.Add(alias.Item2);
            foreach(var entry in resources)
                if(!keys.Contains(entry.Key)&&Regex.Matches(entry.Value.ToString(),@"\{(?:DynamicResource|StaticResource) ([^}]+)\}")
                    .Any(m=>keys.Contains(m.Groups[1].Value)))added|=keys.Add(entry.Key);
        }while(added);
        return keys;
    }
    internal static IEnumerable<FrameworkElement> Matches(DependencyObject root,HashSet<string> keys)=>
        Elements(root).Where(element=>GetKeys(element).Split(' ',StringSplitOptions.RemoveEmptyEntries).Any(keys.Contains));
    internal static bool Displayed(FrameworkElement element,FrameworkElement root)
    {
        if(element.ActualWidth<=0||element.ActualHeight<=0)return false;
        DependencyObject? current=element;
        while(current!=null)
        {
            if(current is UIElement ui&&ui.Visibility!=Visibility.Visible)return false;
            if(ReferenceEquals(current,root))return true;
            current=VisualTreeHelper.GetParent(current);
        }
        return false;
    }
}
