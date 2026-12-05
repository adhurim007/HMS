using System.Text.RegularExpressions;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Common.Localization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HrmsH.Infrastructure.Documents;

/// <summary>
/// The shared look of every PDF: logo, hospital name in the brand colour, address and contacts in the header;
/// legal numbers, bank account, the hospital's own footer text, who printed it and "page X / Y" in the footer.
/// The brand colour also drives the accent of tables and titles while a document is being rendered
/// (<see cref="UseBrand"/> + <see cref="Accent"/>), so renderers keep their layout and only ask for the colour.
/// </summary>
public static partial class HmsDocument
{
    public const string DefaultAccent = "#405189";

    private static readonly AsyncLocal<string?> CurrentAccent = new();

    /// <summary>Accent colour of the document being rendered (the hospital's brand colour, or the default blue).</summary>
    public static string Accent => CurrentAccent.Value ?? DefaultAccent;

    /// <summary>Sets the brand colour for the rendering on this flow; dispose when the PDF is generated.</summary>
    public static IDisposable UseBrand(DocumentHeader header)
    {
        var previous = CurrentAccent.Value;
        CurrentAccent.Value = ValidColor(header.BrandColor) ?? DefaultAccent;
        return new Restore(() => CurrentAccent.Value = previous);
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex HexColor();

    private static string? ValidColor(string? c) => c is not null && HexColor().IsMatch(c.Trim()) ? c.Trim() : null;

    /// <summary>
    /// Header: logo (if uploaded) and hospital identity on the left, document title and reference on the right.
    /// </summary>
    /// <param name="title">e.g. "INVOICE" / "RAPORT MJEKËSOR".</param>
    /// <param name="reference">Number of the document.</param>
    /// <param name="dateLine">Issue date, already formatted.</param>
    public static void Header(IContainer container, DocumentHeader h, string? title, string? reference, string? dateLine, bool compact = false)
    {
        var accent = Accent;
        container.BorderBottom(compact ? 1.5f : 2).BorderColor(accent).PaddingBottom(compact ? 6 : 8).Row(row =>
        {
            if (h.Logo is { Length: > 0 } logo)
            {
                row.ConstantItem(compact ? 40 : 56).Height(compact ? 40 : 56).AlignMiddle().Image(logo).FitArea();
                row.ConstantItem(10);
            }
            row.RelativeItem().Column(c =>
            {
                c.Item().Text(h.HospitalName).FontSize(compact ? 13 : 15).Bold().FontColor(accent);
                if (!string.IsNullOrWhiteSpace(h.FacilityName) && h.FacilityName != h.HospitalName)
                    c.Item().Text(h.FacilityName).FontSize(compact ? 8.5f : 9.5f);
                if (!string.IsNullOrWhiteSpace(h.HospitalAddress))
                    c.Item().Text(h.HospitalAddress).FontSize(compact ? 7.5f : 8.5f).FontColor(Colors.Grey.Darken1);
                var contact = Join(h.Phone, h.Email, h.Website);
                if (contact.Length > 0)
                    c.Item().Text(contact).FontSize(compact ? 7.5f : 8.5f).FontColor(Colors.Grey.Darken1);
            });
            if (title is not null || reference is not null || dateLine is not null)
            {
                row.ConstantItem(compact ? 130 : 175).AlignRight().Column(c =>
                {
                    if (title is not null) c.Item().AlignRight().Text(title).FontSize(compact ? 11 : 13).SemiBold();
                    if (reference is not null) c.Item().AlignRight().Text(reference).FontSize(compact ? 9.5f : 11);
                    if (dateLine is not null) c.Item().AlignRight().Text(dateLine).FontSize(compact ? 7.5f : 9).FontColor(Colors.Grey.Darken1);
                });
            }
        });
    }

    /// <summary>
    /// Footer: optional content of the document itself (e.g. a verification box), the hospital's footer text,
    /// legal and bank details, and "printed by … · page X / Y".
    /// </summary>
    public static void Footer(IContainer container, DocumentHeader h, DateTime printedAt, string? printedBy, Action<IContainer>? above = null, bool compact = false)
    {
        var small = compact ? 6.5f : 7.5f;
        container.Column(col =>
        {
            if (above is not null) col.Item().PaddingBottom(4).Element(above);
            col.Item().BorderTop(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingTop(3).Column(f =>
            {
                if (!string.IsNullOrWhiteSpace(h.Footer))
                    f.Item().AlignCenter().Text(h.Footer).FontSize(small).Italic().FontColor(Colors.Grey.Darken2);
                var legal = Join(
                    h.LegalName,
                    h.BusinessNumber is null ? null : $"NUI {h.BusinessNumber}",
                    h.TaxNumber is null ? null : $"NF {h.TaxNumber}",
                    h.BankAccount is null ? null : $"{h.BankName ?? Tr.T("Bank")} {h.BankAccount}");
                if (legal.Length > 0)
                    f.Item().AlignCenter().Text(legal).FontSize(small).FontColor(Colors.Grey.Darken1);
                f.Item().Row(r =>
                {
                    r.RelativeItem().Text($"{Tr.T("Printed")} {printedAt:dd.MM.yyyy HH:mm}{(printedBy is null ? "" : " · " + printedBy)}")
                        .FontSize(small).FontColor(Colors.Grey.Darken1);
                    r.ConstantItem(70).AlignRight().Text(t =>
                    {
                        t.DefaultTextStyle(x => x.FontSize(small).FontColor(Colors.Grey.Darken1));
                        t.Span(Tr.T("Page") + " ");
                        t.CurrentPageNumber();
                        t.Span(" / ");
                        t.TotalPages();
                    });
                });
            });
        });
    }

    private static string Join(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));

    private sealed class Restore : IDisposable
    {
        private Action? _undo;
        public Restore(Action undo) => _undo = undo;
        public void Dispose()
        {
            _undo?.Invoke();
            _undo = null;
        }
    }
}
