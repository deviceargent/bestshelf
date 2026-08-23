using System.Globalization;
using System.Text.Json;

namespace DropShelf;

/// <summary>
/// Carga las cadenas de UI del JSON de idioma que mejor coincida con el idioma
/// de interfaz del sistema (CultureInfo.CurrentUICulture), con fallback a inglés.
/// Los archivos viven embebidos en i18n/&lt;idioma&gt;.json (es-AR cae a es, etc.).
/// </summary>
internal static class Localizer
{
    private const string FallbackLanguage = "en";

    private static readonly Lazy<Dictionary<string, string>> Strings = new(LoadStrings);

    internal static string T(string key) =>
        Strings.Value.TryGetValue(key, out var value) ? value : key;

    private static Dictionary<string, string> LoadStrings()
    {
        // Inglés como base; el idioma detectado sobreescribe encima.
        var merged = LoadFile(FallbackLanguage) ?? new Dictionary<string, string>();
        foreach (var candidate in LanguageCandidates())
        {
            if (LoadFile(candidate) is not { } strings) continue;
            foreach (var (key, value) in strings)
                merged[key] = value;
        }
        return merged;
    }

    private static IEnumerable<string> LanguageCandidates()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var culture = CultureInfo.CurrentUICulture;
             !string.IsNullOrEmpty(culture.Name);
             culture = culture.Parent)
        {
            if (seen.Add(culture.Name)) yield return culture.Name;
        }
        // zh-CN tiene por padre zh-Hans; cubrimos también el genérico "zh".
        if (CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase) && seen.Add("zh"))
            yield return "zh";
    }

    private static Dictionary<string, string>? LoadFile(string language)
    {
        try
        {
            var assembly = typeof(Localizer).Assembly;
            using var stream = assembly.GetManifestResourceStream($"DropShelf.i18n.{language}.json");
            if (stream == null) return null;
            using var reader = new StreamReader(stream);
            return JsonSerializer.Deserialize<Dictionary<string, string>>(reader.ReadToEnd());
        }
        catch
        {
            return null;
        }
    }
}
