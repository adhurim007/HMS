using FluentValidation;
using HrmsH.Application.Common.Validation;

namespace HrmsH.Application.Patients.Visits.Commands;

public sealed class UpdateVisitCommandValidator : AbstractValidator<UpdateVisitCommand>
{
    public UpdateVisitCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0);
        RuleFor(x => x.VisitDate).NotInFuture();
        RuleFor(x => x.ChiefComplaint).MaximumLength(2000);
        RuleFor(x => x.Diagnosis).MaximumLength(2000);
        RuleFor(x => x.Notes).MaximumLength(20000);
        RuleForEach(x => x.Services).SetValidator(new VisitServiceInputValidator());
    }
}
