using HrmsH.Application.Abstractions;
using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Common;
using HrmsH.Domain.Menus;
using HrmsH.Domain.Localization;
using HrmsH.Domain.Organization;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Pharmacy;
using HrmsH.Domain.Staff;
using HrmsH.Domain.Audit;
using HrmsH.Domain.Notifications;
using HrmsH.Domain.Diagnostics;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Infrastructure.Persistence;

public class HrmsDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, int>, IHrmsDbContext
{
    private readonly ICurrentUserService? _currentUser;
    private readonly IDateTime? _clock;

    public HrmsDbContext(DbContextOptions<HrmsDbContext> options) : base(options)
    {
    }

    public HrmsDbContext(
        DbContextOptions<HrmsDbContext> options,
        ICurrentUserService currentUser,
        IDateTime clock) : base(options)
    {
        _currentUser = currentUser;
        _clock = clock;
    }

    public DbSet<Hospital> Hospitals => Set<Hospital>();
    public DbSet<Facility> Facilities => Set<Facility>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<StaffMember> StaffMembers => Set<StaffMember>();
    public DbSet<StaffFacilityAssignment> StaffFacilityAssignments => Set<StaffFacilityAssignment>();
    public DbSet<DoctorProfile> DoctorProfiles => Set<DoctorProfile>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<Visit> Visits => Set<Visit>();
    public DbSet<VisitService> VisitServices => Set<VisitService>();
    public DbSet<Prescription> Prescriptions => Set<Prescription>();
    public DbSet<PrescriptionItem> PrescriptionItems => Set<PrescriptionItem>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<DiagnosticTest> DiagnosticTests => Set<DiagnosticTest>();
    public DbSet<LaboratoryOrder> LaboratoryOrders => Set<LaboratoryOrder>();
    public DbSet<LaboratoryOrderItem> LaboratoryOrderItems => Set<LaboratoryOrderItem>();
    public DbSet<LaboratorySample> LaboratorySamples => Set<LaboratorySample>();
    public DbSet<LaboratoryResult> LaboratoryResults => Set<LaboratoryResult>();

