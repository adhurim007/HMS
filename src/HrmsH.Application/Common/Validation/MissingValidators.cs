using System.Text.RegularExpressions;
using FluentValidation;
using HrmsH.Application.Appointments.Commands;
using HrmsH.Application.Billing.DoctorRevenueRules.Commands;
using HrmsH.Application.Billing.Services;
using HrmsH.Application.Clinical.Documents;
using HrmsH.Application.Clinical.Prescriptions;
using HrmsH.Application.Diagnostics.Laboratory;
using HrmsH.Application.Inpatient;
using HrmsH.Application.Insurance;
using HrmsH.Application.Localization;
using HrmsH.Application.Menus.Commands;
using HrmsH.Application.Patients.Duplicates;
using HrmsH.Application.Pharmacy.Procurement;
using HrmsH.Application.Queue;
using HrmsH.Application.Staff.Doctors.Commands;

namespace HrmsH.Application.Common.Validation;

// Validators for commands that had none. Limits follow the database columns, so a too-long value gets a
// readable 400 instead of a database error, and ids / enums are checked before any handler runs.

public sealed class CancelMedicalCertificateCommandValidator : AbstractValidator<CancelMedicalCertificateCommand>
{
    public CancelMedicalCertificateCommandValidator()
    {
        RuleFor(x => x.CertificateId).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Write why the certificate is cancelled.").MaximumLength(500);
    }
}

public sealed class UpdateReferralStatusCommandValidator : AbstractValidator<UpdateReferralStatusCommand>
{
    public UpdateReferralStatusCommandValidator()
    {
        RuleFor(x => x.ReferralId).GreaterThan(0);
        RuleFor(x => x.Status).IsInEnum();
        RuleFor(x => x.Note).MaximumLength(1000);
    }
}

public sealed class ChangeAppointmentStatusCommandValidator : AbstractValidator<ChangeAppointmentStatusCommand>
{
    public ChangeAppointmentStatusCommandValidator()
    {
        RuleFor(x => x.Reason).MaximumLength(300);
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.Status).IsInEnum();
    }
}

public sealed class ChangePurchaseOrderCommandValidator : AbstractValidator<ChangePurchaseOrderCommand>
{
    public ChangePurchaseOrderCommandValidator()
    {
        RuleFor(x => x.OrderId).GreaterThan(0);
        RuleFor(x => x.Action).IsInEnum();
    }
}

public sealed class ChangeQueueTicketCommandValidator : AbstractValidator<ChangeQueueTicketCommand>
{
    public ChangeQueueTicketCommandValidator()
    {
        RuleFor(x => x.TicketId).GreaterThan(0);
        RuleFor(x => x.Action).IsInEnum();
        RuleFor(x => x.Room).MaximumLength(50);
    }
}

public sealed class CreateMenuCommandValidator : AbstractValidator<CreateMenuCommand>
{
    public CreateMenuCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.MenuKey).NotEmpty().MaximumLength(100)
            .Matches("^[A-Za-z0-9._-]+$").WithMessage("The menu key may contain only letters, digits, '.', '_' and '-'.");
        RuleFor(x => x.Url).MaximumLength(500)
            .Must(u => string.IsNullOrWhiteSpace(u) || u.StartsWith('/')).WithMessage("The menu link must start with '/'.");
        RuleFor(x => x.Icon).MaximumLength(100);
        RuleFor(x => x.ParentId).GreaterThan(0).When(x => x.ParentId.HasValue);
        RuleFor(x => x.DisplayOrder).InclusiveBetween(0, 10_000);
    }
}

public sealed class DispensePrescriptionCommandValidator : AbstractValidator<DispensePrescriptionCommand>
{
    public DispensePrescriptionCommandValidator()
    {
        RuleFor(x => x.PrescriptionId).GreaterThan(0);
        RuleFor(x => x.Items).NotNull();
        RuleForEach(x => x.Items).ChildRules(i =>
        {
            i.RuleFor(x => x.PrescriptionItemId).GreaterThan(0);
            i.RuleFor(x => x.Quantity).GreaterThanOrEqualTo(0);
        });
        RuleFor(x => x.SafetyOverrideReason).MaximumLength(500);
    }
}

