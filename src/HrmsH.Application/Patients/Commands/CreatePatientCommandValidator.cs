using FluentValidation;

namespace HrmsH.Application.Patients.Commands;

public sealed class CreatePatientCommandValidator : AbstractValidator<CreatePatientCommand>
{
    public CreatePatientCommandValidator()
    {
        RuleFor(x => x.MedicalRecordNumber).ValidMrn();
        RuleFor(x => x.FullName).ValidFullName();
        RuleFor(x => x.Gender).IsInEnum();
        RuleFor(x => x.Email).MaximumLength(200).EmailAddress().When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Phone).ValidPhone();
        RuleFor(x => x.DateOfBirth).ValidDateOfBirth();
        RuleFor(x => x.BloodGroup).ValidBloodGroup();
        RuleFor(x => x.ChronicConditions).MaximumLength(2000);
        RuleFor(x => x.Allergies).MaximumLength(2000);
        RuleFor(x => x.Address).MaximumLength(500);
        RuleFor(x => x.PediatricMtl).ValidMeasurement(500, "MTL");
        RuleFor(x => x.PediatricGjtl).ValidMeasurement(500, "GJTL");
        RuleFor(x => x.PediatricPkl).ValidMeasurement(500, "PKL");
        RuleFor(x => x.ParentGuardianName).MaximumLength(200);
    }
}

