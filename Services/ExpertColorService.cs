using static AnikiVisualPackCreator.Localization.ExpertPaletteText;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
namespace AnikiVisualPackCreator.Services;
public static class ExpertColorService
{
    static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";
    static readonly HashSet<string> Types = new() { "Color", "SolidColorBrush", "LinearGradientBrush", "RadialGradientBrush" };
    public static Dictionary<string, XElement> Resources(string xaml) =>
        XDocument.Parse(xaml).Root!.Elements().Where(e => e.Attribute(X+"Key") != null)
        .ToDictionary(e => (string)e.Attribute(X+"Key")!, e => new XElement(e));
    public static string Apply(string xaml, Dictionary<string,string>? overrides)
    {
        var doc=XDocument.Parse(xaml,LoadOptions.PreserveWhitespace);
        overrides ??= new();
        // Pills are derived from the palette, but only their own settings change them in expert mode
        if(overrides.Count>0)
        {
            var palette=Resources(xaml);
            foreach(var pill in new[]{"AnikiPillBackgroundBrush","AnikiPillTextBrush"})
                if(!overrides.ContainsKey(pill)&&palette.TryGetValue(pill,out var derived))
                    doc.Root!.Elements().Single(e=>(string?)e.Attribute(X+"Key")==pill).ReplaceWith(Resolve(derived,palette));
        }
        foreach(var item in overrides)
        {
            if(RetiredColorResources.IgnoresOverride(item.Key))continue;
            if(item.Key=="CoverFlash_Core")SpreadCardLight(doc.Root!,item.Value);
            var original=doc.Root!.Elements().SingleOrDefault(e=>(string?)e.Attribute(X+"Key")==item.Key)
                ?? throw new InvalidDataException(T("Ressource inconnue : ")+item.Key);
            var replacement=XElement.Parse(item.Value);
            Validate(original,replacement,item.Key);
            original.ReplaceWith(replacement);
        }
        if(overrides.ContainsKey("TextHighlightBrush"))SpreadHighlight(doc.Root!,overrides);
        // One Creator control drives every theme shade; retain each brush's alpha profile.
        var resources=Resources(doc.ToString(SaveOptions.DisableFormatting));
        MirrorBrush(doc.Root!, resources, "ActiveButtonForegroundBrush", "GameImageSourceTabActiveForeground");

        SyncAnimatedOutline(doc.Root!,resources,overrides);

        if(resources.TryGetValue("ShadeBottom",out var bottom))
        {
            var source=Resolve(bottom,resources).DescendantsAndSelf().Attributes("Color")
                .Select(a=>(System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(a.Value))
                .OrderByDescending(c=>c.A).FirstOrDefault();
            foreach(var shade in new[]{"ShadeBackground","ShadeBackgroundDetails"})
            {
                if(!resources.TryGetValue(shade,out var background))continue;
                var target=Resolve(background,resources);
                foreach(var attribute in target.DescendantsAndSelf().Attributes("Color"))
                {
                    var original=(System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(attribute.Value);
                    attribute.Value=System.Windows.Media.Color.FromArgb(original.A,source.R,source.G,source.B).ToString();
                }
                doc.Root!.Elements().Single(e=>(string?)e.Attribute(X+"Key")==shade).ReplaceWith(target);
            }
            // The default My games view paints its shades straight from these colours
            if(overrides.ContainsKey("ShadeBottom"))
                for(var i=0;i<5;i++)
                {
                    var stop=doc.Root!.Elements().SingleOrDefault(e=>(string?)e.Attribute(X+"Key")=="ShadeBottom_Stop"+i);
                    if(stop==null)continue;
                    var original=(System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(stop.Value);
                    stop.Value=System.Windows.Media.Color.FromArgb(original.A,source.R,source.G,source.B).ToString();
                }
        }
        return doc.ToString(SaveOptions.DisableFormatting);
    }
    // Hub titles and statistics have their own colours: they follow the highlighted text, as in simple mode.
    private static void SpreadHighlight(XElement root,Dictionary<string,string> overrides)
    {
        XElement? Find(string key)=>root.Elements().SingleOrDefault(e=>(string?)e.Attribute(X+"Key")==key);
        var color=Find("TextHighlightBrush")?.DescendantsAndSelf().Attributes("Color").Select(a=>a.Value).FirstOrDefault(value=>!value.StartsWith('{'));
        if(color==null)return;
        foreach(var key in new[]{"TextHighlight","TextHighlightStatView","TextHighlightNewsView","TextHubPercentAchievement","TextHubBannerCardTitle","TextHubSuggestedGameBanner","TextOnMediaHighlight"})
            if(!overrides.ContainsKey(key)&&Find(key) is {} target)target.Value=color;
    }
    // The moving outline of the theme is painted from GameFocus_Left (sheen) and GameFocus_Right (edge),
    // not from the two brushes: an edited brush has to reach these colours too.
    private static void SyncAnimatedOutline(XElement root,Dictionary<string,XElement> resources,Dictionary<string,string> overrides)
    {
        const string contour="FocusGameBorderBrush",animated="AnimatedFocusGameBorderBrush";
        var fromAnimated=overrides.ContainsKey(animated);
        if(!fromAnimated&&!overrides.ContainsKey(contour))return;
        if(!resources.TryGetValue(fromAnimated?animated:contour,out var edited))return;
        var brush=Resolve(edited,resources);
        var stops=brush.Elements().Where(e=>e.Name.LocalName=="GradientStop")
            .Select(e=>(Color:(string?)e.Attribute("Color")??"",Offset:double.TryParse((string?)e.Attribute("Offset"),NumberStyles.Float,CultureInfo.InvariantCulture,out var offset)?offset:0))
            .Where(stop=>stop.Color.Length>0).OrderBy(stop=>stop.Offset).ToList();
        if(stops.Count==0&&(string?)brush.Attribute("Color") is {} solid)stops.Add((solid,0));
        if(stops.Count==0)return;
        var sheen=fromAnimated?stops.OrderBy(stop=>Math.Abs(stop.Offset-.5)).First().Color:stops[0].Color;
        var edge=fromAnimated?stops[0].Color:stops[^1].Color;
        // The still border keeps its own colours when only the sheen was edited
        if(fromAnimated&&!overrides.ContainsKey(contour)&&resources.TryGetValue(contour,out var still))
            root.Elements().Single(e=>(string?)e.Attribute(X+"Key")==contour).ReplaceWith(Resolve(still,resources));
        foreach(var (key,color) in new[]{("GameFocus_Left",sheen),("GameFocus_AnimatedContrast",sheen),("GameFocus_Right",edge)})
            if(root.Elements().SingleOrDefault(e=>(string?)e.Attribute(X+"Key")==key) is {} target)target.Value=color;
    }
    // The light crossing a selected card is a fade of five colours around CoverFlash_Core:
    // one setting drives them all, each keeping its share of the intensity.
    private static void SpreadCardLight(XElement root,string value)
    {
        static System.Windows.Media.Color Read(string text)=>(System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(text.Trim());
        XElement? Find(string key)=>root.Elements().SingleOrDefault(e=>(string?)e.Attribute(X+"Key")==key);
        if(Find("CoverFlash_Core") is not {} core)return;
        var color=Read(XElement.Parse(value).Value);var before=Math.Max(1,(int)Read(core.Value).A);
        foreach(var key in new[]{"CoverFlash_Transparent","CoverFlash_VerySoft","CoverFlash_Soft","CoverFlash_Tail"})
            if(Find(key) is {} part)
                part.Value=System.Windows.Media.Color.FromArgb((byte)Math.Min(255,Math.Round(Read(part.Value).A*color.A/(double)before)),color.R,color.G,color.B).ToString();
    }
    private static void MirrorBrush(XElement root, Dictionary<string, XElement> resources, string sourceKey, string targetKey)
    {
        if (!resources.TryGetValue(sourceKey, out var source))
            return;

        var mirror = new XElement(source);
        mirror.SetAttributeValue(X + "Key", targetKey);
        var existing = root.Elements().SingleOrDefault(element => (string?)element.Attribute(X + "Key") == targetKey);
        if (existing == null)
            root.Add(mirror);
        else
            existing.ReplaceWith(mirror);
    }

    public static void Validate(XElement original,XElement value,string key)
    {
        if(!Types.Contains(original.Name.LocalName)||!Types.Contains(value.Name.LocalName)||
           value.Name.Namespace!=original.Name.Namespace||(string?)value.Attribute(X+"Key")!=key||
           (original.Name.LocalName=="Color")!=(value.Name.LocalName=="Color"))
            throw new InvalidDataException(T("Type de ressource incorrect : ")+key);
        foreach(var child in value.Elements().Where(e=>e.Name.LocalName!="GradientStop"))
            if(!original.Elements().Any(e=>SameMarkup(e,child)))throw new InvalidDataException(T("La transformation du thème doit être conservée."));
        foreach(var e in new[]{value}.Concat(value.Elements().Where(e=>e.Name.LocalName=="GradientStop")))
        {
            if(e!=value && e.Name.LocalName!="GradientStop")throw new InvalidDataException(T("Élément non autorisé."));
            foreach(var a in e.Attributes().Where(a=>!a.IsNamespaceDeclaration))
            {
                if(a.Name==X+"Key" && e==value)continue;
                if(a.Name.Namespace!=XNamespace.None)throw new InvalidDataException(T("Attribut non autorisé."));
                switch(a.Name.LocalName)
                {
                    case "Color": CheckColor(a.Value);break;
                    case "MappingMode": if(a.Value!="RelativeToBoundingBox" && a.Value!="Absolute")throw new InvalidDataException(T("Mode de dégradé incorrect."));break;
                    case "Offset":case "Opacity":case "RadiusX":case "RadiusY":
                        if(!double.TryParse(a.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)||!double.IsFinite(n)||n<0||n>1)
                            throw new InvalidDataException(T("Position/opacité : valeur entre 0 et 1 requise."));break;
                    case "StartPoint":case "EndPoint":case "Center":case "GradientOrigin":
                        var parts=a.Value.Split(',');
                        if(parts.Length!=2||parts.Any(p=>!double.TryParse(p,NumberStyles.Float,CultureInfo.InvariantCulture,out var v)||!double.IsFinite(v)))
                            throw new InvalidDataException(T("Point incorrect."));break;
                    default:throw new InvalidDataException(T("Attribut non autorisé : ")+a.Name);
                }
            }
        }
        if(value.Name.LocalName=="Color")CheckColor(value.Value);
        if(value.Name.LocalName.EndsWith("GradientBrush") && value.Elements().Count(e=>e.Name.LocalName=="GradientStop")<2)
            throw new InvalidDataException(T("Un dégradé nécessite au moins deux points."));
    }
    // Formatting whitespace is not part of a brush transformation. Keep its actual markup protected.
    static bool SameMarkup(XElement left,XElement right)=>XNode.DeepEquals(
        XElement.Parse(left.ToString(SaveOptions.DisableFormatting)),XElement.Parse(right.ToString(SaveOptions.DisableFormatting)));
    static void CheckColor(string color)
    {
        if(!Regex.IsMatch(color,@"^#(?:[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$"))
            throw new InvalidDataException(T("Couleur attendue : #RRGGBB ou #AARRGGBB."));
    }
    public static void RemoveAffectedOverrides(string before,string after,Dictionary<string,string> overrides)
    {
        var old=Resources(before);var next=Resources(after);
        var changed=next.Keys.Where(k=>!old.TryGetValue(k,out var e)||!XNode.DeepEquals(e,next[k])).ToHashSet();
        bool added;
        do {
            added=false;
            foreach(var item in next)
                if(!changed.Contains(item.Key) && Regex.Matches(item.Value.ToString(),@"\{(?:DynamicResource|StaticResource) ([^}]+)\}")
                    .Any(m=>changed.Contains(m.Groups[1].Value)))added|=changed.Add(item.Key);
        }while(added);
        foreach(var key in changed)overrides.Remove(key);
    }
    public static XElement Resolve(XElement element,Dictionary<string,XElement> resources)
    {
        var copy=new XElement(element);
        foreach(var a in copy.DescendantsAndSelf().Attributes().Where(a=>a.Name.LocalName=="Color").ToList())
        {
            var m=Regex.Match(a.Value,@"^\{(?:DynamicResource|StaticResource) ([^}]+)\}$");
            if(m.Success && resources.TryGetValue(m.Groups[1].Value,out var color))a.Value=color.Value.Trim();
            else if(m.Success && m.Groups[1].Value == "PageDotsFocus")a.Value="#E6FFFFFF";
            else if(m.Success && m.Groups[1].Value == "PageDotsBackground")a.Value="#66FFFFFF";
        }
        return copy;
    }
}


