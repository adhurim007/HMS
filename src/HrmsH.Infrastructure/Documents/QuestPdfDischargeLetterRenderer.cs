using HrmsH.Application.Inpatient;
using HrmsH.Domain.Diagnostics;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HrmsH.Infrastructure.Documents;

/// <summary>A4 discharge letter (epikriza). Shares the visual language of the other HMS documents.</summary>
public sealed class QuestPdfDischargeLetterRenderer : IDischargeLetterRenderer
{
    private const string Accent = "#405189";

    static QuestPdfDischargeLetterRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] RenderDischargeLetter(DischargeLetterModel m) =>
        Document.Create(doc => doc.Page(page =>
        {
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
                row.ConstantItem(190).AlignRight().Column(c =>
                {
                    c.Item().AlignRight().Text("DISCHARGE LETTER").FontSize(13).SemiBold();
                    c.Item().AlignRight().Text("Epikriza").FontSize(10).Italic().FontColor(Colors.Grey.Darken1);
                    c.Item().AlignRight().Text($"Admission #{m.AdmissionId}").FontSize(9);
                });
            });

            page.Content().PaddingVertical(12).Column(col =>
            {
                col.Spacing(10);

                if (m.IsDraft)
                {
                    col.Item().Background(Colors.Orange.Lighten4).Padding(6).AlignCenter()
                        .Text("DRAFT – the patient has not been discharged yet").SemiBold().FontColor(Colors.Orange.Darken3);
                }

                // Patient & stay
                col.Item().Background(Colors.Grey.Lighten4).Padding(8).Row(r =>
                {
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().Text(m.Patient.FullName).FontSize(12).SemiBold();
                        c.Item().Text($"MRN {m.Patient.MedicalRecordNumber}" +
                                      (m.Patient.DateOfBirth is DateTime dob ? $" · born {dob:dd.MM.yyyy}" : "") +
                                      (string.IsNullOrWhiteSpace(m.Gender) || m.Gender == "Unknown" ? "" : $" · {m.Gender}")).FontSize(9);
                    });
                    r.RelativeItem().Column(c =>
                    {
                        c.Item().AlignRight().Text($"{m.Ward}").FontSize(9);
                        c.Item().AlignRight().Text($"Admitted {m.AdmittedAt:dd.MM.yyyy HH:mm}").FontSize(9);
                        c.Item().AlignRight().Text(m.DischargedAt is DateTime d ? $"Discharged {d:dd.MM.yyyy HH:mm} · {m.LengthOfStayDays} night(s)" : $"In hospital · day {m.LengthOfStayDays}").FontSize(9);
                    });
                });

                if (!string.IsNullOrWhiteSpace(m.Allergies))
                {
                    col.Item().Border(1).BorderColor(Colors.Red.Lighten2).Padding(6)
                        .Text(t => { t.Span("Allergies: ").Bold().FontColor(Colors.Red.Darken2); t.Span(m.Allergies); });
                }

                Section(col, "Diagnoses", c =>
                {
                    DiagnosisRow(c, "Final diagnosis", m.DischargeDiagnosis, m.DischargeDiagnosisCode);
                    DiagnosisRow(c, "Admitting diagnosis", m.AdmittingDiagnosis, m.AdmittingDiagnosisCode);
                });

                if (!string.IsNullOrWhiteSpace(m.AdmissionReason))
                    Section(col, "Reason for admission", c => c.Item().Text(m.AdmissionReason));

                Section(col, "Clinical course", c =>
                    c.Item().Text(string.IsNullOrWhiteSpace(m.ClinicalCourse) ? "—" : m.ClinicalCourse));

                if (m.Medications.Count > 0)
                {
                    Section(col, "Medication during the stay", c => c.Item().Table(table =>
                    {
                        table.ColumnsDefinition(x =>
                        {
                            x.RelativeColumn(4); x.RelativeColumn(2); x.RelativeColumn(2); x.RelativeColumn(2.4f); x.RelativeColumn(2.2f);
                        });
                        table.Header(h =>
                        {
                            foreach (var title in new[] { "Drug", "Dose", "Route", "Schedule", "Period" })
                                h.Cell().BorderBottom(1).BorderColor(Accent).PaddingVertical(3).Text(title).SemiBold().FontSize(9);
                        });
                        foreach (var med in m.Medications)
                        {
                            table.Cell().PaddingVertical(2).Text(med.Drug).FontSize(9);
                            table.Cell().PaddingVertical(2).Text(med.Dose).FontSize(9);
                            table.Cell().PaddingVertical(2).Text(med.Route).FontSize(9);
                            table.Cell().PaddingVertical(2).Text(med.Schedule).FontSize(9);
                            table.Cell().PaddingVertical(2).Text(med.Period).FontSize(9);
                        }
                    }));
                }

                if (m.AbnormalLabs.Count > 0)
                {
                    Section(col, "Abnormal laboratory results", c => c.Item().Table(table =>
                    {
                        table.ColumnsDefinition(x => { x.RelativeColumn(2); x.RelativeColumn(4); x.RelativeColumn(2); x.RelativeColumn(2.5f); x.RelativeColumn(1.5f); });
                        foreach (var l in m.AbnormalLabs)
                        {
                            table.Cell().PaddingVertical(2).Text(l.At.ToString("dd.MM HH:mm")).FontSize(9);
                            table.Cell().PaddingVertical(2).Text(l.Test).FontSize(9);
                            table.Cell().PaddingVertical(2).Text($"{l.Value} {l.Unit}").Bold().FontSize(9).FontColor(Colors.Red.Darken2);
                            table.Cell().PaddingVertical(2).Text(l.ReferenceRange ?? "").FontSize(9);
                            table.Cell().PaddingVertical(2).Text(l.Flag switch
                            {
                                LaboratoryResultFlag.High => "↑ High",
                                LaboratoryResultFlag.Low => "↓ Low",
                                LaboratoryResultFlag.Critical => "‼ Critical",
                                _ => ""
                            }).FontSize(9);
                        }
                    }));
                }

                if (!string.IsNullOrWhiteSpace(m.LastVitals))
                    Section(col, "Vital signs at discharge", c => c.Item().Text(m.LastVitals).FontSize(9));

                Section(col, "Outcome and recommendations", c =>
                {
                    if (!string.IsNullOrWhiteSpace(m.Disposition))
                        c.Item().Text(t => { t.Span("Outcome: ").SemiBold(); t.Span(m.Disposition); });
                    c.Item().Text(string.IsNullOrWhiteSpace(m.FollowUp) ? "—" : m.FollowUp);
                });

                col.Item().PaddingTop(24).Row(r =>
                {
                    r.RelativeItem();
                    r.ConstantItem(220).Column(c =>
                    {
                        c.Item().AlignCenter().Text(m.AttendingDoctor ?? "Attending physician").SemiBold();
                        c.Item().PaddingTop(26).LineHorizontal(0.5f);
                        c.Item().AlignCenter().Text("Signature and stamp").FontSize(8).FontColor(Colors.Grey.Darken1);
                    });
                });
            });

            page.Footer().BorderTop(0.5f).BorderColor(Colors.Grey.Lighten1).PaddingTop(4).Row(r =>
            {
                r.RelativeItem().Text($"Printed {m.PrintedAt:dd.MM.yyyy HH:mm}{(m.PrintedBy is null ? "" : " by " + m.PrintedBy)}")
                    .FontSize(8).FontColor(Colors.Grey.Darken1);
                r.ConstantItem(80).AlignRight().Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(8).FontColor(Colors.Grey.Darken1));
                    t.Span("Page ");
                    t.CurrentPageNumber();
                    t.Span(" / ");
                    t.TotalPages();
                });
            });
        })).GeneratePdf();

    private static void Section(ColumnDescriptor col, string title, Action<ColumnDescriptor> body)
    {
        col.Item().Column(c =>
        {
            c.Item().PaddingBottom(3).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten1)
                .Text(title.ToUpperInvariant()).FontSize(9).SemiBold().FontColor(Accent);
            c.Item().PaddingTop(4).Column(body);
        });
    }

    private static void DiagnosisRow(ColumnDescriptor c, string label, string? text, string? code)
    {
        c.Item().Row(r =>
        {
            r.ConstantItem(130).Text(label).FontColor(Colors.Grey.Darken2);
            r.RelativeItem().Text(t =>
            {
                if (!string.IsNullOrWhiteSpace(code)) t.Span($"{code}  ").Bold();
                t.Span(string.IsNullOrWhiteSpace(text) ? "—" : text);
            });
        });
    }
}