    public DbSet<ServiceItem> ServiceItems => Set<ServiceItem>();
    public DbSet<DepartmentService> DepartmentServices => Set<DepartmentService>();
    public DbSet<DoctorService> DoctorServices => Set<DoctorService>();
    public DbSet<DoctorRevenueRule> DoctorRevenueRules => Set<DoctorRevenueRule>();
    public DbSet<DoctorRevenueShare> DoctorRevenueShares => Set<DoctorRevenueShare>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceItem> InvoiceItems => Set<InvoiceItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PatientPortalInvitation> PatientPortalInvitations => Set<PatientPortalInvitation>();
    public DbSet<HrmsH.Domain.Clinical.MedicalCertificate> MedicalCertificates => Set<HrmsH.Domain.Clinical.MedicalCertificate>();
    public DbSet<HrmsH.Domain.Clinical.Referral> Referrals => Set<HrmsH.Domain.Clinical.Referral>();
    public DbSet<HrmsH.Domain.Clinical.PatientAllergy> PatientAllergies => Set<HrmsH.Domain.Clinical.PatientAllergy>();
    public DbSet<HrmsH.Domain.Patients.PatientDuplicateDismissal> PatientDuplicateDismissals => Set<HrmsH.Domain.Patients.PatientDuplicateDismissal>();
    public DbSet<HrmsH.Domain.Clinical.TriageAssessment> TriageAssessments => Set<HrmsH.Domain.Clinical.TriageAssessment>();
    public DbSet<CreditNote> CreditNotes => Set<CreditNote>();
    public DbSet<InvoiceDiscount> InvoiceDiscounts => Set<InvoiceDiscount>();
    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<DailyClosing> DailyClosings => Set<DailyClosing>();
    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();
    public DbSet<StockTransferLine> StockTransferLines => Set<StockTransferLine>();
    public DbSet<StockTransferPick> StockTransferPicks => Set<StockTransferPick>();
    public DbSet<StockWriteOff> StockWriteOffs => Set<StockWriteOff>();
    public DbSet<StockWriteOffLine> StockWriteOffLines => Set<StockWriteOffLine>();
    public DbSet<StaffShift> StaffShifts => Set<StaffShift>();
    public DbSet<StaffLeave> StaffLeaves => Set<StaffLeave>();
    public DbSet<AppointmentWaitlistEntry> AppointmentWaitlist => Set<AppointmentWaitlistEntry>();
    public DbSet<HrmsH.Domain.Assets.Room> Rooms => Set<HrmsH.Domain.Assets.Room>();
    public DbSet<HrmsH.Domain.Assets.Equipment> Equipment => Set<HrmsH.Domain.Assets.Equipment>();
    public DbSet<HrmsH.Domain.Assets.MaintenanceRecord> MaintenanceRecords => Set<HrmsH.Domain.Assets.MaintenanceRecord>();
    public DbSet<HrmsH.Domain.Messaging.NotificationTemplate> NotificationTemplates => Set<HrmsH.Domain.Messaging.NotificationTemplate>();
    public DbSet<HrmsH.Domain.Identity.UserSession> UserSessions => Set<HrmsH.Domain.Identity.UserSession>();
    public DbSet<HrmsH.Domain.Identity.LoginAttempt> LoginAttempts => Set<HrmsH.Domain.Identity.LoginAttempt>();
    public DbSet<HrmsH.Domain.Patients.PatientPhoto> PatientPhotos => Set<HrmsH.Domain.Patients.PatientPhoto>();
    public DbSet<FiscalReceipt> FiscalReceipts => Set<FiscalReceipt>();
    public DbSet<HrmsH.Domain.Patients.PortalThread> PortalThreads => Set<HrmsH.Domain.Patients.PortalThread>();
    public DbSet<HrmsH.Domain.Patients.PortalMessage> PortalMessages => Set<HrmsH.Domain.Patients.PortalMessage>();
    public DbSet<HrmsH.Domain.Patients.PortalFamilyLink> PortalFamilyLinks => Set<HrmsH.Domain.Patients.PortalFamilyLink>();
    public DbSet<CreditNoteLine> CreditNoteLines => Set<CreditNoteLine>();
    public DbSet<CashRegisterSession> CashRegisterSessions => Set<CashRegisterSession>();
    public DbSet<HrmsH.Domain.Queue.QueueTicket> QueueTickets => Set<HrmsH.Domain.Queue.QueueTicket>();
    public DbSet<HrmsH.Domain.Messaging.OutboundMessage> OutboundMessages => Set<HrmsH.Domain.Messaging.OutboundMessage>();
    public DbSet<HrmsH.Domain.Inpatient.Ward> Wards => Set<HrmsH.Domain.Inpatient.Ward>();
    public DbSet<HrmsH.Domain.Inpatient.Bed> Beds => Set<HrmsH.Domain.Inpatient.Bed>();
    public DbSet<HrmsH.Domain.Inpatient.Admission> Admissions => Set<HrmsH.Domain.Inpatient.Admission>();
    public DbSet<HrmsH.Domain.Inpatient.BedMovement> BedMovements => Set<HrmsH.Domain.Inpatient.BedMovement>();
    public DbSet<HrmsH.Domain.Clinical.VitalSigns> VitalSigns => Set<HrmsH.Domain.Clinical.VitalSigns>();
    public DbSet<HrmsH.Domain.Clinical.Icd10Code> Icd10Codes => Set<HrmsH.Domain.Clinical.Icd10Code>();
    public DbSet<HrmsH.Domain.Inpatient.MedicationOrder> MedicationOrders => Set<HrmsH.Domain.Inpatient.MedicationOrder>();
    public DbSet<HrmsH.Domain.Inpatient.MedicationAdministration> MedicationAdministrations => Set<HrmsH.Domain.Inpatient.MedicationAdministration>();
    public DbSet<HrmsH.Domain.Inpatient.NursingNote> NursingNotes => Set<HrmsH.Domain.Inpatient.NursingNote>();
    public DbSet<HrmsH.Domain.Inpatient.NursingTask> NursingTasks => Set<HrmsH.Domain.Inpatient.NursingTask>();
    public DbSet<HrmsH.Domain.Inpatient.NursingHandover> NursingHandovers => Set<HrmsH.Domain.Inpatient.NursingHandover>();
    public DbSet<HrmsH.Domain.Insurance.Insurer> Insurers => Set<HrmsH.Domain.Insurance.Insurer>();
    public DbSet<HrmsH.Domain.Insurance.InsurancePlan> InsurancePlans => Set<HrmsH.Domain.Insurance.InsurancePlan>();
    public DbSet<HrmsH.Domain.Insurance.PatientInsurance> PatientInsurances => Set<HrmsH.Domain.Insurance.PatientInsurance>();
    public DbSet<HrmsH.Domain.Insurance.InsuranceClaim> InsuranceClaims => Set<HrmsH.Domain.Insurance.InsuranceClaim>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<InstallmentPlan> InstallmentPlans => Set<InstallmentPlan>();
    public DbSet<InstallmentItem> InstallmentItems => Set<InstallmentItem>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockBatch> StockBatches => Set<StockBatch>();
    public DbSet<HrmsH.Domain.Identity.RolePermissionOverride> RolePermissionOverrides => Set<HrmsH.Domain.Identity.RolePermissionOverride>();
    public DbSet<LabCriticalAlert> LabCriticalAlerts => Set<LabCriticalAlert>();
    public DbSet<HrmsH.Domain.Clinical.ClinicalFavorite> ClinicalFavorites => Set<HrmsH.Domain.Clinical.ClinicalFavorite>();
    public DbSet<HrmsH.Domain.Clinical.ClinicalTemplate> ClinicalTemplates => Set<HrmsH.Domain.Clinical.ClinicalTemplate>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<PharmacyPurchaseInvoice> PharmacyPurchaseInvoices => Set<PharmacyPurchaseInvoice>();
    public DbSet<PharmacyPurchaseInvoiceItem> PharmacyPurchaseInvoiceItems => Set<PharmacyPurchaseInvoiceItem>();
    public DbSet<DoctorVisitSettings> DoctorVisitSettings => Set<DoctorVisitSettings>();
    public DbSet<DoctorWeeklyScheduleDay> DoctorWeeklyScheduleDays => Set<DoctorWeeklyScheduleDay>();
    public DbSet<Menu> Menus => Set<Menu>();
    public DbSet<RoleMenu> RoleMenus => Set<RoleMenu>();
    public DbSet<Language> Languages => Set<Language>();
    public DbSet<Translation> Translations => Set<Translation>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<UserNotificationRead> UserNotificationReads => Set<UserNotificationRead>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ApplyConfigurationsFromAssembly(typeof(HrmsDbContext).Assembly);

