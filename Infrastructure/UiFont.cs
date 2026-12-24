using System.Windows.Media;

namespace AnikiVisualPackCreator.Infrastructure;

// Brand font, also the default font of Aniki ReMake: windows and drawn previews use the same one
internal static class UiFont
{
    internal static readonly System.Windows.Media.FontFamily Family = new(new Uri("pack://application:,,,/Assets/Fonts/"), "./#Geist, Segoe UI");
    internal static readonly Typeface Regular = new(Family, System.Windows.FontStyles.Normal, System.Windows.FontWeights.Normal, System.Windows.FontStretches.Normal);
}
