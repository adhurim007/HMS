using System.Text.Json.Serialization;
using HrmsH.Domain.Common;
using HrmsH.Domain.Patients;

namespace HrmsH.Domain.Clinical;

/// <remarks>Sent and accepted as text in the API ("SickLeave", "Urgent" …).</remarks>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MedicalCertificateType
{
    /// <summary>Sick leave (pushim mjekësor) for an employer.</summary>
    SickLeave = 1,
    /// <summary>Fit for work / sport / driving licence.</summary>
    FitnessCertificate = 2,
    /// <summary>Justified absence from school or university.</summary>
    SchoolExcuse = 3,
    /// <summary>Any other medical statement.</summary>
    General = 4
}

/// <remarks>Sent and accepted as text in the API ("SickLeave", "Urgent" …).</remarks>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ClinicalDocumentStatus
{
    Issued = 1,
    Cancelled = 2
}

/// <summary>Medical certificate (raport mjekësor), e.g. sick leave, issued by a doctor and verifiable by its code.</summary>
public class MedicalCertificate : BaseEntity
{
    /// <summary>Human number, e.g. RM-2026-00042.</summary>
    public string Number { get; set; } = default!;
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = default!;
    public int? VisitId { get; set; }
    /// <summary>Issuing doctor (StaffMemberId).</summary>
    public int DoctorId { get; set; }

    public MedicalCertificateType Type { get; set; }
    public DateTime IssuedAt { get; set; }
    public DateTime ValidFrom { get; set; }
    public DateTime? ValidTo { get; set; }

    public string? DiagnosisCode { get; set; }
    public string? Diagnosis { get; set; }
    /// <summary>Employers do not need the diagnosis: it is printed only when the patient agrees.</summary>
    public bool ShowDiagnosis { get; set; }
    public string? Recommendation { get; set; }

    public ClinicalDocumentStatus Status { get; set; } = ClinicalDocumentStatus.Issued;
    public string? CancelReason { get; set; }

    /// <summary>Random code printed on the document; anyone can check validity with it (no medical details are shown).</summary>
    public string VerificationCode { get; set; } = default!;
}

/// <remarks>Sent and accepted as text in the API ("SickLeave", "Urgent" …).</remarks>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ReferralUrgency
{
    Routine = 1,
    Urgent = 2,
    Emergency = 3
}

/// <remarks>Sent and accepted as text in the API ("SickLeave", "Urgent" …).</remarks>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ReferralStatus
{
    Issued = 1,
    Scheduled = 2,
    Completed = 3,
    Cancelled = 4
}

/// <summary>Referral letter (letër referimi) to a specialist or another institution, followed until it is completed.</summary>
public class Referral : BaseEntity
{
    /// <summary>Human number, e.g. REF-2026-00017.</summary>
    public string Number { get; set; } = default!;
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = default!;
    public int? VisitId { get; set; }
    /// <summary>Referring doctor (StaffMemberId).</summary>
    public int DoctorId { get; set; }

    public string ToSpecialty { get; set; } = default!;
    public string? ToInstitution { get; set; }
    public string? ToDoctor { get; set; }
    public ReferralUrgency Urgency { get; set; } = ReferralUrgency.Routine;

    public string Reason { get; set; } = default!;
    public string? ClinicalSummary { get; set; }
    public string? DiagnosisCode { get; set; }
    public string? Diagnosis { get; set; }

    public DateTime IssuedAt { get; set; }
    public ReferralStatus Status { get; set; } = ReferralStatus.Issued;
    public DateTime? StatusChangedAt { get; set; }
    /// <summary>Appointment date at the other side, or the specialist's answer when completed.</summary>
    public string? StatusNote { get; set; }

    public string VerificationCode { get; set; } = default!;
}
