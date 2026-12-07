using HrmsH.Domain.Appointments;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Menus;
using HrmsH.Domain.Localization;
using HrmsH.Domain.Organization;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Pharmacy;
using HrmsH.Domain.Staff;
using HrmsH.Domain.Audit;
using HrmsH.Domain.Notifications;
using HrmsH.Domain.Diagnostics;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Abstractions;

public interface IHrmsDbContext
{
    DbSet<Hospital> Hospitals { get; }
    DbSet<Facility> Facilities { get; }
    DbSet<Department> Departments { get; }

    DbSet<StaffMember> StaffMembers { get; }
    DbSet<StaffFacilityAssignment> StaffFacilityAssignments { get; }
    DbSet<DoctorProfile> DoctorProfiles { get; }

    DbSet<Patient> Patients { get; }
    DbSet<Visit> Visits { get; }
    DbSet<VisitService> VisitServices { get; }
    DbSet<Prescription> Prescriptions { get; }
    DbSet<PrescriptionItem> PrescriptionItems { get; }

    DbSet<Appointment> Appointments { get; }
    DbSet<DiagnosticTest> DiagnosticTests { get; }
    DbSet<LaboratoryOrder> LaboratoryOrders { get; }
    DbSet<LaboratoryOrderItem> LaboratoryOrderItems { get; }
    DbSet<LaboratorySample> LaboratorySamples { get; }
    DbSet<LaboratoryResult> LaboratoryResults { get; }

    DbSet<ServiceItem> ServiceItems { get; }
    DbSet<DepartmentService> DepartmentServices { get; }
    DbSet<DoctorService> DoctorServices { get; }
    DbSet<DoctorRevenueRule> DoctorRevenueRules { get; }
    DbSet<DoctorRevenueShare> DoctorRevenueShares { get; }

