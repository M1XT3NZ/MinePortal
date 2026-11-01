using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;

namespace MinePortal.Helpers;

public static class LocalizationLoader
{
    public static IReadOnlyList<string> SupportedLanguages { get; } =
        ["English", "Deutsch", "Español", "Français"];

    public static event EventHandler? LanguageChanged;

    public static string CurrentLanguage { get; private set; } = "English";

    public static string Normalize(string? language) =>
        !string.IsNullOrWhiteSpace(language) && SupportedLanguages.Contains(language)
            ? language
            : "English";

    public static string Get(string key, string? fallback = null)
    {
        if (Application.Current is { } application
            && application.TryGetResource(key, application.ActualThemeVariant, out var value)
            && value is string text
            && !string.IsNullOrWhiteSpace(text))
        {
            return text;
        }

        return fallback ?? key;
    }

    public static string Format(string key, string fallbackTemplate, params object[] args)
    {
        var template = Get(key, fallbackTemplate);
        try
        {
            return string.Format(template, args);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    public static void Apply(string? language)
    {
        var normalized = Normalize(language);
        var application = Application.Current;
        if (application is null)
        {
            if (!string.Equals(CurrentLanguage, normalized, StringComparison.Ordinal))
            {
                CurrentLanguage = normalized;
                LanguageChanged?.Invoke(null, EventArgs.Empty);
            }

            return;
        }

        if (string.Equals(CurrentLanguage, normalized, StringComparison.Ordinal)
            && HasLoadedLanguageDictionary(application))
        {
            return;
        }

        var source = normalized switch
        {
            "Deutsch" => "avares://MinePortal/Assets/Localization/Strings.de.axaml",
            "Español" => "avares://MinePortal/Assets/Localization/Strings.es.axaml",
            "Français" => "avares://MinePortal/Assets/Localization/Strings.fr.axaml",
            _ => "avares://MinePortal/Assets/Localization/Strings.en.axaml"
        };

        try
        {
            IResourceProvider dictionary;
            try
            {
                dictionary = (IResourceDictionary)AvaloniaXamlLoader.Load(new Uri(source));
            }
            catch
            {
                dictionary = new ResourceInclude(new Uri("avares://MinePortal/"))
                {
                    Source = new Uri(source)
                };
            }

            var merged = application.Resources.MergedDictionaries;
            foreach (var existing in merged.Where(IsLanguageDictionary).ToList())
            {
                merged.Remove(existing);
            }

            merged.Add(dictionary);
            CurrentLanguage = normalized;
            LanguageChanged?.Invoke(null, EventArgs.Empty);
        }
        catch
        {
            CurrentLanguage = normalized;
            // Headless tests and missing assets should not fail settings load.
        }
    }

    private static bool HasLoadedLanguageDictionary(Application application) =>
        application.Resources.MergedDictionaries.Any(IsLanguageDictionary);

    private static bool IsLanguageDictionary(IResourceProvider provider)
    {
        if (provider is ResourceInclude include
            && include.Source is not null
            && include.Source.OriginalString.Contains(
                "/Assets/Localization/Strings.",
                StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // AvaloniaXamlLoader returns ResourceDictionary without Source metadata.
        return provider is ResourceDictionary dictionary
               && dictionary.TryGetResource("Settings.AutosaveOn", ThemeVariant.Default, out _);
    }
}
