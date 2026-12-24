using Loc = AnikiVisualPackCreator.Localization.LocalizationService;
using System.Reflection;

namespace AnikiVisualPackCreator.Services;

public static class ColorPackTemplateService
{
    private const string ResourceName = "AnikiPackCreator.GoldenGraphiteTemplate.xaml";

    public static string LoadReferenceTemplate()
    {
        var assembly = typeof(ColorPackTemplateService).Assembly;
        using var stream = assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException(Loc.Get("CreatorTemplateMissing"));
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
