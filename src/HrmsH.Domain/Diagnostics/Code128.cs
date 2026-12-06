namespace HrmsH.Domain.Diagnostics;

/// <summary>
/// Code 128 (set B) encoder: printable ASCII to alternating bar/space widths, read by every handheld barcode scanner.
/// Pure so it can be tested and drawn by any renderer.
/// </summary>
public static class Code128
{
    /// <summary>Bar/space widths (in modules) of symbols 0–106; 103–105 are the start codes, 106 the stop code.</summary>
    internal static readonly string[] Patterns =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
        "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
        "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
        "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
        "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
        "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
        "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
        "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
        "114131", "311141", "411131", "211412", "211214", "211232", "2331112"
    ];

    private const int StartB = 104;
    private const int Stop = 106;

    /// <summary>Symbol values including start, checksum and stop.</summary>
    public static IReadOnlyList<int> Symbols(string text)
    {
        if (string.IsNullOrEmpty(text)) throw new ArgumentException("Nothing to encode.", nameof(text));
        var symbols = new List<int>(text.Length + 3) { StartB };
        var checksum = StartB;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c < 32 || c > 126) throw new ArgumentException($"Character '{c}' cannot be encoded in Code 128 set B.", nameof(text));
            var value = c - 32;
            symbols.Add(value);
            checksum += value * (i + 1);
        }
        symbols.Add(checksum % 103);
        symbols.Add(Stop);
        return symbols;
    }

    /// <summary>Alternating widths starting with a bar (bar, space, bar, …), in modules.</summary>
    public static IReadOnlyList<int> Widths(string text) =>
        Symbols(text).SelectMany(s => Patterns[s].Select(ch => ch - '0')).ToList();

    /// <summary>SVG of the barcode (black bars, with a 10-module quiet zone on each side), scaled to the given box.</summary>
    public static string ToSvg(string text, double width = 300, double height = 80)
    {
        var widths = Widths(text);
        var modules = widths.Sum() + 20;
        var sb = new System.Text.StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {modules} 100\" width=\"{width.ToString(System.Globalization.CultureInfo.InvariantCulture)}\" height=\"{height.ToString(System.Globalization.CultureInfo.InvariantCulture)}\" preserveAspectRatio=\"none\">");
        var x = 10;
        for (var i = 0; i < widths.Count; i++)
        {
            if (i % 2 == 0) sb.Append($"<rect x=\"{x}\" y=\"0\" width=\"{widths[i]}\" height=\"100\" fill=\"#000\"/>");
            x += widths[i];
        }
        sb.Append("</svg>");
        return sb.ToString();
    }
}
