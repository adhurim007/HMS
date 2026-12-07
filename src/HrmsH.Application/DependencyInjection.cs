using FluentValidation;
using HrmsH.Application.Common.Behaviors;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace HrmsH.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // "Full Name" in the default messages becomes the field's name in the user's language.
        ValidatorOptions.Global.DisplayNameResolver = (_, member, _) => member is null ? null
            : Common.Localization.Tr.T(System.Text.RegularExpressions.Regex.Replace(member.Name, "(?<=[a-z0-9])(?=[A-Z])", " "));

        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(DependencyInjection).Assembly));

        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);

        services.AddScoped<HrmsH.Application.Common.Security.ICurrentClinician, HrmsH.Application.Common.Security.CurrentClinician>();

        services.AddScoped<HrmsH.Application.Billing.Fiscal.IFiscalProvider, HrmsH.Application.Billing.Fiscal.ManualFiscalProvider>();
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(FacilityAccessBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(HrmsH.Application.Common.Security.DoctorOwnershipBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(TransactionBehavior<,>));

        return services;
    }
}

