using System.Globalization;
using HrmsH.Application.Pharmacy.Procurement;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HrmsH.Infrastructure.Documents;

/// <summary>A4 purchase order to send to a supplier.</summary>
public sealed class QuestPdfPurchaseOrderRenderer : IPurchaseOrderRenderer
{
    private const string Accent = "#405189";
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("de-DE");

    static QuestPdfPurchaseOrderRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    private static string Money(decimal v) => v.ToString("N2", Culture) + " €";

    public byte[] RenderPurchaseOrder(PurchaseOrderPrintModel m) =>
        Document.Create(doc => doc.Page(page =>
        {
            var o = m.Order;
            page.Size(PageSizes.A4);
            page.Margin(36);
            page.DefaultTextStyle(x => x.FontSize(10));

            page.Header().BorderBottom(2).BorderColor(Accent).PaddingBottom(8).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text(m.Header.HospitalName).FontSize(16).Bold().FontColor(Accent);
                    if (!string.IsNullOrWhiteSpace(m.Header.FacilityName)) c.Item().Text(m.Header.FacilityName);
                    if (!string.IsNullOrWhiteSpace(m.Header.HospitalAddress)) c.Item().Text(m.Header.HospitalAddress).FontSize(9).FontColor(Colors.Grey.Darken1);
                });
                row.ConstantItem(180).AlignRight().Column(c =>
                {
                    c.Item().AlignRight().Text("PURCHASE ORDER").FontSize(13).SemiBold();
                    c.Item().AlignRight().Text(o.OrderNumber).FontSize(11);
                    c.Item().AlignRight().Text($"Date {(o.OrderedAt ?? o.CreatedAt):dd.MM.yyyy}").FontSize(9).FontColor(Colors.Grey.Darken1);
                });
            });

            page.Content().PaddingVertical(14).Column(col =>
            {
                col.Spacing(12);
                if (o.Status == Domain.Pharmacy.PurchaseOrderStatus.Draft)
                {
                    col.Item().Background(Colors.Orange.Lighten4).Padding(6).AlignCenter()
                        .Text("DRAFT – not yet sent to the supplier").SemiBold().FontColor(Colors.Orange.Darken3);
                }

                col.Item().Row(r =>
                {
                    r.RelativeItem().Background(Colors.Grey.Lighten4).Padding(8).Column(c =>
                    {
                        c.Item().Text("Supplier").FontSize(8).FontColor(Colors.Grey.Darken1);
                        c.Item().Text(m.Supplier.Name).SemiBold();
                        if (!string.IsNullOrWhiteSpace(m.Supplier.ContactPerson)) c.Item().Text($"Attn. {m.Supplier.ContactPerson}").FontSize(9);
                        if (!string.IsNullOrWhiteSpace(m.Supplier.Address)) c.Item().Text(m.Supplier.Address).FontSize(9);
                        c.Item().Text(string.Join(" · ", new[] { m.Supplier.Phone, m.Supplier.Email }.Where(x => !string.IsNullOrWhiteSpace(x)))).FontSize(9);
                    });
                    r.ConstantItem(12);
                    r.ConstantItem(170).Background(Colors.Grey.Lighten4).Padding(8).Column(c =>
                    {
                        c.Item().Text("Requested delivery").FontSize(8).FontColor(Colors.Grey.Darken1);
                        c.Item().Text(o.ExpectedAt is DateTime e ? e.ToString("dd.MM.yyyy") : "As soon as possible").SemiBold();
                        c.Item().PaddingTop(4).Text("Deliver to").FontSize(8).FontColor(Colors.Grey.Darken1);
                        c.Item().Text(m.Header.FacilityName ?? m.Header.HospitalName).FontSize(9);
                    });
                });

                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(28); c.RelativeColumn(6); c.RelativeColumn(1.6f); c.RelativeColumn(2); c.RelativeColumn(2);
                    });
                    table.Header(h =>
                    {
                        foreach (var title in new[] { "#", "Product", "Qty", "Unit price", "Total" })
                            h.Cell().Background(Accent).Padding(5).Text(title).FontColor(Colors.White).SemiBold();
                    });
                    var i = 1;
                    foreach (var l in o.Lines)
                    {
                        var bg = i % 2 == 0 ? Colors.Grey.Lighten4 : Colors.White;
                        table.Cell().Background(bg).Padding(5).Text(i.ToString());
                        table.Cell().Background(bg).Padding(5).Text(l.ProductName);
                        table.Cell().Background(bg).Padding(5).AlignRight().Text(l.QuantityOrdered.ToString(Culture));
                        table.Cell().Background(bg).Padding(5).AlignRight().Text(Money(l.UnitPrice));
                        table.Cell().Background(bg).Padding(5).AlignRight().Text(Money(l.LineTotal));
                        i++;
                    }
                });

                col.Item().AlignRight().Text(t =>
                {
                    t.Span("Order total  ").SemiBold();
                    t.Span(Money(o.TotalAmount)).Bold().FontSize(12);
                });

                if (!string.IsNullOrWhiteSpace(o.Notes))
                    col.Item().Text(t => { t.Span("Notes: ").SemiBold(); t.Span(o.Notes); });

                col.Item().PaddingTop(10).Text("Please state the batch number and expiry date of every item on the delivery note. " +
                                               "Goods with less than 6 months of shelf life are accepted only by prior agreement.")
                    .FontSize(8).FontColor(Colors.Grey.Darken1);

                col.Item().PaddingTop(24).Row(r =>
                {
                    r.RelativeItem();
                    r.ConstantItem(200).Column(c =>
                    {
                        c.Item().AlignCenter().Text(o.CreatedByName ?? "Pharmacy").SemiBold();
                        c.Item().PaddingTop(24).LineHorizontal(0.5f);
                        c.Item().AlignCenter().Text("Authorised signature").FontSize(8).FontColor(Colors.Grey.Darken1);
                    });
                });
            });

            page.Footer().BorderTop(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingTop(4)
                .Text($"Printed {m.PrintedAt:dd.MM.yyyy HH:mm}{(m.PrintedBy is null ? "" : " by " + m.PrintedBy)}")
                .FontSize(8).FontColor(Colors.Grey.Darken1);
        })).GeneratePdf();
}
