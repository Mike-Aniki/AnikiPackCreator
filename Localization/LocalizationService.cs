using System.Globalization;
using System.Windows;

namespace AnikiVisualPackCreator.Localization;

public static class LocalizationService
{
    private const string EnglishDictionary = "Localization/Strings.en-US.xaml";

    public static string ActiveLanguage { get; private set; } = "en";

    public static void Initialize(string? preferredLanguage = null)
    {
        TryLoadDictionary(EnglishDictionary);

        var language = ResolveLanguage(preferredLanguage);
        var localizedDictionary = language switch
        {
            "fr" => "Localization/Strings.fr-FR.xaml",
            "es" => "Localization/Strings.es-ES.xaml",
            "de" => "Localization/Strings.de-DE.xaml",
            "pt-BR" => "Localization/Strings.pt-BR.xaml",
            "pt-PT" => "Localization/Strings.pt-PT.xaml",
            _ => null
        };

        if (localizedDictionary is not null && TryLoadDictionary(localizedDictionary))
        {
            ActiveLanguage = language;
        }
        else
        {
            ActiveLanguage = "en";
        }
    }

    internal static string ResolveLanguage(string? preferredLanguage)
    {
        return (preferredLanguage ?? CultureInfo.CurrentUICulture.Name).ToLowerInvariant() switch
        {
            "pt-br" => "pt-BR",
            var language when language == "pt" || language.StartsWith("pt-", StringComparison.Ordinal) => "pt-PT",
            var language when language == "de" || language.StartsWith("de-", StringComparison.Ordinal) => "de",
            var language when language == "fr" || language.StartsWith("fr-", StringComparison.Ordinal) => "fr",
            var language when language == "es" || language.StartsWith("es-", StringComparison.Ordinal) => "es",
            _ => "en"
        };
    }

    public static string Get(string key)
    {
        try
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher is not null && !dispatcher.CheckAccess())
                return dispatcher.Invoke(() => Get(key));

            return (Application.Current?.TryFindResource(key)?.ToString() ?? key).Replace("\\n", "\n");
        }
        catch
        {
            return key;
        }
    }

    public static string Format(string key, params object?[] args)
    {
        return string.Format(CultureInfo.CurrentCulture, Get(key), args);
    }

    private static bool TryLoadDictionary(string relativePath)
    {
        try
        {
            var dictionary = new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/AnikiPackCreator;component/{relativePath}", UriKind.Absolute)
            };

            Application.Current.Resources.MergedDictionaries.Add(dictionary);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