public sealed class MarkLaboratoryOrderPaidCommandValidator : AbstractValidator<MarkLaboratoryOrderPaidCommand>
{
    public MarkLaboratoryOrderPaidCommandValidator()
    {
        RuleFor(x => x.OrderId).GreaterThan(0);
        RuleFor(x => x.PaymentMethod)
            .Must(m => HrmsH.Application.Billing.Payments.PaymentRules.IsPatientMethod(m) && !HrmsH.Application.Billing.Payments.PaymentRules.NeedsReference(m))
            .WithMessage("At the laboratory the patient pays with cash, card or POS; bank transfers are recorded in billing.");
    }
}

public sealed class CollectAllSamplesCommandValidator : AbstractValidator<CollectAllSamplesCommand>
{
    public CollectAllSamplesCommandValidator()
    {
        RuleFor(x => x.OrderId).GreaterThan(0);
        RuleFor(x => x.CollectedById).GreaterThan(0).WithMessage("Select who collected the samples.");
    }
}

public sealed class ReceiveSampleCommandValidator : AbstractValidator<ReceiveSampleCommand>
{
    public ReceiveSampleCommandValidator() => RuleFor(x => x.Barcode).NotEmpty().MaximumLength(100);
}

public sealed class ValidateLaboratoryResultsCommandValidator : AbstractValidator<ValidateLaboratoryResultsCommand>
{
    public ValidateLaboratoryResultsCommandValidator()
    {
        RuleFor(x => x.OrderId).GreaterThan(0);
        RuleFor(x => x.ValidatedById).GreaterThan(0).WithMessage("Select who validates the results.");
    }
}

public sealed class MergePatientsCommandValidator : AbstractValidator<MergePatientsCommand>
{
    public MergePatientsCommandValidator()
    {
        RuleFor(x => x.KeepPatientId).GreaterThan(0);
        RuleFor(x => x.MergePatientId).GreaterThan(0)
            .NotEqual(x => x.KeepPatientId).WithMessage("A patient cannot be merged into itself.");
    }
}

public sealed class SetBedStatusCommandValidator : AbstractValidator<SetBedStatusCommand>
{
    public SetBedStatusCommandValidator()
    {
        RuleFor(x => x.BedId).GreaterThan(0);
        RuleFor(x => x.Status).IsInEnum();
    }
}

