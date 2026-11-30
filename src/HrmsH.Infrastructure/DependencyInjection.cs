using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Infrastructure.Persistence;
using HrmsH.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HrmsH.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<HrmsDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("DefaultConnection")));

        services.AddScoped<IHrmsDbContext>(sp => sp.GetRequiredService<HrmsDbContext>());

        services.AddScoped<IDateTime, DateTimeService>();

        services.AddScoped<HrmsH.Application.Messaging.AppointmentReminderProcessor>();
        services.AddSingleton<HrmsH.Application.Messaging.IMessageSender, HrmsH.Infrastructure.Messaging.SmtpEmailSender>();

        services.AddSingleton<HrmsH.Infrastructure.Documents.QuestPdfBillingDocumentRenderer>();
        services.AddSingleton<HrmsH.Application.Billing.Documents.IBillingDocumentRenderer>(sp =>
            sp.GetRequiredService<HrmsH.Infrastructure.Documents.QuestPdfBillingDocumentRenderer>());
        services.AddSingleton<HrmsH.Application.Diagnostics.Documents.ILabReportRenderer>(sp =>
            sp.GetRequiredService<HrmsH.Infrastructure.Documents.QuestPdfBillingDocumentRenderer>());

        return services;
    }
}

