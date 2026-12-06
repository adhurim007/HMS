using HrmsH.Application.Diagnostics.Laboratory;
using HrmsH.Domain.Diagnostics;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HrmsH.Infrastructure.Documents;

/// <summary>50 × 30 mm tube labels: Code 128 barcode, patient, specimen and tests. One label per page for thermal printers.</summary>
public sealed class QuestPdfSampleLabelRenderer : ISampleLabelRenderer
{
    static QuestPdfSampleLabelRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] RenderLabels(IReadOnlyList<SampleLabel> labels) =>
        Document.Create(doc =>
        {
            foreach (var l in labels)
            {
                doc.Page(page =>
                {
                    page.Size(new PageSize(50, 30, Unit.Millimetre));
                    page.Margin(1.5f, Unit.Millimetre);
                    page.DefaultTextStyle(x => x.FontSize(6).LineHeight(1));
                    page.Content().Column(col =>
                    {
                        col.Item().Row(r =>
                        {
                            r.RelativeItem().Text(l.PatientName).Bold().FontSize(7).ClampLines(1);
                            if (l.Urgent) r.AutoItem().Background(Colors.Black).PaddingHorizontal(2).Text("URGJENT").FontColor(Colors.White).Bold();
                        });
                        col.Item().Text($"{l.MedicalRecordNumber}{(l.DateOfBirth is { } d ? " · " + d.ToString("dd.MM.yyyy") : "")}");
                        col.Item().PaddingTop(1).Height(10, Unit.Millimetre).Svg(Code128.ToSvg(l.Barcode, 280, 100));
                        col.Item().AlignCenter().Text(l.Barcode).FontSize(7).Bold().LetterSpacing(0.1f);
                        col.Item().Text($"{l.SampleType} · {l.CollectedAt:dd.MM HH:mm}").SemiBold().ClampLines(1);
                        col.Item().Text(l.Tests).ClampLines(1);
                    });
                });
            }
        }).GeneratePdf();
}
