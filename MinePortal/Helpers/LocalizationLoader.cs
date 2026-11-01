using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;

namespace MinePortal.Helpers;

public static class LocalizationLoader
{
    public static IReadOnlyList<string> SupportedLanguages { get; } =
        ["English", "Deutsch", "Español", "Français"];

    public static string Normalize(string? language) =>
        !string.IsNullOrWhiteSpace(language) && SupportedLanguages.Contains(language)
            ? language
            : "English";

    public static void Apply(string? language)
    {
        var application = Application.Current;
        if (application is null)
        {
            return;
        }

        var source = Normalize(language) switch
        {
            "Deutsch" => "avares://MinePortal/Assets/Localization/Strings.de.axaml",
            "Español" => "avares://MinePortal/Assets/Localization/Strings.es.axaml",
            "Français" => "avares://MinePortal/Assets/Localization/Strings.fr.axaml",
            _ => "avares://MinePortal/Assets/Localization/Strings.en.axaml"
        };

        try
        {
            var dictionary = new ResourceInclude(new Uri("avares://MinePortal/"))
            {
                Source = new Uri(source)
            };

            var merged = application.Resources.MergedDictionaries;
            foreach (var existing in merged.Where(IsLanguageDictionary).ToList())
            {
                merged.Remove(existing);
            }

            merged.Add(dictionary);
        }
        catch
        {
            // Headless tests and missing assets should not fail settings load.
        }
    }

    private static bool IsLanguageDictionary(IResourceProvider provider) =>
        provider is ResourceInclude include
        && include.Source is not null
        && include.Source.OriginalString.Contains(
            "/Assets/Localization/Strings.",
            StringComparison.OrdinalIgnoreCase);
}
