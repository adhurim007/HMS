using HrmsH.Application.Clinical.Prescriptions;
using HrmsH.Domain.Patients;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HrmsH.Infrastructure.Documents;

/// <summary>A5 prescription ("Rp.") the patient takes to the pharmacy.</summary>
public sealed class QuestPdfPrescriptionRenderer : IPrescriptionRenderer
{
    private const string Accent = "#405189";

    static QuestPdfPrescriptionRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] RenderPrescription(PrescriptionPrintModel m) =>
        Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A5);
            page.Margin(24);
            page.DefaultTextStyle(x => x.FontSize(9));

            page.Header().BorderBottom(1.5f).BorderColor(Accent).PaddingBottom(6).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text(m.Header.HospitalName).FontSize(13).Bold().FontColor(Accent);
                    if (!string.IsNullOrWhiteSpace(m.Header.FacilityName)) c.Item().Text(m.Header.FacilityName);
                    if (!string.IsNullOrWhiteSpace(m.Header.HospitalAddress)) c.Item().Text(m.Header.HospitalAddress).FontSize(8).FontColor(Colors.Grey.Darken1);
                });
                row.ConstantItem(120).AlignRight().Column(c =>
                {
                    c.Item().AlignRight().Text("PRESCRIPTION").FontSize(11).SemiBold();
                    c.Item().AlignRight().Text($"No. {m.PrescriptionId:D6}");
                    c.Item().AlignRight().Text($"{m.IssuedAt:dd.MM.yyyy}").FontSize(8).FontColor(Colors.Grey.Darken1);
                });
            });

            page.Content().PaddingVertical(10).Column(col =>
            {
                col.Spacing(8);
                if (m.Status == PrescriptionStatus.Cancelled)
                {
                    col.Item().Background(Colors.Red.Lighten4).Padding(5).AlignCenter()
                        .Text("CANCELLED – not valid for dispensing").SemiBold().FontColor(Colors.Red.Darken3);
                }
                else if (m.Status == PrescriptionStatus.Dispensed)
                {
                    col.Item().Background(Colors.Grey.Lighten3).Padding(5).AlignCenter()
                        .Text("COPY – already dispensed").SemiBold().FontColor(Colors.Grey.Darken2);
                }

                col.Item().Background(Colors.Grey.Lighten4).Padding(6).Row(r =>
                {
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().Text("Patient").FontSize(7).FontColor(Colors.Grey.Darken1);
                        c.Item().Text(m.Patient.FullName).SemiBold();
                        c.Item().Text($"MRN {m.Patient.MedicalRecordNumber}").FontSize(8);
                    });
                    r.ConstantItem(110).Column(c =>
                    {
                        c.Item().Text("Date of birth").FontSize(7).FontColor(Colors.Grey.Darken1);
                        c.Item().Text(m.Patient.DateOfBirth is DateTime dob ? dob.ToString("dd.MM.yyyy") : "–");
                        if (!string.IsNullOrWhiteSpace(m.Patient.Phone)) c.Item().Text(m.Patient.Phone).FontSize(8);
                    });
                });

                if (!string.IsNullOrWhiteSpace(m.Diagnosis))
                    col.Item().Text(t => { t.Span("Diagnosis: ").SemiBold(); t.Span(m.Diagnosis); });

                col.Item().Text("Rp.").FontSize(14).Bold().Italic().FontColor(Accent);

                var n = 1;
                foreach (var l in m.Lines)
                {
                    col.Item().BorderLeft(2).BorderColor(Accent).PaddingLeft(6).Column(c =>
                    {
                        c.Item().Row(r =>
                        {
                            r.RelativeItem().Text($"{n}. {l.Medicine}").SemiBold().FontSize(10);
                            r.ConstantItem(60).AlignRight().Text($"Qty {l.Quantity}").SemiBold();
                        });
                        var sig = string.Join(" · ", new[] { l.Dosage, l.Frequency, l.Duration }.Where(x => !string.IsNullOrWhiteSpace(x)));
                        if (sig.Length > 0) c.Item().Text($"S. {sig}");
                        if (!string.IsNullOrWhiteSpace(l.Instructions)) c.Item().Text(l.Instructions).Italic().FontColor(Colors.Grey.Darken2);
                    });
                    n++;
                }

                if (!string.IsNullOrWhiteSpace(m.Notes))
                    col.Item().PaddingTop(4).Text(t => { t.Span("Notes: ").SemiBold(); t.Span(m.Notes); });

                col.Item().PaddingTop(18).Row(r =>
                {
                    r.RelativeItem();
                    r.ConstantItem(150).Column(c =>
                    {
                        c.Item().AlignCenter().Text(m.DoctorName ?? "Doctor").SemiBold();
                        c.Item().PaddingTop(20).LineHorizontal(0.5f);
                        c.Item().AlignCenter().Text("Signature and stamp").FontSize(7).FontColor(Colors.Grey.Darken1);
                    });
                });
            });

            page.Footer().BorderTop(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingTop(3)
                .Text($"Printed {m.PrintedAt:dd.MM.yyyy HH:mm}{(m.PrintedBy is null ? "" : " by " + m.PrintedBy)}")
                .FontSize(7).FontColor(Colors.Grey.Darken1);
        })).GeneratePdf();
}
