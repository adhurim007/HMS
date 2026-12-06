using System.Globalization;
using HrmsH.Application.Billing.CreditNotes;
using HrmsH.Application.Billing.Documents;
using HrmsH.Application.Common.Localization;
using HrmsH.Application.Diagnostics.Documents;
using HrmsH.Domain.Diagnostics;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HrmsH.Infrastructure.Documents;

/// <summary>
/// A4 invoice and A5 payment receipt rendered with QuestPDF.
/// QuestPDF is free under its Community license for organisations below USD 1M annual revenue.
/// </summary>
public sealed class QuestPdfBillingDocumentRenderer : IBillingDocumentRenderer, ILabReportRenderer, ICreditNoteRenderer
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("de-DE"); // 1.234,56 number format
    private static string Accent => HmsDocument.Accent;

    static QuestPdfBillingDocumentRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    private static string Money(decimal value) => value.ToString("N2", Culture) + " €";

    public byte[] RenderInvoice(InvoicePrintModel m)
    {
        using var brand = HmsDocument.UseBrand(m.Header);
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(36);
            page.DefaultTextStyle(x => x.FontSize(10));

            page.Header().Element(c => Header(c, m.Header, "INVOICE", m.InvoiceNumber, m.InvoiceDate));

            page.Content().PaddingVertical(16).Column(col =>
            {
                col.Spacing(14);
                col.Item().Element(c => PatientBlock(c, m.Patient, $"Status: {m.Status}"));

                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(28);
                        c.RelativeColumn(6);
                        c.RelativeColumn(1.4f);
                        c.RelativeColumn(2);
                        c.RelativeColumn(2);
                    });

                    table.Header(h =>
                    {
                        foreach (var title in new[] { "#", "Description", "Qty", "Unit price", "Total" })
                        {
                            h.Cell().Background(Accent).Padding(5)
                                .AlignLeft().Text(title).FontColor(Colors.White).SemiBold();
                        }
                    });

                    var i = 1;
                    foreach (var line in m.Lines)
                    {
                        var bg = i % 2 == 0 ? Colors.Grey.Lighten4 : Colors.White;
                        table.Cell().Background(bg).Padding(5).Text(i.ToString());
                        table.Cell().Background(bg).Padding(5).Text(line.Description);
                        table.Cell().Background(bg).Padding(5).AlignRight().Text(line.Quantity.ToString("0.##", Culture));
                        table.Cell().Background(bg).Padding(5).AlignRight().Text(Money(line.UnitPrice));
                        table.Cell().Background(bg).Padding(5).AlignRight().Text(Money(line.LineTotal));
                        i++;
                    }
                });

                col.Item().AlignRight().Width(240).Column(t =>
                {
                    if (m.Credited > 0 || m.Discounted > 0)
                    {
                        TotalRow(t, Tr.T("Original amount"), Money(m.Total + m.Credited + m.Discounted));
                        if (m.Discounted > 0) TotalRow(t, Tr.T("Discount"), "−" + Money(m.Discounted));
                        if (m.Credited > 0) TotalRow(t, Tr.T("Credit notes"), "−" + Money(m.Credited));
                    }
                    TotalRow(t, "Total", Money(m.Total), bold: true);
                    TotalRow(t, "Paid", Money(m.Paid));
                    if (m.Insurance is null)
                    {
                        TotalRow(t, "Balance due", Money(m.Balance), bold: true, color: m.Balance > 0 ? Colors.Red.Darken2 : Colors.Green.Darken2);
                    }
                    else
                    {
                        TotalRow(t, "Covered by insurance", Money(m.Insurance.InsurerAmount));
                        TotalRow(t, "Patient share", Money(m.Insurance.PatientAmount));
                        TotalRow(t, "Patient balance due", Money(m.Insurance.PatientBalance), bold: true,
                            color: m.Insurance.PatientBalance > 0 ? Colors.Red.Darken2 : Colors.Green.Darken2);
                    }
                });

                if (m.Insurance is { } ins)
                {
                    col.Item().Border(1).BorderColor(Colors.Blue.Lighten3).Background(Colors.Blue.Lighten5).Padding(8).Column(c =>
                    {
                        c.Item().Text("Health insurance").SemiBold().FontColor(Accent);
                        c.Item().Text($"{ins.Insurer} · policy {ins.PolicyNumber}" +
                                      (ins.ClaimNumber is null ? "" : $" · claim {ins.ClaimNumber} ({ins.ClaimStatus})")).FontSize(9);
                        c.Item().Text($"Insurer pays {Money(ins.InsurerAmount)} (received {Money(ins.InsurerPaid)}) · " +
                                      $"patient pays {Money(ins.PatientAmount)} (paid {Money(ins.PatientPaid)})").FontSize(9);
                    });
                }

                if (m.Payments.Count > 0)
                {
                    col.Item().Text("Payments").SemiBold().FontSize(11);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(3);
                            c.RelativeColumn(2);
                            c.RelativeColumn(3);
                            c.RelativeColumn(2);
                        });
                        foreach (var p in m.Payments)
                        {
                            table.Cell().PaddingVertical(2).Text(p.Date.ToString("dd.MM.yyyy HH:mm"));
                            table.Cell().PaddingVertical(2).Text(p.Method ?? "Cash");
                            table.Cell().PaddingVertical(2).Text(p.Reference ?? "");
                            table.Cell().PaddingVertical(2).AlignRight().Text(Money(p.Amount));
                        }
                    });
                }
            });

            page.Footer().Element(c => HmsDocument.Footer(c, m.Header, m.PrintedAt, m.PrintedBy));
        })).GeneratePdf();
    }

    public byte[] RenderPaymentReceipt(PaymentReceiptModel m)
    {
        using var brand = HmsDocument.UseBrand(m.Header);
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A5);
            page.Margin(28);
            page.DefaultTextStyle(x => x.FontSize(10));

            page.Header().Element(c => Header(c, m.Header, "PAYMENT RECEIPT", $"R-{m.ReceiptNumber:D6}", m.PaymentDate));

            page.Content().PaddingVertical(14).Column(col =>
            {
                col.Spacing(12);
                col.Item().Element(c => PatientBlock(c, m.Patient, $"Invoice: {m.InvoiceNumber}"));

                col.Item().Border(1).BorderColor(Accent).Padding(12).Column(box =>
                {
                    box.Item().AlignCenter().Text("Amount received").FontColor(Colors.Grey.Darken1);
                    box.Item().AlignCenter().Text(Money(m.Amount)).FontSize(22).Bold().FontColor(Accent);
                    box.Item().AlignCenter().Text($"{m.Method ?? "Cash"}{(string.IsNullOrWhiteSpace(m.Reference) ? "" : " · " + m.Reference)}");
                });

                col.Item().Column(t =>
                {
                    TotalRow(t, "Invoice total", Money(m.InvoiceTotal));
                    TotalRow(t, "Paid to date", Money(m.InvoicePaidToDate));
                    TotalRow(t, "Remaining balance", Money(m.BalanceAfter), bold: true,
                        color: m.BalanceAfter > 0 ? Colors.Red.Darken2 : Colors.Green.Darken2);
                });

                col.Item().PaddingTop(24).Row(r =>
                {
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().LineHorizontal(0.5f);
                        c.Item().AlignCenter().Text("Cashier").FontSize(8).FontColor(Colors.Grey.Darken1);
                    });
                    r.ConstantItem(40);
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().LineHorizontal(0.5f);
                        c.Item().AlignCenter().Text("Patient").FontSize(8).FontColor(Colors.Grey.Darken1);
                    });
                });
            });

            page.Footer().Element(c => HmsDocument.Footer(c, m.Header, m.PrintedAt, m.PrintedBy));
        })).GeneratePdf();
    }

    public byte[] RenderLabReport(LabReportModel m)
    {
        using var brand = HmsDocument.UseBrand(m.Header);
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(36);
            page.DefaultTextStyle(x => x.FontSize(10));

            page.Header().Element(c => Header(c, m.Header, "LABORATORY REPORT", $"Order #{m.OrderId}", m.OrderedAt));

            page.Content().PaddingVertical(14).Column(col =>
            {
                col.Spacing(12);

                if (!m.IsValidated)
                {
                    col.Item().Background(Colors.Orange.Lighten4).Padding(6).AlignCenter()
                        .Text("PRELIMINARY – results not yet validated").SemiBold().FontColor(Colors.Orange.Darken3);
                }

                col.Item().Element(c => PatientBlock(c, m.Patient, m.Gender ?? ""));

                col.Item().Row(r =>
                {
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().Text($"Referring doctor: {m.ReferringDoctor ?? "—"}").FontSize(9);
                        if (!string.IsNullOrWhiteSpace(m.ClinicalIndication))
                            c.Item().Text($"Clinical indication: {m.ClinicalIndication}").FontSize(9);
                    });
                    r.RelativeItem().AlignRight().Column(c =>
                    {
                        c.Item().AlignRight().Text($"Sample collected: {(m.SampleCollectedAt is DateTime s ? s.ToString("dd.MM.yyyy HH:mm") : "—")}").FontSize(9);
                        if (!string.IsNullOrWhiteSpace(m.SampleBarcodes))
                            c.Item().AlignRight().Text($"Barcode: {m.SampleBarcodes}").FontSize(9);
                    });
                });

                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(5);
                        c.RelativeColumn(2.5f);
                        c.RelativeColumn(1.6f);
                        c.RelativeColumn(2.6f);
                        c.RelativeColumn(1.6f);
                    });
                    table.Header(h =>
                    {
                        foreach (var title in new[] { "Test", "Result", "Unit", "Reference range", "Flag" })
                            h.Cell().Background(Accent).Padding(5).Text(title).FontColor(Colors.White).SemiBold();
                    });

                    var i = 0;
                    foreach (var row in m.Rows)
                    {
                        var abnormal = row.Flag != LaboratoryResultFlag.Normal;
                        var bg = row.Flag == LaboratoryResultFlag.Critical ? Colors.Red.Lighten4
                               : abnormal ? Colors.Orange.Lighten5
                               : i++ % 2 == 1 ? Colors.Grey.Lighten4 : Colors.White;

                        table.Cell().Background(bg).Padding(5).Text(row.Test);
                        var value = table.Cell().Background(bg).Padding(5).Text(row.Value);
                        if (abnormal) value.Bold().FontColor(Colors.Red.Darken2);
                        table.Cell().Background(bg).Padding(5).Text(row.Unit ?? "");
                        table.Cell().Background(bg).Padding(5).Text(row.ReferenceRange ?? "");
                        table.Cell().Background(bg).Padding(5).Text(row.Flag switch
                        {
                            LaboratoryResultFlag.High => "↑ High",
                            LaboratoryResultFlag.Low => "↓ Low",
                            LaboratoryResultFlag.Critical => "‼ Critical",
                            _ => ""
                        }).FontColor(abnormal ? Colors.Red.Darken2 : Colors.Black);
                    }
                });

                col.Item().PaddingTop(20).Row(r =>
                {
                    r.RelativeItem().Text(m.IsValidated
                        ? $"Validated by {m.ValidatedBy ?? "—"}{(m.ValidatedAt is DateTime v ? " on " + v.ToString("dd.MM.yyyy HH:mm") : "")}"
                        : "Not validated").FontSize(9);
                    r.ConstantItem(180).Column(c =>
                    {
                        c.Item().PaddingTop(18).LineHorizontal(0.5f);
                        c.Item().AlignCenter().Text("Signature / stamp").FontSize(8).FontColor(Colors.Grey.Darken1);
                    });
                });
            });

            page.Footer().Element(c => HmsDocument.Footer(c, m.Header, m.PrintedAt, m.PrintedBy));
        })).GeneratePdf();
    }

    public byte[] RenderCreditNote(CreditNotePrintModel m)
    {
        using var brand = HmsDocument.UseBrand(m.Header);
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(36);
            page.DefaultTextStyle(x => x.FontSize(10));

            page.Header().Element(c => Header(c, m.Header, Tr.T("CREDIT NOTE"), m.Number, m.IssuedAt));

            page.Content().PaddingVertical(16).Column(col =>
            {
                col.Spacing(14);
                col.Item().Element(c => PatientBlock(c, m.Patient, $"{Tr.T("Invoice")}: {m.InvoiceNumber} ({m.InvoiceDate:dd.MM.yyyy})"));
                col.Item().Text(t =>
                {
                    t.Span(Tr.T("Reason") + ": ").SemiBold();
                    t.Span(m.Reason);
                });

                col.Item().Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(28);
                        c.RelativeColumn(6);
                        c.RelativeColumn(1.4f);
                        c.RelativeColumn(2);
                        c.RelativeColumn(2);
                    });
                    table.Header(h =>
                    {
                        foreach (var title in new[] { "#", Tr.T("Description"), Tr.T("Qty"), Tr.T("Unit price"), Tr.T("Total") })
                            h.Cell().Background(Accent).Padding(5).Text(title).FontColor(Colors.White).SemiBold();
                    });
                    var i = 1;
                    foreach (var line in m.Lines)
                    {
                        var bg = i % 2 == 0 ? Colors.Grey.Lighten4 : Colors.White;
                        table.Cell().Background(bg).Padding(5).Text(i.ToString());
                        table.Cell().Background(bg).Padding(5).Text(line.Description);
                        table.Cell().Background(bg).Padding(5).AlignRight().Text(line.Quantity.ToString("0.##", Culture));
                        table.Cell().Background(bg).Padding(5).AlignRight().Text(Money(line.UnitPrice));
                        table.Cell().Background(bg).Padding(5).AlignRight().Text("−" + Money(line.LineTotal));
                        i++;
                    }
                });

                col.Item().AlignRight().Width(260).Column(t =>
                {
                    TotalRow(t, Tr.T("Credited"), "−" + Money(m.Amount), bold: true);
                    if (m.RefundAmount > 0)
                        TotalRow(t, $"{Tr.T("Refunded to the patient")} ({m.RefundMethod})", Money(m.RefundAmount), bold: true, color: Colors.Red.Darken2);
                    TotalRow(t, Tr.T("Invoice amount after the credit"), Money(m.InvoiceTotalAfter));
                });

                col.Item().PaddingTop(30).Row(r =>
                {
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().LineHorizontal(0.5f);
                        c.Item().AlignCenter().Text(Tr.T("Issued by")).FontSize(8).FontColor(Colors.Grey.Darken1);
                    });
                    r.ConstantItem(40);
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().LineHorizontal(0.5f);
                        c.Item().AlignCenter().Text(Tr.T("Patient")).FontSize(8).FontColor(Colors.Grey.Darken1);
                    });
                });
            });

            page.Footer().Element(c => HmsDocument.Footer(c, m.Header, m.PrintedAt, m.PrintedBy));
        })).GeneratePdf();
    }

    private static void Header(IContainer container, DocumentHeader h, string title, string number, DateTime date) =>
        HmsDocument.Header(container, h, title, number, date.ToString("dd.MM.yyyy HH:mm"));

    private static void PatientBlock(IContainer container, DocumentPatient p, string extra)
    {
        container.Background(Colors.Grey.Lighten4).Padding(8).Row(row =>
        {
            row.RelativeItem().Column(c =>
            {
                c.Item().Text("Patient").FontSize(8).FontColor(Colors.Grey.Darken1);
                c.Item().Text(p.FullName).SemiBold();
                c.Item().Text($"MRN {p.MedicalRecordNumber}" +
                              (p.DateOfBirth is DateTime dob ? $" · born {dob:dd.MM.yyyy}" : "") +
                              (string.IsNullOrWhiteSpace(p.Phone) ? "" : $" · {p.Phone}")).FontSize(9);
            });
            row.ConstantItem(170).AlignRight().AlignMiddle().Text(extra).FontSize(9);
        });
    }

    private static void TotalRow(ColumnDescriptor col, string label, string value, bool bold = false, string? color = null)
    {
        col.Item().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(3).Row(r =>
        {
            var l = r.RelativeItem().Text(label);
            var v = r.ConstantItem(110).AlignRight().Text(value);
            if (bold)
            {
                l.SemiBold();
                v.Bold();
            }
            if (color is not null)
                v.FontColor(color);
        });
    }
}
