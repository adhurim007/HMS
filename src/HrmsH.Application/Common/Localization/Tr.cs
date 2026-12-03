using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace HrmsH.Application.Common.Localization;

/// <summary>
/// Server-side texts (dashboards, messages, documents) in the caller's language.
/// The English text is the key; translations live in <c>Localization/&lt;lang&gt;.json</c> (embedded).
/// The language is the request's UI culture, set from the Accept-Language header the frontend always sends
/// (Albanian by default, English second).
///
///   Label = T("Revenue this month")
///   Hint  = F("{0} unpaid invoices", unpaid.Count)
/// </summary>
public static class Tr
{
    public const string DefaultLanguage = "sq";
    public static readonly IReadOnlyList<string> SupportedLanguages = ["sq", "en"];

    private static readonly FrozenDictionary<string, FrozenDictionary<string, string>> Dictionaries =
        SupportedLanguages.Where(l => l != "en").ToFrozenDictionary(l => l, Load);

    /// <summary>Two-letter language of the current request ("sq" or "en").</summary>
    public static string Language
    {
        get
        {
            var lang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return SupportedLanguages.Contains(lang) ? lang : DefaultLanguage;
        }
    }

    /// <summary>Culture for dates in texts (month and day names in the request's language).</summary>
    public static CultureInfo TextCulture => CultureInfo.GetCultureInfo(Language);

    public static string T(string english) =>
        Dictionaries.TryGetValue(Language, out var dict) && dict.TryGetValue(english, out var text) ? text : english;

    /// <summary>Translates a composite format ("{0} unpaid invoices") and fills it in.</summary>
    public static string F(string englishFormat, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, T(englishFormat), args);

    /// <summary>Enum value as a translated word (e.g. AppointmentStatus.NoShow → "Mosparaqitje").</summary>
    public static string T<TEnum>(TEnum value) where TEnum : struct, Enum => T(value.ToString());

    private static FrozenDictionary<string, string> Load(string language)
    {
        var assembly = typeof(Tr).Assembly;
        var name = assembly.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith($".Localization.{language}.json", StringComparison.Ordinal));
        if (name is null) return FrozenDictionary<string, string>.Empty;
        using var stream = assembly.GetManifestResourceStream(name)!;
        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? new Dictionary<string, string>();
        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
