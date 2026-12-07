using FluentValidation;
using HrmsH.Application.Patients.Commands;

namespace HrmsH.Application.Staff.Commands;

public sealed class CreateStaffMemberCommandValidator : AbstractValidator<CreateStaffMemberCommand>
{
    public CreateStaffMemberCommandValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Phone).ValidPhone();
        RuleFor(x => x.StaffType).IsInEnum();
        RuleFor(x => x.Email).MaximumLength(200).EmailAddress()
            .When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleForEach(x => x.FacilityIds!)
            .GreaterThan(0)
            .When(x => x.FacilityIds is not null);
    }
}