    DbSet<Invoice> Invoices { get; }
    DbSet<InvoiceItem> InvoiceItems { get; }
    DbSet<Payment> Payments { get; }
    DbSet<CreditNote> CreditNotes { get; }
    DbSet<InvoiceDiscount> InvoiceDiscounts { get; }
    DbSet<ExpenseCategory> ExpenseCategories { get; }
    DbSet<Expense> Expenses { get; }
    DbSet<DailyClosing> DailyClosings { get; }
    DbSet<StockTransfer> StockTransfers { get; }
    DbSet<StockTransferLine> StockTransferLines { get; }
    DbSet<StockTransferPick> StockTransferPicks { get; }
    DbSet<StockWriteOff> StockWriteOffs { get; }
    DbSet<StockWriteOffLine> StockWriteOffLines { get; }
    DbSet<StaffShift> StaffShifts { get; }
    DbSet<StaffLeave> StaffLeaves { get; }
    DbSet<HrmsH.Domain.Appointments.AppointmentWaitlistEntry> AppointmentWaitlist { get; }
    DbSet<HrmsH.Domain.Assets.Room> Rooms { get; }
    DbSet<HrmsH.Domain.Assets.Equipment> Equipment { get; }
    DbSet<HrmsH.Domain.Assets.MaintenanceRecord> MaintenanceRecords { get; }
    DbSet<HrmsH.Domain.Messaging.NotificationTemplate> NotificationTemplates { get; }
    DbSet<HrmsH.Domain.Identity.UserSession> UserSessions { get; }
    DbSet<HrmsH.Domain.Identity.LoginAttempt> LoginAttempts { get; }
    DbSet<HrmsH.Domain.Patients.PatientPhoto> PatientPhotos { get; }
    DbSet<HrmsH.Domain.Billing.FiscalReceipt> FiscalReceipts { get; }
    DbSet<HrmsH.Domain.Patients.PortalThread> PortalThreads { get; }
    DbSet<HrmsH.Domain.Patients.PortalMessage> PortalMessages { get; }
    DbSet<HrmsH.Domain.Patients.PortalFamilyLink> PortalFamilyLinks { get; }
    DbSet<CreditNoteLine> CreditNoteLines { get; }
    DbSet<HrmsH.Domain.Patients.PatientPortalInvitation> PatientPortalInvitations { get; }
    DbSet<HrmsH.Domain.Clinical.MedicalCertificate> MedicalCertificates { get; }
    DbSet<HrmsH.Domain.Clinical.Referral> Referrals { get; }
    DbSet<HrmsH.Domain.Clinical.PatientAllergy> PatientAllergies { get; }
    DbSet<HrmsH.Domain.Patients.PatientDuplicateDismissal> PatientDuplicateDismissals { get; }
    DbSet<HrmsH.Domain.Clinical.TriageAssessment> TriageAssessments { get; }
    DbSet<CashRegisterSession> CashRegisterSessions { get; }
    DbSet<HrmsH.Domain.Queue.QueueTicket> QueueTickets { get; }
    DbSet<HrmsH.Domain.Messaging.OutboundMessage> OutboundMessages { get; }
    DbSet<HrmsH.Domain.Diagnostics.LabCriticalAlert> LabCriticalAlerts { get; }
    DbSet<HrmsH.Domain.Clinical.ClinicalFavorite> ClinicalFavorites { get; }
    DbSet<HrmsH.Domain.Clinical.ClinicalTemplate> ClinicalTemplates { get; }
    DbSet<HrmsH.Domain.Inpatient.Ward> Wards { get; }
    DbSet<HrmsH.Domain.Inpatient.Bed> Beds { get; }
    DbSet<HrmsH.Domain.Inpatient.Admission> Admissions { get; }
    DbSet<HrmsH.Domain.Inpatient.BedMovement> BedMovements { get; }
    DbSet<HrmsH.Domain.Clinical.VitalSigns> VitalSigns { get; }
    DbSet<HrmsH.Domain.Clinical.Icd10Code> Icd10Codes { get; }
    DbSet<HrmsH.Domain.Inpatient.MedicationOrder> MedicationOrders { get; }
    DbSet<HrmsH.Domain.Inpatient.MedicationAdministration> MedicationAdministrations { get; }
    DbSet<HrmsH.Domain.Inpatient.NursingNote> NursingNotes { get; }
    DbSet<HrmsH.Domain.Inpatient.NursingTask> NursingTasks { get; }
    DbSet<HrmsH.Domain.Inpatient.NursingHandover> NursingHandovers { get; }
    DbSet<HrmsH.Domain.Insurance.Insurer> Insurers { get; }
    DbSet<HrmsH.Domain.Insurance.InsurancePlan> InsurancePlans { get; }
    DbSet<HrmsH.Domain.Insurance.PatientInsurance> PatientInsurances { get; }
    DbSet<HrmsH.Domain.Insurance.InsuranceClaim> InsuranceClaims { get; }
    DbSet<Supplier> Suppliers { get; }
    DbSet<PurchaseOrder> PurchaseOrders { get; }
    DbSet<PurchaseOrderLine> PurchaseOrderLines { get; }
    DbSet<InstallmentPlan> InstallmentPlans { get; }
    DbSet<InstallmentItem> InstallmentItems { get; }

    DbSet<Product> Products { get; }
    DbSet<StockBatch> StockBatches { get; }
    DbSet<HrmsH.Domain.Identity.RolePermissionOverride> RolePermissionOverrides { get; }
    DbSet<StockMovement> StockMovements { get; }
    DbSet<PharmacyPurchaseInvoice> PharmacyPurchaseInvoices { get; }
    DbSet<PharmacyPurchaseInvoiceItem> PharmacyPurchaseInvoiceItems { get; }

    DbSet<DoctorVisitSettings> DoctorVisitSettings { get; }
    DbSet<DoctorWeeklyScheduleDay> DoctorWeeklyScheduleDays { get; }

    DbSet<Menu> Menus { get; }
    DbSet<RoleMenu> RoleMenus { get; }

    DbSet<Language> Languages { get; }
    DbSet<Translation> Translations { get; }

    DbSet<AuditLog> AuditLogs { get; }
    DbSet<UserNotificationRead> UserNotificationReads { get; }

    Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