        // Entities with a hospital (tenant) filter get one combined filter below.
        var tenantScoped = new HashSet<Type>
        {
            typeof(Patient), typeof(Visit), typeof(Appointment), typeof(Invoice),
            typeof(LaboratoryOrder), typeof(Prescription), typeof(HrmsH.Domain.Queue.QueueTicket),
            typeof(HrmsH.Domain.Inpatient.Admission), typeof(HrmsH.Domain.Clinical.VitalSigns),
            typeof(HrmsH.Domain.Inpatient.MedicationOrder), typeof(HrmsH.Domain.Inpatient.MedicationAdministration),
            typeof(HrmsH.Domain.Inpatient.NursingNote), typeof(HrmsH.Domain.Inpatient.NursingTask), typeof(HrmsH.Domain.Inpatient.NursingHandover),
            typeof(HrmsH.Domain.Insurance.Insurer), typeof(HrmsH.Domain.Insurance.PatientInsurance),
            typeof(HrmsH.Domain.Insurance.InsuranceClaim),
            typeof(Supplier), typeof(PurchaseOrder), typeof(HrmsH.Domain.Pharmacy.StockBatch),
            typeof(HrmsH.Domain.Identity.RolePermissionOverride), typeof(LabCriticalAlert),
            typeof(HrmsH.Domain.Clinical.ClinicalFavorite), typeof(HrmsH.Domain.Clinical.ClinicalTemplate),
            typeof(InvoiceDiscount), typeof(ExpenseCategory), typeof(Expense), typeof(DailyClosing),
            typeof(StockTransfer), typeof(StockWriteOff), typeof(StaffShift), typeof(StaffLeave),
            typeof(HrmsH.Domain.Assets.Room), typeof(HrmsH.Domain.Assets.Equipment), typeof(HrmsH.Domain.Assets.MaintenanceRecord),
            typeof(HrmsH.Domain.Messaging.NotificationTemplate),
            typeof(AppointmentWaitlistEntry), typeof(FiscalReceipt), typeof(HrmsH.Domain.Patients.PortalThread), typeof(HrmsH.Domain.Patients.PortalFamilyLink)
        };

        foreach (var entityType in builder.Model.GetEntityTypes())
        {
            if (typeof(BaseEntity).IsAssignableFrom(entityType.ClrType) && !tenantScoped.Contains(entityType.ClrType))
            {
                var method = typeof(HrmsDbContext)
                    .GetMethod(nameof(SetSoftDeleteFilter), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                    .MakeGenericMethod(entityType.ClrType);

                method.Invoke(null, new object[] { builder });
            }
        }

        ConfigureHospitalScope(builder);
        ConfigurePatientPortal(builder);
        ConfigureClinicalDocuments(builder);
    }

    /// <summary>
    /// Hospital the current request is restricted to:
    /// null = no restriction (SuperAdmin, or no signed-in user such as startup seeding / migrations);
    /// -1   = a signed-in user without a hospital, who therefore sees no patient data.
    /// Evaluated per query, so one model serves every tenant.
    /// </summary>
    public int? HospitalScope =>
        _currentUser is null || _currentUser.UserId is null || _currentUser.IsSuperAdmin
            ? null
            : _currentUser.HospitalId ?? -1;

