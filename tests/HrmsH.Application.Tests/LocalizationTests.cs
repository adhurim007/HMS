using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Appointments;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class LocalizationTests
{
    private static T WithUiCulture<T>(string culture, Func<T> action)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try { return action(); }
        finally { CultureInfo.CurrentUICulture = previous; }
    }

    [Fact]
    public void Albanian_is_used_for_sq_and_English_text_is_kept_for_en()
    {
        Assert.Equal("Të ardhurat këtë muaj", WithUiCulture("sq", () => Tr.T("Revenue this month")));
        Assert.Equal("Revenue this month", WithUiCulture("en", () => Tr.T("Revenue this month")));
    }

    [Fact]
    public void Unknown_language_falls_back_to_Albanian_and_unknown_text_to_English()
    {
        Assert.Equal("sq", WithUiCulture("de", () => Tr.Language));
        Assert.Equal("A text nobody translated", WithUiCulture("sq", () => Tr.T("A text nobody translated")));
    }

    [Fact]
    public void Formats_and_enum_values_are_translated()
    {
        Assert.Equal("3 fatura të papaguara", WithUiCulture("sq", () => Tr.F("{0} unpaid invoices", 3)));
        Assert.Equal("Mosparaqitje", WithUiCulture("sq", () => Tr.T(AppointmentStatus.NoShow)));
        Assert.Equal("NoShow", WithUiCulture("en", () => Tr.T(AppointmentStatus.NoShow)));
    }

    /// <summary>A translation that drops or adds a {n} placeholder would throw in string.Format at runtime.</summary>
    [Fact]
    public void Every_Albanian_translation_keeps_the_same_placeholders()
    {
        var assembly = typeof(Tr).Assembly;
        var name = assembly.GetManifestResourceNames().Single(n => n.EndsWith(".Localization.sq.json", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;

        static string Placeholders(string s) =>
            string.Join(",", Regex.Matches(s, @"\{\d+\}").Select(m => m.Value).Distinct().OrderBy(x => x));

        var broken = map.Where(kv => Placeholders(kv.Key) != Placeholders(kv.Value)).Select(kv => kv.Key).ToList();
        Assert.True(broken.Count == 0, "Placeholders differ for: " + string.Join(" | ", broken));
        Assert.True(map.Count > 100);
    }
}
