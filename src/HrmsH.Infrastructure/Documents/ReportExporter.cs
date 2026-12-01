using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Reports.Center;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HrmsH.Infrastructure.Documents;

/// <summary>
/// Turns any <see cref="ReportResult"/> into a PDF (QuestPDF) or an .xlsx workbook. The workbook is written directly
/// as SpreadsheetML (a zip of XML parts), so no spreadsheet library is needed.
/// </summary>
public sealed class ReportExporter : IReportExporter
{
    private const string Accent = "#405189";
    private static readonly CultureInfo Eu = CultureInfo.GetCultureInfo("de-DE");

    static ReportExporter()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    // ───────────────────────────── PDF ─────────────────────────────

    public byte[] ToPdf(ReportResult r, DocumentHeader header) =>
        Document.Create(doc => doc.Page(page =>
        {
            page.Size(r.Columns.Count > 6 ? PageSizes.A4.Landscape() : PageSizes.A4);
            page.Margin(28);
            page.DefaultTextStyle(x => x.FontSize(8.5f));

            page.Header().BorderBottom(2).BorderColor(Accent).PaddingBottom(6).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text(header.HospitalName).FontSize(13).Bold().FontColor(Accent);
                    if (!string.IsNullOrWhiteSpace(header.FacilityName)) c.Item().Text(header.FacilityName);
                    if (!string.IsNullOrWhiteSpace(header.HospitalAddress)) c.Item().Text(header.HospitalAddress).FontSize(8).FontColor(Colors.Grey.Darken1);
                });
                row.RelativeItem(2).AlignRight().Column(c =>
                {
                    c.Item().AlignRight().Text(r.Title).FontSize(13).SemiBold();
                    if (!string.IsNullOrWhiteSpace(r.Subtitle)) c.Item().AlignRight().Text(r.Subtitle).FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                });
            });

            page.Content().PaddingVertical(10).Column(col =>
            {
                col.Spacing(10);
                if (r.Kpis.Count > 0)
                {
                    col.Item().Table(t =>
                    {
                        const int perRow = 4;
                        t.ColumnsDefinition(cd => { for (var i = 0; i < perRow; i++) cd.RelativeColumn(); });
                        foreach (var k in r.Kpis)
                        {
                            t.Cell().Padding(2).Background(Colors.Grey.Lighten4).Padding(6).Column(c =>
                            {
                                c.Item().Text(k.Label).FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                                c.Item().Text(k.Value).FontSize(11).SemiBold();
                                if (!string.IsNullOrWhiteSpace(k.Hint)) c.Item().Text(k.Hint).FontSize(7).FontColor(Colors.Grey.Darken1);
                            });
                        }
                        for (var i = r.Kpis.Count % perRow; i is > 0 and < perRow; i++) t.Cell();
                    });
                }

                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(cd =>
                    {
                        foreach (var c in r.Columns) cd.RelativeColumn(c.Kind == ReportValueKind.Text ? 2.2f : 1f);
                    });
                    table.Header(h =>
                    {
                        foreach (var c in r.Columns)
                        {
                            var cell = h.Cell().Background(Accent).Padding(4);
                            (IsNumber(c) ? cell.AlignRight() : cell).Text(c.Title).FontColor(Colors.White).SemiBold();
                        }
                    });
                    var i = 0;
                    foreach (var row in r.Rows)
                    {
                        var bg = i++ % 2 == 1 ? Colors.Grey.Lighten4 : Colors.White;
                        foreach (var c in r.Columns)
                        {
                            var cell = table.Cell().Background(bg).Padding(3.5f);
                            (IsNumber(c) ? cell.AlignRight() : cell).Text(Format(c, row.GetValueOrDefault(c.Key)));
                        }
                    }
                    if (r.Rows.Count == 0)
                        table.Cell().ColumnSpan((uint)r.Columns.Count).Padding(8).AlignCenter().Text(r.EmptyMessage).Italic().FontColor(Colors.Grey.Darken1);
                    if (r.Totals is not null)
                    {
                        foreach (var c in r.Columns)
                        {
                            var cell = table.Cell().BorderTop(1).BorderColor(Colors.Grey.Darken1).Padding(3.5f);
                            (IsNumber(c) ? cell.AlignRight() : cell).Text(Format(c, r.Totals.GetValueOrDefault(c.Key))).SemiBold();
                        }
                    }
                });

                if (!string.IsNullOrWhiteSpace(r.Note))
                    col.Item().Text(r.Note).FontSize(7.5f).Italic().FontColor(Colors.Grey.Darken1);
            });

            page.Footer().BorderTop(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingTop(3).Row(row =>
            {
                row.RelativeItem().Text($"Generated {r.GeneratedAt:dd.MM.yyyy HH:mm}{(r.GeneratedBy is null ? "" : " by " + r.GeneratedBy)}")
                    .FontSize(7).FontColor(Colors.Grey.Darken1);
                row.ConstantItem(80).AlignRight().Text(t =>
                {
                    t.DefaultTextStyle(s => s.FontSize(7).FontColor(Colors.Grey.Darken1));
                    t.Span("Page ");
                    t.CurrentPageNumber();
                    t.Span(" / ");
                    t.TotalPages();
                });
            });
        })).GeneratePdf();

    private static bool IsNumber(ReportColumn c) => c.Kind is not (ReportValueKind.Text or ReportValueKind.Date);

    private static string Format(ReportColumn c, object? v) => v switch
    {
        null => c.Kind == ReportValueKind.Text ? "" : "–",
        decimal d => c.Kind switch
        {
            ReportValueKind.Money => d.ToString("N2", Eu) + " €",
            ReportValueKind.Percent => d.ToString("N1", Eu) + " %",
            ReportValueKind.Integer => d.ToString("N0", Eu),
            _ => d.ToString("#,##0.##", Eu)
        },
        int n => n.ToString("N0", Eu),
        double x => x.ToString("#,##0.##", Eu),
        DateTime dt => dt.ToString("dd.MM.yyyy"),
        _ => v.ToString() ?? ""
    };

    // ───────────────────────────── XLSX ─────────────────────────────

    // Style ids defined in StylesXml.
    private const int SText = 0, SHeader = 1, SMoney = 2, SInt = 3, SDec = 4, SPct = 5, STotalText = 6, STotalMoney = 7, STitle = 8, SMuted = 9,
        STotalInt = 10, STotalDec = 11, STotalPct = 12;

    public byte[] ToXlsx(ReportResult r)
    {
        var sheet = new StringBuilder();
        var rowNo = 0;
        var widths = r.Columns.Select(c => Math.Max(10, Math.Min(45, c.Title.Length + 4))).ToArray();

        void Cell(StringBuilder sb, int col, object? value, int style, ReportValueKind kind = ReportValueKind.Text)
        {
            var reference = ColumnName(col) + rowNo.ToString(CultureInfo.InvariantCulture);
            switch (value)
            {
                case null:
                    sb.Append($"<c r=\"{reference}\" s=\"{style}\"/>");
                    return;
                case decimal or int or double or long when kind != ReportValueKind.Text:
                    var num = Convert.ToDecimal(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                    sb.Append($"<c r=\"{reference}\" s=\"{style}\"><v>{num}</v></c>");
                    return;
                default:
                    var text = value is DateTime dt ? dt.ToString("dd.MM.yyyy") : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
                    if (col <= widths.Length) widths[col - 1] = Math.Max(widths[col - 1], Math.Min(60, text.Length + 2));
                    sb.Append($"<c r=\"{reference}\" t=\"inlineStr\" s=\"{style}\"><is><t xml:space=\"preserve\">{SecurityElement.Escape(text)}</t></is></c>");
                    return;
            }
        }

        void TextRow(string text, int style)
        {
            rowNo++;
            sheet.Append($"<row r=\"{rowNo}\">");
            Cell(sheet, 1, text, style);
            sheet.Append("</row>");
        }

        TextRow(r.Title, STitle);
        if (!string.IsNullOrWhiteSpace(r.Subtitle)) TextRow(r.Subtitle, SMuted);
        foreach (var k in r.Kpis)
        {
            rowNo++;
            sheet.Append($"<row r=\"{rowNo}\">");
            Cell(sheet, 1, k.Label, SMuted);
            Cell(sheet, 2, k.Hint is null ? k.Value : $"{k.Value} ({k.Hint})", SText);
            sheet.Append("</row>");
        }
        rowNo++;   // blank line

        rowNo++;
        var headerRow = rowNo;
        sheet.Append($"<row r=\"{rowNo}\">");
        for (var i = 0; i < r.Columns.Count; i++) Cell(sheet, i + 1, r.Columns[i].Title, SHeader);
        sheet.Append("</row>");

        foreach (var row in r.Rows)
        {
            rowNo++;
            sheet.Append($"<row r=\"{rowNo}\">");
            for (var i = 0; i < r.Columns.Count; i++)
            {
                var c = r.Columns[i];
                Cell(sheet, i + 1, row.GetValueOrDefault(c.Key), c.Kind switch
                {
                    ReportValueKind.Money => SMoney,
                    ReportValueKind.Integer => SInt,
                    ReportValueKind.Decimal => SDec,
                    ReportValueKind.Percent => SPct,
                    _ => SText
                }, c.Kind);
            }
            sheet.Append("</row>");
        }
        var lastDataRow = rowNo;

        if (r.Totals is not null)
        {
            rowNo++;
            sheet.Append($"<row r=\"{rowNo}\">");
            for (var i = 0; i < r.Columns.Count; i++)
            {
                var c = r.Columns[i];
                Cell(sheet, i + 1, r.Totals.GetValueOrDefault(c.Key), c.Kind switch
                {
                    ReportValueKind.Money => STotalMoney,
                    ReportValueKind.Integer => STotalInt,
                    ReportValueKind.Decimal => STotalDec,
                    ReportValueKind.Percent => STotalPct,
                    _ => STotalText
                }, c.Kind);
            }
            sheet.Append("</row>");
        }
        if (!string.IsNullOrWhiteSpace(r.Note))
        {
            rowNo++;
            TextRow(r.Note, SMuted);
        }
        rowNo++;
        TextRow($"Generated {r.GeneratedAt:dd.MM.yyyy HH:mm}{(r.GeneratedBy is null ? "" : " by " + r.GeneratedBy)}", SMuted);

        var lastCol = ColumnName(Math.Max(1, r.Columns.Count));
        var cols = string.Concat(widths.Select((w, i) => $"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{w}\" customWidth=\"1\"/>"));
        var worksheet =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<sheetViews><sheetView workbookViewId=\"0\">" +
            $"<pane ySplit=\"{headerRow}\" topLeftCell=\"A{headerRow + 1}\" activePane=\"bottomLeft\" state=\"frozen\"/>" +
            "</sheetView></sheetViews>" +
            $"<cols>{cols}</cols>" +
            $"<sheetData>{sheet}</sheetData>" +
            (r.Rows.Count > 0 ? $"<autoFilter ref=\"A{headerRow}:{lastCol}{lastDataRow}\"/>" : "") +
            "<pageSetup orientation=\"landscape\" fitToWidth=\"1\" fitToHeight=\"0\"/>" +
            "</worksheet>";

        var sheetName = SecurityElement.Escape(new string(r.Title.Where(ch => !"[]:*?/\\".Contains(ch)).Take(31).ToArray()));
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Part(string path, string xml)
            {
                using var w = new StreamWriter(zip.CreateEntry(path, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
                w.Write(xml);
            }

            Part("[Content_Types].xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
                "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" +
                "</Types>");
            Part("_rels/.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                "</Relationships>");
            Part("xl/workbook.xml",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                $"<sheets><sheet name=\"{(sheetName.Length == 0 ? "Report" : sheetName)}\" sheetId=\"1\" r:id=\"rId1\"/></sheets>" +
                (r.Rows.Count > 0 ? $"<definedNames><definedName name=\"_xlnm._FilterDatabase\" localSheetId=\"0\" hidden=\"1\">'{(sheetName.Length == 0 ? "Report" : sheetName).Replace("'", "''")}'!$A${headerRow}:${lastCol}${lastDataRow}</definedName></definedNames>" : "") +
                "</workbook>");
            Part("xl/_rels/workbook.xml.rels",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
                "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>" +
                "</Relationships>");
            Part("xl/styles.xml", StylesXml);
            Part("xl/worksheets/sheet1.xml", worksheet);
        }
        return ms.ToArray();
    }

    private static string ColumnName(int index)
    {
        var name = "";
        while (index > 0)
        {
            var m = (index - 1) % 26;
            name = (char)('A' + m) + name;
            index = (index - 1) / 26;
        }
        return name;
    }

    // numFmt 164: money, 165: one decimal + " %", 166: up to two decimals. Fonts: 0 normal, 1 bold, 2 bold 14pt, 3 grey.
    private const string StylesXml =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
        "<numFmts count=\"3\">" +
        "<numFmt numFmtId=\"164\" formatCode=\"#,##0.00\\ &quot;€&quot;\"/>" +
        "<numFmt numFmtId=\"165\" formatCode=\"0.0\\ &quot;%&quot;\"/>" +
        "<numFmt numFmtId=\"166\" formatCode=\"#,##0.0#\"/>" +
        "</numFmts>" +
        "<fonts count=\"4\">" +
        "<font><sz val=\"10\"/><name val=\"Calibri\"/></font>" +
        "<font><b/><sz val=\"10\"/><name val=\"Calibri\"/></font>" +
        "<font><b/><sz val=\"14\"/><color rgb=\"FF405189\"/><name val=\"Calibri\"/></font>" +
        "<font><sz val=\"9\"/><color rgb=\"FF6C757D\"/><name val=\"Calibri\"/></font>" +
        "</fonts>" +
        "<fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill>" +
        "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFE9EBF5\"/><bgColor indexed=\"64\"/></patternFill></fill></fills>" +
        "<borders count=\"2\"><border><left/><right/><top/><bottom/><diagonal/></border>" +
        "<border><left/><right/><top style=\"thin\"/><bottom/><diagonal/></border></borders>" +
        "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
        "<cellXfs count=\"13\">" +
        "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +                                     // 0 text
        "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\"/>" +        // 1 header
        "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>" +              // 2 money
        "<xf numFmtId=\"3\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>" +                // 3 integer
        "<xf numFmtId=\"166\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>" +              // 4 decimal
        "<xf numFmtId=\"165\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>" +              // 5 percent
        "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyBorder=\"1\"/>" +      // 6 total text
        "<xf numFmtId=\"164\" fontId=\"1\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyBorder=\"1\"/>" + // 7 total money
        "<xf numFmtId=\"0\" fontId=\"2\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>" +                        // 8 title
        "<xf numFmtId=\"0\" fontId=\"3\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>" +                        // 9 muted
        "<xf numFmtId=\"3\" fontId=\"1\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyBorder=\"1\"/>" +   // 10 total int
        "<xf numFmtId=\"166\" fontId=\"1\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyBorder=\"1\"/>" + // 11 total decimal
        "<xf numFmtId=\"165\" fontId=\"1\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyBorder=\"1\"/>" + // 12 total percent
        "</cellXfs>" +
        "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
        "</styleSheet>";
}