    /// <summary>Medical certificates and referral letters (hospital-scoped through the patient).</summary>
    private void ConfigureClinicalDocuments(ModelBuilder builder)
    {
        builder.Entity<HrmsH.Domain.Clinical.PatientAllergy>(a =>
        {
            a.Property(x => x.Substance).HasMaxLength(200).IsRequired();
            a.Property(x => x.Reaction).HasMaxLength(500);
            a.Property(x => x.Notes).HasMaxLength(1000);
            a.Property(x => x.RecordedByName).HasMaxLength(256);
            a.HasIndex(x => new { x.PatientId, x.IsActive });
            a.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            a.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == x.PatientId && p.HospitalId == HospitalScope)));
        });
        builder.Entity<Prescription>().Property(x => x.AllergyOverrideReason).HasMaxLength(500);

        builder.Entity<CreditNote>(n =>
        {
            n.Property(x => x.Number).HasMaxLength(30).IsRequired();
            n.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            n.Property(x => x.IssuedByName).HasMaxLength(256);
            n.Property(x => x.RefundMethod).HasMaxLength(50);
            n.Property(x => x.Amount).HasPrecision(18, 2);
            n.Property(x => x.RefundAmount).HasPrecision(18, 2);
            n.HasIndex(x => x.Number);
            n.HasIndex(x => x.InvoiceId);
            n.HasOne(x => x.Invoice).WithMany(i => i.CreditNotes).HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
            n.HasMany(x => x.Lines).WithOne(l => l.CreditNote).HasForeignKey(l => l.CreditNoteId).OnDelete(DeleteBehavior.Cascade);
            n.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == x.PatientId && p.HospitalId == HospitalScope)));
        });
        builder.Entity<CreditNoteLine>(l =>
        {
            l.Property(x => x.Description).HasMaxLength(300).IsRequired();
            l.Property(x => x.Quantity).HasPrecision(18, 3);
            l.Property(x => x.UnitPrice).HasPrecision(18, 2);
            l.Property(x => x.LineTotal).HasPrecision(18, 2);
            l.HasQueryFilter(x => !x.IsDeleted);
        });
        builder.Entity<Invoice>().Property(x => x.CreditedAmount).HasPrecision(18, 2);
        builder.Entity<Invoice>().Property(x => x.DiscountAmount).HasPrecision(18, 2);

        builder.Entity<InvoiceDiscount>(d =>
        {
            d.Property(x => x.Value).HasPrecision(18, 2);
            d.Property(x => x.Amount).HasPrecision(18, 2);
            d.Property(x => x.Percent).HasPrecision(9, 2);
            d.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            d.Property(x => x.RequestedByName).HasMaxLength(256);
            d.Property(x => x.DecidedByName).HasMaxLength(256);
            d.Property(x => x.DecisionNote).HasMaxLength(500);
            d.HasIndex(x => new { x.InvoiceId, x.Status });
            d.HasIndex(x => x.Status);
            d.HasOne(x => x.Invoice).WithMany(i => i.Discounts).HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
            d.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null ||
                Set<Invoice>().Any(i => i.Id == x.InvoiceId && Set<Patient>().Any(p => p.Id == i.PatientId && p.HospitalId == HospitalScope))));
        });

        builder.Entity<DailyClosing>(c =>
        {
            foreach (var p in new[] { nameof(DailyClosing.InvoicedTotal), nameof(DailyClosing.CollectedTotal), nameof(DailyClosing.CashCollected),
                         nameof(DailyClosing.RefundsTotal), nameof(DailyClosing.DiscountsTotal), nameof(DailyClosing.CreditNotesTotal),
                         nameof(DailyClosing.ExpensesTotal), nameof(DailyClosing.ExpensesPaidTotal), nameof(DailyClosing.CashDifference) })
                c.Property<decimal>(p).HasPrecision(18, 2);
            c.Property(x => x.ClosedByName).HasMaxLength(256);
            c.Property(x => x.Note).HasMaxLength(1000);
            c.HasIndex(x => new { x.HospitalId, x.FacilityId, x.BusinessDate });
            c.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });

        builder.Entity<ExpenseCategory>(c =>
        {
            c.Property(x => x.Name).HasMaxLength(150).IsRequired();
            c.Property(x => x.AccountCode).HasMaxLength(30);
            c.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });

        builder.Entity<Expense>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Description).HasMaxLength(500).IsRequired();
            e.Property(x => x.PayeeName).HasMaxLength(200);
            e.Property(x => x.DocumentNumber).HasMaxLength(100);
            e.Property(x => x.PaymentMethod).HasMaxLength(50);
            e.Property(x => x.PaymentReference).HasMaxLength(100);
            e.Property(x => x.RecordedByName).HasMaxLength(256);
            e.Property(x => x.Notes).HasMaxLength(1000);
            e.HasIndex(x => new { x.HospitalId, x.ExpenseDate });
            e.HasIndex(x => x.CashRegisterSessionId);
            e.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });

        builder.Entity<StockTransfer>(t =>
        {
            t.Property(x => x.Number).HasMaxLength(30).IsRequired();
            t.Property(x => x.RequestedByName).HasMaxLength(256);
            t.Property(x => x.ShippedByName).HasMaxLength(256);
            t.Property(x => x.ReceivedByName).HasMaxLength(256);
            t.Property(x => x.CancelledByName).HasMaxLength(256);
            t.Property(x => x.RequestNote).HasMaxLength(500);
            t.Property(x => x.ReceiveNote).HasMaxLength(500);
            t.Property(x => x.CancelReason).HasMaxLength(500);
            t.HasIndex(x => new { x.HospitalId, x.Status });
            t.HasMany(x => x.Lines).WithOne(l => l.StockTransfer).HasForeignKey(l => l.StockTransferId).OnDelete(DeleteBehavior.Cascade);
            t.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });
        builder.Entity<StockTransferLine>(l =>
        {
            l.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            l.HasMany(x => x.Picks).WithOne(p => p.Line).HasForeignKey(p => p.StockTransferLineId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<StockTransferPick>(p =>
        {
            p.Property(x => x.BatchNumber).HasMaxLength(100);
            p.Property(x => x.UnitCost).HasPrecision(18, 4);
        });
        builder.Entity<StockWriteOff>(w =>
        {
            w.Property(x => x.Number).HasMaxLength(30).IsRequired();
            w.Property(x => x.SupplierName).HasMaxLength(200);
            w.Property(x => x.SupplierReference).HasMaxLength(100);
            w.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            w.Property(x => x.PostedByName).HasMaxLength(256);
            w.Property(x => x.TotalValue).HasPrecision(18, 2);
            w.HasIndex(x => new { x.HospitalId, x.PostedAt });
            w.HasMany(x => x.Lines).WithOne(l => l.StockWriteOff).HasForeignKey(l => l.StockWriteOffId).OnDelete(DeleteBehavior.Cascade);
            w.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });
        builder.Entity<StockWriteOffLine>(l =>
        {
            l.Property(x => x.BatchNumber).HasMaxLength(100);
            l.Property(x => x.UnitCost).HasPrecision(18, 4);
            l.Property(x => x.Value).HasPrecision(18, 2);
            l.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<StaffShift>(s =>
        {
            s.Property(x => x.Note).HasMaxLength(300);
            s.HasIndex(x => new { x.HospitalId, x.StartsAt });
            s.HasIndex(x => new { x.StaffMemberId, x.StartsAt });
            s.HasOne(x => x.StaffMember).WithMany().HasForeignKey(x => x.StaffMemberId).OnDelete(DeleteBehavior.Restrict);
            s.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });
        builder.Entity<StaffLeave>(l =>
        {
            l.Property(x => x.Reason).HasMaxLength(500);
            l.Property(x => x.DecisionNote).HasMaxLength(500);
            l.Property(x => x.RequestedByName).HasMaxLength(256);
            l.Property(x => x.DecidedByName).HasMaxLength(256);
            l.HasIndex(x => new { x.HospitalId, x.FromDate });
            l.HasOne(x => x.StaffMember).WithMany().HasForeignKey(x => x.StaffMemberId).OnDelete(DeleteBehavior.Restrict);
            l.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });

        builder.Entity<HrmsH.Domain.Assets.Room>(r =>
        {
            r.Property(x => x.Name).HasMaxLength(150).IsRequired();
            r.Property(x => x.Code).HasMaxLength(30);
            r.Property(x => x.Floor).HasMaxLength(30);
            r.Property(x => x.StatusNote).HasMaxLength(300);
            r.Property(x => x.Note).HasMaxLength(500);
            r.HasIndex(x => new { x.HospitalId, x.FacilityId });
            r.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });
        builder.Entity<HrmsH.Domain.Assets.Equipment>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.InventoryNumber).HasMaxLength(50).IsRequired();
            e.Property(x => x.Category).HasMaxLength(100);
            e.Property(x => x.Manufacturer).HasMaxLength(150);
            e.Property(x => x.Model).HasMaxLength(150);
            e.Property(x => x.SerialNumber).HasMaxLength(100);
            e.Property(x => x.StatusNote).HasMaxLength(300);
            e.Property(x => x.Note).HasMaxLength(1000);
            e.HasIndex(x => new { x.HospitalId, x.InventoryNumber }).IsUnique().HasFilter("[IsDeleted] = 0");
            e.HasIndex(x => new { x.HospitalId, x.NextMaintenanceDue });
            e.HasOne(x => x.Room).WithMany().HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.MaintenanceRecords).WithOne(m => m.Equipment).HasForeignKey(m => m.EquipmentId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });
        builder.Entity<HrmsH.Domain.Assets.MaintenanceRecord>(m =>
        {
            m.Property(x => x.PerformedBy).HasMaxLength(200);
            m.Property(x => x.Description).HasMaxLength(2000).IsRequired();
            m.Property(x => x.Cost).HasPrecision(18, 2);
            m.Property(x => x.RecordedByName).HasMaxLength(256);
            m.HasIndex(x => new { x.EquipmentId, x.PerformedOn });
            m.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });

        builder.Entity<HrmsH.Domain.Messaging.NotificationTemplate>(n =>
        {
            n.Property(x => x.Subject).HasMaxLength(200);
            n.Property(x => x.Body).HasMaxLength(4000).IsRequired();
            n.HasIndex(x => new { x.HospitalId, x.Kind, x.Channel }).IsUnique().HasFilter("[IsDeleted] = 0");
            n.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });

        // Sessions and the login log are filtered by hospital in the handlers (unknown e-mails have no hospital).
        builder.Entity<HrmsH.Domain.Identity.UserSession>(u =>
        {
            u.Property(x => x.SessionKey).HasMaxLength(64).IsRequired();
            u.Property(x => x.IpAddress).HasMaxLength(64);
            u.Property(x => x.UserAgent).HasMaxLength(300);
            u.Property(x => x.RevokedBy).HasMaxLength(256);
            u.HasIndex(x => x.SessionKey).IsUnique();
            u.HasIndex(x => new { x.UserId, x.ExpiresAt });
        });
        builder.Entity<HrmsH.Domain.Identity.LoginAttempt>(l =>
        {
            l.Property(x => x.Email).HasMaxLength(256).IsRequired();
            l.Property(x => x.IpAddress).HasMaxLength(64);
            l.Property(x => x.UserAgent).HasMaxLength(300);
            l.HasIndex(x => new { x.HospitalId, x.At });
            l.HasIndex(x => new { x.UserId, x.At });
        });

        builder.Entity<HrmsH.Domain.Patients.PatientPhoto>(p =>
        {
            p.Property(x => x.ContentType).HasMaxLength(50).IsRequired();
            p.Property(x => x.Content).IsRequired();
            p.HasIndex(x => x.PatientId).IsUnique();
            p.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Cascade);
            p.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(pt => pt.Id == x.PatientId && pt.HospitalId == HospitalScope)));
        });

        builder.Entity<HrmsH.Domain.Patients.PortalThread>(t =>
        {
            t.Property(x => x.Subject).HasMaxLength(200).IsRequired();
            t.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            t.HasMany(x => x.Messages).WithOne(m => m.Thread).HasForeignKey(m => m.ThreadId).OnDelete(DeleteBehavior.Cascade);
            t.HasIndex(x => new { x.HospitalId, x.Status, x.LastMessageAt });
            t.HasIndex(x => new { x.PatientId, x.LastMessageAt });
            t.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });

        builder.Entity<HrmsH.Domain.Patients.PortalMessage>(m =>
        {
            m.Property(x => x.AuthorName).HasMaxLength(256).IsRequired();
            m.Property(x => x.Body).HasMaxLength(4000).IsRequired();
            m.HasIndex(x => new { x.ThreadId, x.SentAt });
        });

        builder.Entity<HrmsH.Domain.Patients.PortalFamilyLink>(l =>
        {
            l.Property(x => x.Relationship).HasMaxLength(50).IsRequired();
            l.HasOne<Patient>().WithMany().HasForeignKey(x => x.GuardianPatientId).OnDelete(DeleteBehavior.Restrict);
            l.HasOne<Patient>().WithMany().HasForeignKey(x => x.DependentPatientId).OnDelete(DeleteBehavior.Restrict);
            l.HasIndex(x => new { x.GuardianPatientId, x.DependentPatientId });
            l.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });

        builder.Entity<FiscalReceipt>(r =>
        {
            r.Property(x => x.FiscalNumber).HasMaxLength(50).IsRequired();
            r.Property(x => x.CorrectsNumber).HasMaxLength(50);
            r.Property(x => x.IssuedByName).HasMaxLength(256);
            r.Property(x => x.Amount).HasPrecision(18, 2);
            r.HasOne(x => x.Payment).WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            r.HasIndex(x => x.PaymentId).IsUnique().HasFilter("[IsDeleted] = 0");
            r.HasIndex(x => new { x.HospitalId, x.FiscalNumber }).IsUnique().HasFilter("[IsDeleted] = 0");
            r.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });

        builder.Entity<AppointmentWaitlistEntry>(w =>
        {
            w.ToTable("AppointmentWaitlist");
            w.Property(x => x.Notes).HasMaxLength(500);
            w.HasIndex(x => new { x.Status, x.DoctorId });
            w.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            w.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == x.PatientId && p.HospitalId == HospitalScope)));
        });

        builder.Entity<Visit>().HasIndex(x => x.AppointmentId);

        builder.Entity<HrmsH.Domain.Clinical.TriageAssessment>(t =>
        {
            t.Property(x => x.ChiefComplaint).HasMaxLength(500).IsRequired();
            t.Property(x => x.Signs).HasMaxLength(1000);
            t.Property(x => x.OverrideReason).HasMaxLength(500);
            t.Property(x => x.Notes).HasMaxLength(1000);
            t.Property(x => x.AssessedByName).HasMaxLength(256);
            t.HasIndex(x => new { x.PatientId, x.AssessedAt });
            t.HasIndex(x => x.QueueTicketId);
            t.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            t.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == x.PatientId && p.HospitalId == HospitalScope)));
        });

        builder.Entity<HrmsH.Domain.Clinical.ClinicalFavorite>(f =>
        {
            f.Property(x => x.Code).HasMaxLength(10);
            f.Property(x => x.Label).HasMaxLength(300).IsRequired();
            f.Property(x => x.Dosage).HasMaxLength(100);
            f.Property(x => x.Frequency).HasMaxLength(100);
            f.Property(x => x.Duration).HasMaxLength(100);
            f.Property(x => x.Instructions).HasMaxLength(500);
            f.HasIndex(x => new { x.UserId, x.Kind });
            f.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });

        builder.Entity<HrmsH.Domain.Clinical.ClinicalTemplate>(t =>
        {
            t.Property(x => x.Name).HasMaxLength(200).IsRequired();
            t.Property(x => x.ChiefComplaint).HasMaxLength(2000);
            t.Property(x => x.Notes).HasMaxLength(4000);
            t.Property(x => x.Diagnosis).HasMaxLength(2000);
            t.Property(x => x.DiagnosisCode).HasMaxLength(10);
            t.HasIndex(x => new { x.HospitalId, x.OwnerUserId });
            t.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });

        builder.Entity<HrmsH.Domain.Patients.PatientDuplicateDismissal>(d =>
        {
            d.Property(x => x.DismissedBy).HasMaxLength(256);
            d.HasIndex(x => new { x.PatientIdA, x.PatientIdB }).IsUnique();
            d.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });

        builder.Entity<HrmsH.Domain.Clinical.MedicalCertificate>(c =>
        {
            c.Property(x => x.Number).HasMaxLength(30).IsRequired();
            c.Property(x => x.VerificationCode).HasMaxLength(20).IsRequired();
            c.Property(x => x.DiagnosisCode).HasMaxLength(10);
            c.Property(x => x.Diagnosis).HasMaxLength(500);
            c.Property(x => x.Recommendation).HasMaxLength(1000);
            c.Property(x => x.CancelReason).HasMaxLength(500);
            c.HasIndex(x => x.VerificationCode).IsUnique();
            c.HasIndex(x => new { x.PatientId, x.IssuedAt });
            c.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            c.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == x.PatientId && p.HospitalId == HospitalScope)));
        });
        builder.Entity<HrmsH.Domain.Clinical.Referral>(r =>
        {
            r.Property(x => x.Number).HasMaxLength(30).IsRequired();
            r.Property(x => x.VerificationCode).HasMaxLength(20).IsRequired();
            r.Property(x => x.ToSpecialty).HasMaxLength(200).IsRequired();
            r.Property(x => x.ToInstitution).HasMaxLength(300);
            r.Property(x => x.ToDoctor).HasMaxLength(200);
            r.Property(x => x.Reason).HasMaxLength(2000).IsRequired();
            r.Property(x => x.ClinicalSummary).HasMaxLength(4000);
            r.Property(x => x.DiagnosisCode).HasMaxLength(10);
            r.Property(x => x.Diagnosis).HasMaxLength(500);
            r.Property(x => x.StatusNote).HasMaxLength(1000);
            r.HasIndex(x => x.VerificationCode).IsUnique();
            r.HasIndex(x => new { x.PatientId, x.IssuedAt });
            r.HasIndex(x => new { x.Status, x.IssuedAt });
            r.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            r.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == x.PatientId && p.HospitalId == HospitalScope)));
        });
    }

    /// <summary>Patient-portal accounts and invitations.</summary>
    private void ConfigurePatientPortal(ModelBuilder builder)
    {
        builder.Entity<ApplicationUser>(u =>
        {
            u.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            // One portal account per patient.
            u.HasIndex(x => x.PatientId).IsUnique().HasFilter("[PatientId] IS NOT NULL");
        });

        builder.Entity<PatientPortalInvitation>(i =>
        {
            i.Property(x => x.CodeHash).HasMaxLength(64).IsRequired();
            i.Property(x => x.CreatedByName).HasMaxLength(256);
            i.HasIndex(x => x.CodeHash);
            i.HasIndex(x => new { x.PatientId, x.ExpiresAt });
            i.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            i.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == x.PatientId && p.HospitalId == HospitalScope)));
        });
    }

    private void ConfigureHospitalScope(ModelBuilder builder)
    {
        builder.Entity<LabCriticalAlert>(a =>
        {
            a.Property(x => x.TestName).HasMaxLength(200).IsRequired();
            a.Property(x => x.Value).HasMaxLength(500).IsRequired();
            a.Property(x => x.Unit).HasMaxLength(50);
            a.Property(x => x.ReferenceRange).HasMaxLength(200);
            a.Property(x => x.AcknowledgedByName).HasMaxLength(256);
            a.Property(x => x.CommunicatedTo).HasMaxLength(200);
            a.Property(x => x.Note).HasMaxLength(500);
            a.HasIndex(x => new { x.DoctorId, x.AcknowledgedAt });
            a.HasIndex(x => new { x.AcknowledgedAt, x.RaisedAt });
            a.HasIndex(x => x.LaboratoryResultId);
            a.HasOne(x => x.LaboratoryResult).WithMany().HasForeignKey(x => x.LaboratoryResultId).OnDelete(DeleteBehavior.Restrict);
            a.HasOne<LaboratoryOrder>().WithMany().HasForeignKey(x => x.LaboratoryOrderId).OnDelete(DeleteBehavior.Restrict);
            a.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            a.HasOne<HrmsH.Domain.Staff.StaffMember>().WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
            a.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == x.PatientId && p.HospitalId == HospitalScope)));
        });

        builder.Entity<HrmsH.Domain.Identity.RolePermissionOverride>(p =>
        {
            p.Property(x => x.Role).HasMaxLength(50);
            p.Property(x => x.Permission).HasMaxLength(80);
            p.HasIndex(x => new { x.HospitalId, x.Role, x.Permission }).IsUnique();
            p.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null || x.HospitalId == HospitalScope));
        });

        // Stock belongs to a facility, so to that facility's hospital. Unassigned (legacy) batches stay visible.
        builder.Entity<HrmsH.Domain.Pharmacy.StockBatch>().HasQueryFilter(b =>
            !b.IsDeleted && (HospitalScope == null || b.FacilityId == null ||
                Set<Facility>().Any(f => f.Id == b.FacilityId && f.HospitalId == HospitalScope)));

        builder.Entity<Patient>().HasQueryFilter(p =>
            !p.IsDeleted && (HospitalScope == null || p.HospitalId == HospitalScope));

        builder.Entity<Visit>().HasQueryFilter(v =>
            !v.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == v.PatientId && p.HospitalId == HospitalScope)));

        builder.Entity<Appointment>().HasQueryFilter(a =>
            !a.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == a.PatientId && p.HospitalId == HospitalScope)));

        builder.Entity<Invoice>().HasQueryFilter(i =>
            !i.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == i.PatientId && p.HospitalId == HospitalScope)));

        // Payments carry no patient of their own: scope them through their invoice's patient. Without this,
        // payment totals on dashboards and in reports summed every hospital's money.
        builder.Entity<Payment>().HasQueryFilter(pay =>
            !pay.IsDeleted && (HospitalScope == null ||
                Set<Invoice>().Any(i => i.Id == pay.InvoiceId &&
                    Set<Patient>().Any(p => p.Id == i.PatientId && p.HospitalId == HospitalScope))));

        builder.Entity<LaboratoryOrder>().HasQueryFilter(o =>
            !o.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == o.PatientId && p.HospitalId == HospitalScope)));

        builder.Entity<HrmsH.Domain.Queue.QueueTicket>().HasQueryFilter(q =>
            !q.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == q.PatientId && p.HospitalId == HospitalScope)));

        builder.Entity<HrmsH.Domain.Inpatient.Admission>().HasQueryFilter(a =>
            !a.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == a.PatientId && p.HospitalId == HospitalScope)));

        builder.Entity<HrmsH.Domain.Clinical.VitalSigns>().HasQueryFilter(v =>
            !v.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == v.PatientId && p.HospitalId == HospitalScope)));

        // Inpatient care records follow their admission's patient.
        builder.Entity<HrmsH.Domain.Inpatient.MedicationOrder>().HasQueryFilter(m =>
            !m.IsDeleted && (HospitalScope == null ||
                Set<HrmsH.Domain.Inpatient.Admission>().Any(a => a.Id == m.AdmissionId &&
                    Set<Patient>().Any(p => p.Id == a.PatientId && p.HospitalId == HospitalScope))));

        builder.Entity<HrmsH.Domain.Inpatient.MedicationAdministration>().HasQueryFilter(x =>
            !x.IsDeleted && (HospitalScope == null ||
                Set<HrmsH.Domain.Inpatient.MedicationOrder>().Any(o => o.Id == x.MedicationOrderId &&
                    Set<HrmsH.Domain.Inpatient.Admission>().Any(a => a.Id == o.AdmissionId &&
                        Set<Patient>().Any(p => p.Id == a.PatientId && p.HospitalId == HospitalScope)))));

        builder.Entity<HrmsH.Domain.Inpatient.NursingNote>().HasQueryFilter(n =>
            !n.IsDeleted && (HospitalScope == null ||
                Set<HrmsH.Domain.Inpatient.Admission>().Any(a => a.Id == n.AdmissionId &&
                    Set<Patient>().Any(p => p.Id == a.PatientId && p.HospitalId == HospitalScope))));

        builder.Entity<HrmsH.Domain.Inpatient.NursingTask>(t =>
        {
            t.Property(x => x.Title).HasMaxLength(200).IsRequired();
            t.Property(x => x.Details).HasMaxLength(1000);
            t.Property(x => x.CompletedByName).HasMaxLength(256);
            t.Property(x => x.CompletionNote).HasMaxLength(500);
            t.Property(x => x.CreatedByName).HasMaxLength(256);
            t.HasIndex(x => new { x.AdmissionId, x.Status, x.DueAt });
            t.HasOne(x => x.Admission).WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
            t.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null ||
                Set<HrmsH.Domain.Inpatient.Admission>().Any(a => a.Id == x.AdmissionId &&
                    Set<Patient>().Any(p => p.Id == a.PatientId && p.HospitalId == HospitalScope))));
        });

        builder.Entity<HrmsH.Domain.Inpatient.NursingHandover>(h =>
        {
            h.Property(x => x.Situation).HasMaxLength(2000).IsRequired();
            h.Property(x => x.Background).HasMaxLength(4000);
            h.Property(x => x.Assessment).HasMaxLength(4000);
            h.Property(x => x.Recommendation).HasMaxLength(4000);
            h.Property(x => x.AuthorName).HasMaxLength(256);
            h.Property(x => x.AcknowledgedByName).HasMaxLength(256);
            h.HasIndex(x => new { x.AdmissionId, x.ShiftDate, x.Shift });
            h.HasOne(x => x.Admission).WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
            h.HasQueryFilter(x => !x.IsDeleted && (HospitalScope == null ||
                Set<HrmsH.Domain.Inpatient.Admission>().Any(a => a.Id == x.AdmissionId &&
                    Set<Patient>().Any(p => p.Id == a.PatientId && p.HospitalId == HospitalScope))));
        });

        // Insurers are shared (HospitalId null) or belong to one hospital; policies and claims follow the patient.
        builder.Entity<HrmsH.Domain.Insurance.Insurer>().HasQueryFilter(i =>
            !i.IsDeleted && (HospitalScope == null || i.HospitalId == null || i.HospitalId == HospitalScope));

        builder.Entity<HrmsH.Domain.Insurance.PatientInsurance>().HasQueryFilter(x =>
            !x.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == x.PatientId && p.HospitalId == HospitalScope)));

        builder.Entity<HrmsH.Domain.Insurance.InsuranceClaim>().HasQueryFilter(x =>
            !x.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == x.PatientId && p.HospitalId == HospitalScope)));

        // Suppliers: shared or per hospital. Purchase orders: by the hospital of their facility.
        builder.Entity<Supplier>().HasQueryFilter(s =>
            !s.IsDeleted && (HospitalScope == null || s.HospitalId == null || s.HospitalId == HospitalScope));

        builder.Entity<PurchaseOrder>().HasQueryFilter(o =>
            !o.IsDeleted && (HospitalScope == null ||
                Set<Facility>().Any(f => f.Id == o.FacilityId && f.HospitalId == HospitalScope)));

        builder.Entity<Prescription>().HasQueryFilter(r =>
            !r.IsDeleted && (HospitalScope == null ||
                Set<Patient>().Any(p => p.Id == r.PatientId && p.HospitalId == HospitalScope)));
    }

    private static void SetSoftDeleteFilter<TEntity>(ModelBuilder builder)
        where TEntity : BaseEntity
    {
        builder.Entity<TEntity>().HasQueryFilter(e => !e.IsDeleted);
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ApplyAuditInfo();

        // Added entities only get their database Id after saving, so their audit rows are
        // written in a second, small save once the keys are known.
        var added = ChangeTracker.Entries<BaseEntity>()
            .Where(e => e.State == EntityState.Added && e.Entity is not AuditLog)
            .Select(e => e.Entity)
            .ToList();

        AddAuditLogs(includeAdded: false);
        var result = await base.SaveChangesAsync(cancellationToken);

        if (added.Count > 0)
        {
            foreach (var log in added.Select(e => BuildAuditLog(e, "Created")))
            {
                AuditLogs.Add(log);
            }
            await base.SaveChangesAsync(cancellationToken);
        }

        return result;
    }

    private void ApplyAuditInfo()
    {
        var now = _clock?.UtcNow ?? DateTime.UtcNow;
        var userId = _currentUser?.UserId?.ToString();

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = now;
                entry.Entity.CreatedBy = userId;
            }

            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
                entry.Entity.UpdatedBy = userId;
            }
        }
    }

    private void AddAuditLogs(bool includeAdded)
    {
        // Collect audit entries first; do not add to context while iterating (causes "Collection was modified").
        var toAdd = new List<AuditLog>();

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.Entity is AuditLog)
            {
                continue;
            }

            string? action = entry.State switch
            {
                EntityState.Added when includeAdded => "Created",
                EntityState.Modified when entry.Entity.IsDeleted &&
                                          entry.Property(nameof(BaseEntity.IsDeleted)).IsModified => "Deleted",
                EntityState.Modified => "Updated",
                EntityState.Deleted => "Deleted",
                _ => null,
            };

            if (action is not null)
            {
                toAdd.Add(BuildAuditLog(entry.Entity, action));
            }
        }

        foreach (var log in toAdd)
        {
            AuditLogs.Add(log);
        }
    }

    private AuditLog BuildAuditLog(BaseEntity entity, string action)
    {
        var userId = _currentUser?.UserId;
        var entityType = entity.GetType().Name;

        int? patientId = entity switch
        {
            Patient p => p.Id,
            Visit v => v.PatientId,
            Invoice i => i.PatientId,
            _ => null,
        };

        return new AuditLog
        {
            EntityType = entityType,
            EntityId = entity.Id,
            Action = action,
            CreatedAt = _clock?.UtcNow ?? DateTime.UtcNow,
            CreatedBy = userId?.ToString(),
            UserIdInt = userId,
            UserName = _currentUser?.UserName,
            PatientId = patientId,
            Description = $"{entityType} {action.ToLowerInvariant()}.",
        };
    }
}