public sealed class TransferPatientCommandValidator : AbstractValidator<TransferPatientCommand>
{
    public TransferPatientCommandValidator()
    {
        RuleFor(x => x.AdmissionId).GreaterThan(0);
        RuleFor(x => x.ToBedId).GreaterThan(0).WithMessage("Choose the bed to move the patient to.");
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class StopMedicationOrderCommandValidator : AbstractValidator<StopMedicationOrderCommand>
{
    public StopMedicationOrderCommandValidator()
    {
        RuleFor(x => x.OrderId).GreaterThan(0);
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class ApplyInsuranceCommandValidator : AbstractValidator<ApplyInsuranceCommand>
{
    public ApplyInsuranceCommandValidator()
    {
        RuleFor(x => x.InvoiceId).GreaterThan(0);
        RuleFor(x => x.PatientInsuranceId).GreaterThan(0).When(x => x.PatientInsuranceId.HasValue);
    }
}

public sealed class SubmitClaimsCommandValidator : AbstractValidator<SubmitClaimsCommand>
{
    public SubmitClaimsCommandValidator()
    {
        RuleFor(x => x.ClaimIds).NotEmpty().WithMessage("Select at least one claim.")
            .Must(ids => ids.Count <= 500).WithMessage("Submit at most 500 claims at once.");
        RuleForEach(x => x.ClaimIds).GreaterThan(0);
    }
}

public sealed class UpsertDoctorProfileCommandValidator : AbstractValidator<UpsertDoctorProfileCommand>
{
    public UpsertDoctorProfileCommandValidator()
    {
        RuleFor(x => x.StaffMemberId).GreaterThan(0);
        RuleFor(x => x.Specialty).MaximumLength(200);
        RuleFor(x => x.LicenseNumber).MaximumLength(100);
    }
}

public sealed class UpsertDoctorVisitSettingsCommandValidator : AbstractValidator<UpsertDoctorVisitSettingsCommand>
{
    public UpsertDoctorVisitSettingsCommandValidator()
    {
        RuleFor(x => x.StaffMemberId).GreaterThan(0);
        RuleFor(x => x.MinVisitDurationMinutes).InclusiveBetween(5, 240)
            .WithMessage("The visit length must be between 5 and 240 minutes.");
    }
}

public sealed class UpsertDoctorWeeklyScheduleCommandValidator : AbstractValidator<UpsertDoctorWeeklyScheduleCommand>
{
    private static readonly Regex Time = new(@"^([01]?\d|2[0-3]):[0-5]\d(:[0-5]\d)?$", RegexOptions.Compiled);

    private static TimeSpan? Parse(string? t) => t is not null && Time.IsMatch(t) && TimeSpan.TryParse(t, out var v) ? v : null;

    public UpsertDoctorWeeklyScheduleCommandValidator()
    {
        RuleFor(x => x.StaffMemberId).GreaterThan(0);
        RuleFor(x => x.Days).NotNull()
            .Must(d => d.Select(x => x.DayOfWeek).Distinct().Count() == d.Count).WithMessage("Each day of the week may appear only once.");
        RuleForEach(x => x.Days).ChildRules(d =>
        {
            d.RuleFor(x => x.DayOfWeek).InclusiveBetween(0, 6);
            d.When(x => x.IsWorking, () =>
            {
                d.RuleFor(x => x.StartTime).Must(t => Parse(t) is not null).WithMessage("Write the start time as HH:mm.");
                d.RuleFor(x => x.EndTime).Must(t => Parse(t) is not null).WithMessage("Write the end time as HH:mm.");
                d.RuleFor(x => x).Must(x => Parse(x.StartTime) < Parse(x.EndTime))
                    .When(x => Parse(x.StartTime) is not null && Parse(x.EndTime) is not null)
                    .WithMessage("The working day must end after it starts.");
            });
        });
    }
}

public sealed class UpsertDoctorRevenueRuleCommandValidator : AbstractValidator<UpsertDoctorRevenueRuleCommand>
{
    public UpsertDoctorRevenueRuleCommandValidator()
    {
        RuleFor(x => x.MinVisitsPerDay).GreaterThanOrEqualTo(0);
        RuleFor(x => x.MaxVisitsPerDay).GreaterThanOrEqualTo(x => x.MinVisitsPerDay).When(x => x.MaxVisitsPerDay.HasValue)
            .WithMessage("The maximum visits per day cannot be below the minimum.");
        RuleFor(x => x.DoctorSharePercent).InclusiveBetween(0, 100);
        RuleFor(x => x.HospitalSharePercent).InclusiveBetween(0, 100);
        RuleFor(x => x).Must(x => x.DoctorSharePercent + x.HospitalSharePercent == 100)
            .WithMessage("The doctor and hospital shares must add up to 100%.");
    }
}

public sealed class SetDoctorServicesCommandValidator : AbstractValidator<SetDoctorServicesCommand>
{
    public SetDoctorServicesCommandValidator()
    {
        RuleFor(x => x.StaffMemberId).GreaterThan(0);
        RuleForEach(x => x.ServiceItemIds).GreaterThan(0);
    }
}

public sealed class SetDepartmentServicesCommandValidator : AbstractValidator<SetDepartmentServicesCommand>
{
    public SetDepartmentServicesCommandValidator()
    {
        RuleFor(x => x.DepartmentId).GreaterThan(0);
        RuleForEach(x => x.ServiceItemIds).GreaterThan(0);
    }
}

public sealed class UpsertLanguageCommandValidator : AbstractValidator<UpsertLanguageCommand>
{
    public UpsertLanguageCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(10).Matches("^[a-zA-Z]{2,3}(-[a-zA-Z]{2,4})?$")
            .WithMessage("Use a language code such as 'sq', 'en' or 'sr-Latn'.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.IsActive).Equal(true).When(x => x.IsDefault).WithMessage("The default language must be active.");
    }
}

public sealed class UpsertTranslationsCommandValidator : AbstractValidator<UpsertTranslationsCommand>
{
    public UpsertTranslationsCommandValidator()
    {
        RuleFor(x => x.LanguageCode).NotEmpty().MaximumLength(10);
        RuleFor(x => x.Items).NotNull().Must(i => i.Count <= 5000).WithMessage("Save at most 5000 translations at once.");
        RuleForEach(x => x.Items).ChildRules(i =>
        {
            i.RuleFor(x => x.Key).NotEmpty().MaximumLength(200);
            i.RuleFor(x => x.Value).NotNull().MaximumLength(1000);
        });
    }
}
