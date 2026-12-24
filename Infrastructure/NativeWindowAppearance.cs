using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using AnikiVisualPackCreator.Services;

namespace AnikiVisualPackCreator.Infrastructure;

internal static class NativeWindowAppearance
{
    private const int UseImmersiveDarkMode = 20;
    private const int CornerPreference = 33;
    private const int CaptionColor = 35;
    private const int TextColor = 36;

    internal static void Apply(Window window)
    {
        if (SystemParameters.HighContrast) return;
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        try
        {
            var enabled = CreatorTheme.IsLight ? 0 : 1;
            if (DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref enabled, sizeof(int)) < 0)
            {
                // Older Windows 10 builds used attribute 19.
                DwmSetWindowAttribute(handle, 19, ref enabled, sizeof(int));
            }

            // COLORREF is 0x00BBGGRR. Explicit caption colors also work when
            // Windows itself uses a light theme (supported on Windows 11).
            var background = CaptionBrush(window, "WindowBrush", 0x0017110D);
            var foreground = CaptionBrush(window, "TextBrush", 0x00FAF7F4);
            DwmSetWindowAttribute(handle, CaptionColor, ref background, sizeof(int));
            DwmSetWindowAttribute(handle, TextColor, ref foreground, sizeof(int));
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    private static int CaptionBrush(Window window, string key, int fallback) =>
        window.TryFindResource(key) is SolidColorBrush brush
            ? brush.Color.R | (brush.Color.G << 8) | (brush.Color.B << 16)
            : fallback;

    internal static void SetRoundedCorners(Window window, bool rounded)
    {
        if (SystemParameters.HighContrast) return;
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        try
        {
            var preference = rounded ? 2 : 1;
            DwmSetWindowAttribute(handle, CornerPreference, ref preference, sizeof(int));
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
