using HrmsH.Application.Patients.Photo;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HrmsH.Infrastructure.Documents;

/// <summary>Patient card, 85.6 × 54 mm (ID-1): hospital, photo, name, record number, date of birth and a QR code of the record number.</summary>
public sealed class QuestPdfPatientCardRenderer : IPatientCardRenderer
{
    static QuestPdfPatientCardRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    /// <summary>QR code as SVG; level M survives a worn or partly covered card.</summary>
    public static string QrSvg(string payload)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(4);
    }

    public byte[] RenderPatientCard(PatientCardModel m)
    {
        using var brand = HmsDocument.UseBrand(m.Header);
        var accent = HmsDocument.Accent;
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(new PageSize(85.6f, 54f, Unit.Millimetre));
            page.Margin(0);
            page.DefaultTextStyle(x => x.FontSize(7).LineHeight(1.1f));
            page.Content().Column(col =>
            {
                col.Item().Background(accent).PaddingVertical(2, Unit.Millimetre).PaddingHorizontal(3, Unit.Millimetre).Row(r =>
                {
                    if (m.Header.Logo is { Length: > 0 } logo)
                        r.ConstantItem(7, Unit.Millimetre).Height(7, Unit.Millimetre).Image(logo).FitArea();
                    r.RelativeItem().PaddingLeft(m.Header.Logo is { Length: > 0 } ? 2 : 0, Unit.Millimetre).AlignMiddle().Column(h =>
                    {
                        h.Item().Text(m.Header.HospitalName).FontColor(Colors.White).Bold().FontSize(9).ClampLines(1);
                        h.Item().Text("KARTELA E PACIENTIT").FontColor(Colors.White).FontSize(6).LetterSpacing(0.08f);
                    });
                });
                col.Item().PaddingHorizontal(3, Unit.Millimetre).PaddingTop(2.5f, Unit.Millimetre).Row(r =>
                {
                    r.ConstantItem(18, Unit.Millimetre).Height(23, Unit.Millimetre).Border(0.5f).BorderColor(Colors.Grey.Lighten1).Element(e =>
                    {
                        if (m.Photo is { Length: > 0 } photo) e.Image(photo).FitArea();
                        else e.AlignCenter().AlignMiddle().Text("FOTO").FontColor(Colors.Grey.Lighten1).FontSize(6);
                    });
                    r.RelativeItem().PaddingHorizontal(2.5f, Unit.Millimetre).Column(c =>
                    {
                        c.Item().Text(m.FullName).Bold().FontSize(10).ClampLines(2);
                        c.Item().PaddingTop(1.5f, Unit.Millimetre).Text(t => { t.Span("Nr. kartelës: ").FontColor(Colors.Grey.Darken1); t.Span(m.MedicalRecordNumber).Bold(); });
                        if (m.DateOfBirth is DateTime dob)
                            c.Item().Text(t => { t.Span("Datëlindja: ").FontColor(Colors.Grey.Darken1); t.Span(dob.ToString("dd.MM.yyyy")); });
                        if (m.BloodGroup is { } bg)
                            c.Item().Text(t => { t.Span("Grupi i gjakut: ").FontColor(Colors.Grey.Darken1); t.Span(bg).Bold(); });
                    });
                    r.ConstantItem(21, Unit.Millimetre).Height(21, Unit.Millimetre).Svg(QrSvg(m.QrPayload));
                });
                col.Item().PaddingHorizontal(3, Unit.Millimetre).PaddingTop(1.5f, Unit.Millimetre).Row(r =>
                {
                    r.RelativeItem().Text(m.Header.Phone is { } phone ? $"Tel. {phone}" : (m.Header.HospitalAddress ?? "")).FontSize(6).FontColor(Colors.Grey.Darken1).ClampLines(1);
                    r.AutoItem().Text($"Lëshuar {m.IssuedAt:dd.MM.yyyy}").FontSize(6).FontColor(Colors.Grey.Darken1);
                });
            });
        })).GeneratePdf();
    }
}
