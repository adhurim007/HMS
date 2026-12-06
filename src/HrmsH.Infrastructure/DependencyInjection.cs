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
            options.UseSqlServer(configuration.GetConnectionString("DefaultConnection"))
                // Commands run inside one explicit transaction (TransactionBehavior) that is rolled back as a whole
                // on failure, so EF's per-SaveChanges savepoints are not needed when MARS disables them.
                .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.SqlServerEventId.SavepointsDisabledBecauseOfMARS)));

        services.AddScoped<IHrmsDbContext>(sp => sp.GetRequiredService<HrmsDbContext>());

        services.AddScoped<IDateTime, DateTimeService>();
        services.AddScoped<HrmsH.Application.Staff.Doctors.IUserAccountService, HrmsH.Infrastructure.Identity.UserAccountService>();
        services.AddScoped<HrmsH.Application.Portal.IPortalAccountService, HrmsH.Infrastructure.Identity.PortalAccountService>();

        services.AddScoped<HrmsH.Application.Messaging.AppointmentReminderProcessor>();
        services.AddSingleton<HrmsH.Application.Messaging.IMessageSender, HrmsH.Infrastructure.Messaging.SmtpEmailSender>();
        services.AddSingleton<HrmsH.Application.Messaging.IMessageSender, HrmsH.Infrastructure.Messaging.HttpSmsSender>();

        services.AddSingleton<HrmsH.Application.Inpatient.IDischargeLetterRenderer, HrmsH.Infrastructure.Documents.QuestPdfDischargeLetterRenderer>();
        services.AddSingleton<HrmsH.Application.Pharmacy.Procurement.IPurchaseOrderRenderer, HrmsH.Infrastructure.Documents.QuestPdfPurchaseOrderRenderer>();
        services.AddSingleton<HrmsH.Application.Clinical.Prescriptions.IPrescriptionRenderer, HrmsH.Infrastructure.Documents.QuestPdfPrescriptionRenderer>();
        services.AddSingleton<HrmsH.Application.Reports.Center.IReportExporter, HrmsH.Infrastructure.Documents.ReportExporter>();
        services.AddSingleton<HrmsH.Application.Clinical.Documents.IClinicalDocumentRenderer, HrmsH.Infrastructure.Documents.QuestPdfClinicalDocumentRenderer>();
        services.AddSingleton<HrmsH.Application.Clinical.Documents.IPublicLinks, HrmsH.Infrastructure.Documents.PublicLinks>();
        services.AddSingleton<HrmsH.Application.Diagnostics.Laboratory.ISampleLabelRenderer, HrmsH.Infrastructure.Documents.QuestPdfSampleLabelRenderer>();
        services.AddSingleton<HrmsH.Application.Patients.Photo.IPatientCardRenderer, HrmsH.Infrastructure.Documents.QuestPdfPatientCardRenderer>();
        services.AddMemoryCache();
        services.AddScoped<HrmsH.Application.Organization.Hospitals.IHospitalModuleStore, HrmsH.Infrastructure.Identity.HospitalModuleStore>();
        services.AddScoped<HrmsH.Application.Administration.Permissions.IPermissionOverrideStore, HrmsH.Infrastructure.Identity.PermissionOverrideStore>();
        services.AddSingleton<HrmsH.Infrastructure.Documents.QuestPdfBillingDocumentRenderer>();
        services.AddSingleton<HrmsH.Application.Billing.Documents.IBillingDocumentRenderer>(sp =>
            sp.GetRequiredService<HrmsH.Infrastructure.Documents.QuestPdfBillingDocumentRenderer>());
        services.AddSingleton<HrmsH.Application.Billing.CreditNotes.ICreditNoteRenderer>(sp =>
            sp.GetRequiredService<HrmsH.Infrastructure.Documents.QuestPdfBillingDocumentRenderer>());
        services.AddSingleton<HrmsH.Application.Diagnostics.Documents.ILabReportRenderer>(sp =>
            sp.GetRequiredService<HrmsH.Infrastructure.Documents.QuestPdfBillingDocumentRenderer>());

        return services;
    }
}

