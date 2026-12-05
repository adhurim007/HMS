using HrmsH.Application.Clinical.Documents;
using HrmsH.Application.Common.Localization;
using HrmsH.Domain.Clinical;
using Microsoft.Extensions.Configuration;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HrmsH.Infrastructure.Documents;

/// <summary>Medical certificate (raport mjekësor / pushim mjekësor) and referral letter, A4, in the request's language.</summary>
public sealed class QuestPdfClinicalDocumentRenderer : IClinicalDocumentRenderer
{
    private const string Accent = "#405189";

    static QuestPdfClinicalDocumentRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] Render(ClinicalDocumentPrintModel m) =>
        Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(40);
            page.DefaultTextStyle(x => x.FontSize(10.5f));

            var (title, number, cancelled) = m.Kind == ClinicalDocumentKind.Certificate
                ? (CertificateTitle(m.Certificate!.Type), m.Certificate.Number, m.Certificate.Status == ClinicalDocumentStatus.Cancelled)
                : (Tr.T("Referral letter"), m.Referral!.Number, m.Referral.Status == ReferralStatus.Cancelled);

            page.Header().BorderBottom(2).BorderColor(Accent).PaddingBottom(8).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text(m.Header.HospitalName).FontSize(15).Bold().FontColor(Accent);
                    if (!string.IsNullOrWhiteSpace(m.Header.HospitalAddress)) c.Item().Text(m.Header.HospitalAddress).FontSize(9).FontColor(Colors.Grey.Darken1);
                });
                row.ConstantItem(170).AlignRight().Column(c =>
                {
                    c.Item().AlignRight().Text(number).SemiBold();
                    c.Item().AlignRight().Text($"{Tr.T("Issued")}: {m.IssuedAtLocal:dd.MM.yyyy HH:mm}").FontSize(9).FontColor(Colors.Grey.Darken1);
                });
            });

            page.Content().PaddingVertical(18).Column(col =>
            {
                col.Spacing(12);
                col.Item().AlignCenter().Text(title.ToUpper(Tr.TextCulture)).FontSize(17).Bold().FontColor(Accent);
                if (cancelled)
                    col.Item().Background(Colors.Red.Lighten4).Padding(6).AlignCenter()
                        .Text(Tr.T("CANCELLED – this document is not valid")).SemiBold().FontColor(Colors.Red.Darken3);

                col.Item().Background(Colors.Grey.Lighten4).Padding(10).Row(r =>
                {
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().Text(Tr.T("Patient")).FontSize(8).FontColor(Colors.Grey.Darken1);
                        c.Item().Text(m.Patient.FullName).Bold().FontSize(12);
                        c.Item().Text($"{Tr.T("Record no.")} {m.Patient.MedicalRecordNumber}").FontSize(9);
                    });
                    r.ConstantItem(170).Column(c =>
                    {
                        c.Item().Text(Tr.T("Date of birth")).FontSize(8).FontColor(Colors.Grey.Darken1);
                        c.Item().Text(m.Patient.DateOfBirth is DateTime d ? d.ToString("dd.MM.yyyy") : "–");
                        if (!string.IsNullOrWhiteSpace(m.Gender)) c.Item().Text(m.Gender).FontSize(9);
                    });
                });

                if (m.Certificate is { } cert) CertificateBody(col, cert);
                else ReferralBody(col, m.Referral!);

                col.Item().PaddingTop(30).Row(r =>
                {
                    r.RelativeItem().AlignBottom().Column(c =>
                    {
                        c.Item().Text($"{Tr.T("Place and date")}: ____________________, {m.IssuedAtLocal:dd.MM.yyyy}").FontSize(9);
                    });
                    r.ConstantItem(220).Column(c =>
                    {
                        var doctor = m.Certificate?.DoctorName ?? m.Referral?.DoctorName ?? "";
                        c.Item().AlignCenter().Text(doctor).SemiBold();
                        var line2 = string.Join(" · ", new[] { m.DoctorSpecialty, m.DoctorLicense is null ? null : $"{Tr.T("Licence")} {m.DoctorLicense}" }.Where(x => !string.IsNullOrWhiteSpace(x)));
                        if (line2.Length > 0) c.Item().AlignCenter().Text(line2).FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                        c.Item().PaddingTop(28).LineHorizontal(0.6f);
                        c.Item().AlignCenter().Text(Tr.T("Doctor's signature and stamp")).FontSize(8).FontColor(Colors.Grey.Darken1);
                    });
                });
            });

            page.Footer().Column(f =>
            {
                var code = m.Certificate?.VerificationCode ?? m.Referral!.VerificationCode;
                f.Item().Border(0.6f).BorderColor(Colors.Grey.Lighten1).Padding(6).Row(r =>
                {
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().Text(Tr.T("Verify this document")).FontSize(8).SemiBold();
                        c.Item().Text(m.VerificationUrl).FontSize(8).FontColor(Accent);
                    });
                    r.ConstantItem(150).AlignRight().AlignMiddle().Text(code).FontSize(13).Bold().LetterSpacing(0.08f);
                });
                f.Item().PaddingTop(4).Text($"{Tr.T("Printed")} {m.PrintedAt:dd.MM.yyyy HH:mm}{(m.PrintedBy is null ? "" : " · " + m.PrintedBy)}")
                    .FontSize(7).FontColor(Colors.Grey.Darken1);
            });
        })).GeneratePdf();

    private static string CertificateTitle(MedicalCertificateType t) => t switch
    {
        MedicalCertificateType.SickLeave => Tr.T("Sick leave certificate"),
        MedicalCertificateType.FitnessCertificate => Tr.T("Medical fitness certificate"),
        MedicalCertificateType.SchoolExcuse => Tr.T("Medical excuse for school"),
        _ => Tr.T("Medical certificate")
    };

    private static void CertificateBody(ColumnDescriptor col, MedicalCertificateDto c)
    {
        var period = c.ValidTo is DateTime to
            ? Tr.F("from {0} to {1} ({2} days)", c.ValidFrom.ToString("dd.MM.yyyy"), to.ToString("dd.MM.yyyy"), c.Days ?? 1)
            : Tr.F("from {0}", c.ValidFrom.ToString("dd.MM.yyyy"));
        var statement = c.Type switch
        {
            MedicalCertificateType.SickLeave => Tr.F("It is certified that the patient was examined and is temporarily unable to work {0}.", period),
            MedicalCertificateType.SchoolExcuse => Tr.F("It is certified that the patient was examined and was unable to attend school {0}.", period),
            MedicalCertificateType.FitnessCertificate => Tr.F("It is certified that the patient was examined and is medically fit {0}.", period),
            _ => Tr.F("It is certified that the patient was examined on this date. Validity: {0}.", period)
        };
        col.Item().PaddingTop(6).Text(statement).FontSize(11.5f).LineHeight(1.4f);

        if (c.ShowDiagnosis && (c.Diagnosis is not null || c.DiagnosisCode is not null))
            col.Item().Text(t =>
            {
                t.Span(Tr.T("Diagnosis") + ": ").SemiBold();
                t.Span(c.Diagnosis ?? "");
                if (c.DiagnosisCode is not null) t.Span($" (ICD-10 {c.DiagnosisCode})").FontColor(Colors.Grey.Darken2);
            });
        else
            col.Item().Text(Tr.T("The diagnosis is kept in the medical record and is not stated here.")).FontSize(9).Italic().FontColor(Colors.Grey.Darken1);

        if (!string.IsNullOrWhiteSpace(c.Recommendation))
            col.Item().Text(t => { t.Span(Tr.T("Recommendation") + ": ").SemiBold(); t.Span(c.Recommendation); });
    }

    private static void ReferralBody(ColumnDescriptor col, ReferralDto r)
    {
        col.Item().Table(t =>
        {
            t.ColumnsDefinition(cd => { cd.ConstantColumn(130); cd.RelativeColumn(); });
            void Row(string label, string? value, bool strong = false)
            {
                if (string.IsNullOrWhiteSpace(value)) return;
                t.Cell().PaddingVertical(3).Text(label).FontColor(Colors.Grey.Darken1);
                var cell = t.Cell().PaddingVertical(3).Text(value);
                if (strong) cell.SemiBold();
            }
            Row(Tr.T("Referred to"), r.ToSpecialty, true);
            Row(Tr.T("Institution"), r.ToInstitution);
            Row(Tr.T("Doctor"), r.ToDoctor);
            Row(Tr.T("Urgency"), Tr.T(r.Urgency), r.Urgency != ReferralUrgency.Routine);
            Row(Tr.T("Diagnosis"), r.Diagnosis is null && r.DiagnosisCode is null ? null : $"{r.Diagnosis}{(r.DiagnosisCode is null ? "" : $" (ICD-10 {r.DiagnosisCode})")}");
        });
        if (r.Urgency != ReferralUrgency.Routine)
            col.Item().Background(r.Urgency == ReferralUrgency.Emergency ? Colors.Red.Lighten4 : Colors.Orange.Lighten4).Padding(6)
                .Text(r.Urgency == ReferralUrgency.Emergency ? Tr.T("EMERGENCY – the patient should be seen immediately.") : Tr.T("URGENT – please see the patient as soon as possible."))
                .SemiBold();
        col.Item().Text(Tr.T("Reason for referral")).SemiBold();
        col.Item().Text(r.Reason).LineHeight(1.35f);
        if (!string.IsNullOrWhiteSpace(r.ClinicalSummary))
        {
            col.Item().Text(Tr.T("Clinical summary and therapy so far")).SemiBold();
            col.Item().Text(r.ClinicalSummary).LineHeight(1.35f);
        }
        col.Item().PaddingTop(4).Text(Tr.T("Please send your findings back to the referring doctor.")).FontSize(9).Italic().FontColor(Colors.Grey.Darken1);
    }
}

/// <summary>Public links printed on documents. "App:PublicUrl" is the address patients and employers can open (the frontend).</summary>
public sealed class PublicLinks : IPublicLinks
{
    private readonly string _base;

    public PublicLinks(IConfiguration config)
    {
        _base = (config["App:PublicUrl"] ?? config["Cors:AllowedOrigins:0"] ?? "http://localhost:4200").TrimEnd('/');
    }

    public string Verification(string code) => $"{_base}/verify/{code}";
}
