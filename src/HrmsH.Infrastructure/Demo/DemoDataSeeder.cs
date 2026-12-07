using HrmsH.Domain.Appointments;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Clinical;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Identity;
using HrmsH.Domain.Inpatient;
using HrmsH.Domain.Insurance;
using HrmsH.Domain.Organization;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Pharmacy;
using HrmsH.Domain.Staff;
using HrmsH.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HrmsH.Infrastructure.Demo;

/// <summary>
/// Fills an empty database with realistic demo data for local testing and presentations:
/// departments, doctors and staff (with sign-in accounts), schedules, services, laboratory tests, medicines and
/// stock, ~60 patients with appointments, visits (ICD-10), vitals, lab results, prescriptions, invoices and payments,
/// insurance policies, wards with admissions and suppliers.
///
/// Run once:  dotnet run --project src/HrmsH.Api -- --seed-demo
/// It refuses to run when the hospital already has patients, and never against a database you did not point it at.
/// Staff accounts get the password from configuration "Seed:DemoPassword" (user-secrets); without it no accounts are created.
/// Data is generated from a fixed random seed, so every run produces the same people and numbers.
/// </summary>
public static class DemoDataSeeder
{
    private static readonly Random Rnd = new(2026);

    private static readonly string[] MaleNames = ["Arben", "Besnik", "Driton", "Fatmir", "Gëzim", "Ilir", "Kushtrim", "Liridon", "Mentor", "Naim", "Petrit", "Shkëlzen", "Valon", "Ylber", "Agon", "Blerim", "Dardan", "Erion", "Florent", "Arianit"];
    private static readonly string[] FemaleNames = ["Arta", "Besa", "Drita", "Elira", "Fjolla", "Gresa", "Hana", "Jehona", "Kaltrina", "Lindita", "Mimoza", "Njomza", "Qëndresa", "Rina", "Shpresa", "Teuta", "Vjosa", "Zana", "Albana", "Donika"];
    private static readonly string[] Surnames = ["Krasniqi", "Gashi", "Berisha", "Morina", "Hoxha", "Shala", "Kelmendi", "Bytyqi", "Rexhepi", "Hasani", "Ahmeti", "Kryeziu", "Zeqiri", "Mustafa", "Sylejmani", "Halili", "Thaçi", "Rama", "Osmani", "Musliu"];
    private static readonly string[] Cities = ["Prishtinë", "Prizren", "Pejë", "Gjakovë", "Ferizaj", "Gjilan", "Mitrovicë", "Podujevë"];

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<HrmsDbContext>();
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DemoData");
        var config = sp.GetRequiredService<IConfiguration>();
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();

        var hospital = await db.Hospitals.OrderBy(h => h.Id).FirstAsync();
        if (await db.Patients.AnyAsync(p => p.HospitalId == hospital.Id))
        {
            log.LogWarning("Demo data skipped: hospital '{Name}' already has patients.", hospital.Name);
            return;
        }

        var tz = ResolveZone(config["App:TimeZone"]);
        var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz);
        var today = nowLocal.Date;
        DateTime Utc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), tz);

        await using var tx = await db.Database.BeginTransactionAsync();

        // ── hospital, facility, departments ──
        if (hospital.Name == "Default Hospital")
        {
            hospital.Name = "Spitali Demo \"Shëndeti\"";
            hospital.LegalName = "Shëndeti Demo SH.P.K.";
            hospital.City = "Prishtinë";
            hospital.Address = string.IsNullOrWhiteSpace(hospital.Address) || hospital.Address == "Main" ? "Rr. Nënë Tereza 12, 10000 Prishtinë" : hospital.Address;
            hospital.Phone ??= "+383 38 500 600";
            hospital.Email ??= "info@shendeti-demo.example";
            hospital.BusinessNumber ??= "811234567";
            hospital.TaxNumber ??= "601234567";
            hospital.BankName ??= "Banka Demo";
            hospital.BankAccount ??= "1501 0000 1234 5678";
            hospital.DocumentFooter ??= "Faleminderit që na besuat shëndetin tuaj.";
        }
        var facility = await db.Facilities.OrderBy(f => f.Id).FirstOrDefaultAsync(f => f.HospitalId == hospital.Id);
        if (facility is null)
        {
            facility = new Facility { HospitalId = hospital.Id, Name = "Qendra Kryesore" };
            db.Facilities.Add(facility);
        }
        else if (facility.Name == "Default Hospital")
        {
            facility.Name = "Qendra Kryesore";
        }
        await db.SaveChangesAsync();

        Department Dep(string name, string code) => new() { Name = name, Code = code, FacilityId = facility.Id };
        var internalMed = Dep("Mjekësi e brendshme", "GENERAL");
        var pediatrics = Dep("Pediatri", "PEDIATRICS");
        var gynecology = Dep("Gjinekologji", "GYNECOLOGY");
        var dentistry = Dep("Stomatologji", "DENTISTRY");
        var cardiology = Dep("Kardiologji", "CARDIOLOGY");
        db.Departments.AddRange(internalMed, pediatrics, gynecology, dentistry, cardiology);
        await db.SaveChangesAsync();

        // ── staff ──
        var demoPassword = config["Seed:DemoPassword"];
        var staffSpecs = new (string Name, StaffType Type, Department? Dep, string? Specialty, string Login, string Role)[]
        {
            ("Dr. Arben Krasniqi", StaffType.Doctor, internalMed, "Mjekësi e brendshme", "dr.arben", SystemRoles.Doctor),
            ("Dr. Blerta Hoxha", StaffType.Doctor, pediatrics, "Pediatri", "dr.blerta", SystemRoles.Doctor),
            ("Dr. Drita Morina", StaffType.Doctor, gynecology, "Gjinekologji dhe obstetrikë", "dr.drita", SystemRoles.Doctor),
            ("Dr. Faton Berisha", StaffType.Doctor, cardiology, "Kardiologji", "dr.faton", SystemRoles.Doctor),
            ("Dr. Liridona Shala", StaffType.Doctor, dentistry, "Stomatologji", "dr.liridona", SystemRoles.Doctor),
            ("Dr. Mentor Gashi", StaffType.Doctor, internalMed, "Mjek familjeje", "dr.mentor", SystemRoles.Doctor),
            ("Teuta Rexhepi", StaffType.Nurse, internalMed, null, "infermiere.teuta", SystemRoles.Nurse),
            ("Valon Hasani", StaffType.Nurse, pediatrics, null, "infermier.valon", SystemRoles.Nurse),
            ("Fjolla Ahmeti", StaffType.Reception, null, null, "recepsioni", SystemRoles.Reception),
            ("Ilir Kryeziu", StaffType.Pharmacist, null, null, "farmacia", SystemRoles.Pharmacist),
            ("Gresa Zeqiri", StaffType.Other, null, null, "laboratori", SystemRoles.Laboratory),
            ("Naim Mustafa", StaffType.Finance, null, null, "financa", SystemRoles.Finance),
        };
        var staff = new List<StaffMember>();
        var accounts = 0;
        foreach (var s in staffSpecs)
        {
            var email = $"{s.Login}@demo.hrmsh";
            int? userId = null;
            if (!string.IsNullOrWhiteSpace(demoPassword))
            {
                var user = await users.FindByEmailAsync(email);
                if (user is null)
                {
                    user = new ApplicationUser { UserName = email, Email = email, HospitalId = hospital.Id, EmailConfirmed = true };
                    var created = await users.CreateAsync(user, demoPassword);
                    if (!created.Succeeded)
                        throw new InvalidOperationException("Seed:DemoPassword is rejected by the password policy: " + string.Join(" ", created.Errors.Select(e => e.Description)));
                    await users.AddToRoleAsync(user, s.Role);
                    accounts++;
                }
                userId = user.Id;
            }
            var m = new StaffMember { FullName = s.Name, StaffType = s.Type, DepartmentId = s.Dep?.Id, Email = email, Phone = Phone(), UserId = userId, IsActive = true };
            m.FacilityAssignments.Add(new StaffFacilityAssignment { FacilityId = facility.Id });
            staff.Add(m);
        }
        db.StaffMembers.AddRange(staff);
        await db.SaveChangesAsync();

        var doctors = staff.Where(s => s.StaffType == StaffType.Doctor).ToList();
        var nurse = staff.First(s => s.StaffType == StaffType.Nurse);
        var labTech = staff.First(s => s.StaffType == StaffType.Other);
        foreach (var (d, spec) in doctors.Zip(staffSpecs.Where(x => x.Type == StaffType.Doctor)))
        {
            db.DoctorProfiles.Add(new DoctorProfile { StaffMemberId = d.Id, Specialty = spec.Specialty, LicenseNumber = "LIC-" + (1000 + d.Id) });
            db.DoctorVisitSettings.Add(new DoctorVisitSettings { StaffMemberId = d.Id, MinVisitDurationMinutes = 30 });
            for (var dow = 1; dow <= 5; dow++)   // Monday–Friday
                db.DoctorWeeklyScheduleDays.Add(new DoctorWeeklyScheduleDay
                {
                    StaffMemberId = d.Id, DayOfWeek = dow,
                    StartTime = TimeSpan.FromHours(dow == 3 ? 12 : 8), EndTime = TimeSpan.FromHours(dow == 3 ? 19 : 15)
                });
        }

        // ── catalogue: services, lab tests, medicines ──
        var catalog = new[]
        {
            Svc("KONS", "Konsultë specialistike", 25), Svc("KONTR", "Kontroll i përsëritur", 15), Svc("EKG", "Elektrokardiogram (EKG)", 20),
            Svc("ECHO", "Ekokardiografi", 45), Svc("USG", "Ultrazë abdominale", 35), Svc("INJ", "Aplikim injeksioni", 5),
            Svc("INF", "Infuzion", 15), Svc("PED-KONS", "Konsultë pediatrike", 20), Svc("GIN-KONS", "Konsultë gjinekologjike", 30),
            Svc("DENT-PAST", "Pastrim i dhëmbëve", 30), Svc("DENT-MBUSH", "Mbushje dhëmbi", 40), Svc("PAP", "Test PAP", 25),
        };
        db.ServiceItems.AddRange(catalog);
        var tests = new (string Code, string Name, decimal Price, string Unit, string Range, decimal Low, decimal High)[]
        {
            ("HB", "Hemoglobina", 3, "g/L", "120-160", 95, 175), ("WBC", "Leukocitet", 3, "10^9/L", "4-10", 3, 14),
            ("GLU", "Glukoza", 2, "mmol/L", "3.9-5.5", 3.5m, 11), ("CHOL", "Kolesteroli total", 3, "mmol/L", "<5.2", 3.5m, 7.5m),
            ("CRE", "Kreatinina", 3, "µmol/L", "53-115", 45, 160), ("ALT", "ALT", 3, "U/L", "<41", 10, 95),
            ("CRP", "Proteina C-reaktive", 6, "mg/L", "<5", 0.5m, 60), ("TSH", "TSH", 8, "mIU/L", "0.4-4.0", 0.1m, 9),
            ("HBA1C", "Hemoglobina e glikuar (HbA1c)", 10, "%", "<5.7", 4.8m, 10), ("UREA", "Urea", 2, "mmol/L", "2.5-7.5", 2, 12),
        };
        var labTests = tests.Select(t => new DiagnosticTest { Code = t.Code, Name = t.Name, Price = t.Price, Type = DiagnosticType.Lab, IsActive = true }).ToList();
        db.DiagnosticTests.AddRange(labTests);
        var meds = new (string Code, string Name, decimal Price, decimal Cost, int Reorder, int Stock, int ExpiryMonths)[]
        {
            ("PAR500", "Paracetamol 500mg", 1.5m, 0.8m, 50, 220, 18), ("IBU400", "Ibuprofen 400mg", 2.2m, 1.1m, 40, 150, 14),
            ("AMOX500", "Amoxicillin 500mg", 4.5m, 2.4m, 30, 24, 10), ("AZI500", "Azithromycin 500mg", 6.9m, 3.8m, 20, 45, 12),
            ("MET850", "Metformin 850mg", 3.2m, 1.6m, 40, 35, 20), ("AML5", "Amlodipine 5mg", 2.8m, 1.3m, 30, 90, 16),
            ("ENA10", "Enalapril 10mg", 2.5m, 1.2m, 30, 80, 2), ("OME20", "Omeprazole 20mg", 3.5m, 1.7m, 30, 120, 15),
            ("SALB", "Salbutamol inhalator", 5.9m, 3.2m, 10, 6, 11), ("CET10", "Cetirizine 10mg", 2.1m, 0.9m, 20, 60, 24),
            ("DIC75", "Diclofenac 75mg/3ml amp.", 0.9m, 0.4m, 50, 140, 9), ("NACL", "NaCl 0.9% 500ml", 1.8m, 0.9m, 40, 75, 30),
        };
        var products = meds.Select(m => new Product { Code = m.Code, Name = m.Name, DefaultSalePrice = m.Price, ReorderLevel = m.Reorder, IsActive = true, Unit = "copë" }).ToList();
        db.Products.AddRange(products);
        db.Suppliers.AddRange(
            new Supplier { HospitalId = hospital.Id, Name = "Medifarm SH.P.K.", Code = "MF", ContactPerson = "Agron Kelmendi", Phone = "+383 44 111 222", Email = "porosi@medifarm.example", Address = "Zona Industriale, Prishtinë", LeadTimeDays = 3, IsActive = true },
            new Supplier { HospitalId = hospital.Id, Name = "Pharmaline", Code = "PL", ContactPerson = "Shpresa Thaçi", Phone = "+383 45 333 444", Email = "sales@pharmaline.example", LeadTimeDays = 5, IsActive = true });
        await db.SaveChangesAsync();

        foreach (var (p, m) in products.Zip(meds))
        {
            db.StockBatches.Add(new StockBatch { FacilityId = facility.Id, ProductId = p.Id, BatchNumber = $"{m.Code}-{today:yy}A", QuantityOnHand = m.Stock, UnitCost = m.Cost, ExpiryDate = today.AddMonths(m.ExpiryMonths) });
            if (m.ExpiryMonths > 6)   // an older batch close to expiry for some medicines
                db.StockBatches.Add(new StockBatch { FacilityId = facility.Id, ProductId = p.Id, BatchNumber = $"{m.Code}-{today.AddYears(-1):yy}B", QuantityOnHand = Rnd.Next(5, 25), UnitCost = m.Cost * 0.95m, ExpiryDate = today.AddDays(Rnd.Next(-20, 80)) });
        }

        var deptServices = new Dictionary<Department, ServiceItem[]>
        {
            [internalMed] = [catalog[0], catalog[1], catalog[4], catalog[5], catalog[6]],
            [pediatrics] = [catalog[7], catalog[1], catalog[5]],
            [gynecology] = [catalog[8], catalog[4], catalog[11]],
            [dentistry] = [catalog[9], catalog[10]],
            [cardiology] = [catalog[0], catalog[2], catalog[3], catalog[1]],
        };
        foreach (var (dep, list) in deptServices)
            foreach (var s in list) db.DepartmentServices.Add(new DepartmentService { DepartmentId = dep.Id, ServiceItemId = s.Id });

        // ── insurance ──
        var insurer1 = new Insurer { HospitalId = hospital.Id, Name = "Siguria Shëndetësore SH.A.", Code = "SSH", Phone = "+383 38 222 333", PaymentTermsDays = 30, IsActive = true };
        var insurer2 = new Insurer { HospitalId = hospital.Id, Name = "Prisma Insurance", Code = "PRI", PaymentTermsDays = 45, IsActive = true };
        var plan1 = new InsurancePlan { Insurer = insurer1, Name = "Standard", ServicesCoveragePercent = 70, LaboratoryCoveragePercent = 80, PharmacyCoveragePercent = 50, CopayPerInvoice = 5, AnnualLimit = 2000, IsActive = true };
        var plan2 = new InsurancePlan { Insurer = insurer2, Name = "Premium", ServicesCoveragePercent = 90, LaboratoryCoveragePercent = 100, PharmacyCoveragePercent = 70, CopayPerInvoice = 0, AnnualLimit = 5000, IsActive = true };
        db.AddRange(insurer1, insurer2, plan1, plan2);

        // ── patients ──
        var patients = new List<Patient>();
        for (var i = 1; i <= 60; i++)
        {
            var female = i % 2 == 0;
            var age = i <= 10 ? Rnd.Next(1, 15) : Rnd.Next(18, 86);
            var p = new Patient
            {
                HospitalId = hospital.Id,
                MedicalRecordNumber = $"P-{today:yy}{i:D4}",
                FullName = $"{Pick(female ? FemaleNames : MaleNames)} {Pick(Surnames)}",
                Gender = female ? Gender.Female : Gender.Male,
                DateOfBirth = today.AddYears(-age).AddDays(-Rnd.Next(0, 365)),
                Phone = Phone(),
                Address = $"Rr. {Pick(Surnames)} {Rnd.Next(1, 120)}, {Pick(Cities)}",
                BloodGroup = Pick(["A+", "A-", "B+", "O+", "O-", "AB+"]),
                Allergies = Rnd.Next(7) == 0 ? Pick(["Penicilinë", "Aspirinë", "Polen", "Lateks"]) : null,
                ChronicConditions = age > 50 && Rnd.Next(3) == 0 ? Pick(["Hipertension", "Diabet tip 2", "Astmë", "Hipotiroidizëm"]) : null,
                ParentGuardianName = age < 15 ? $"{Pick(MaleNames)} {Pick(Surnames)}" : null,
            };
            p.Email = Rnd.Next(3) == 0 ? $"{p.FullName.Split(' ')[0].ToLowerInvariant()}.{i}@mail.example" : null;
            patients.Add(p);
        }
        db.Patients.AddRange(patients);
        await db.SaveChangesAsync();
        // Structured allergies (the free-text field stays for older records).
        foreach (var p in patients.Where(p => p.Allergies is not null))
            db.PatientAllergies.Add(p.Allergies switch
            {
                "Penicilinë" => new PatientAllergy { PatientId = p.Id, Substance = "Penicilinë", Category = AllergyCategory.Medication, Severity = AllergySeverity.LifeThreatening, Reaction = "Anafilaksi", RecordedAt = DateTime.UtcNow, RecordedByName = "demo" },
                "Aspirinë" => new PatientAllergy { PatientId = p.Id, Substance = "Aspirinë", Category = AllergyCategory.Medication, Severity = AllergySeverity.Moderate, Reaction = "Urtikarie", RecordedAt = DateTime.UtcNow, RecordedByName = "demo" },
                "Polen" => new PatientAllergy { PatientId = p.Id, Substance = "Polen", Category = AllergyCategory.Environmental, Severity = AllergySeverity.Mild, Reaction = "Rinit alergjik", RecordedAt = DateTime.UtcNow, RecordedByName = "demo" },
                _ => new PatientAllergy { PatientId = p.Id, Substance = p.Allergies!, Category = AllergyCategory.Other, Severity = AllergySeverity.Moderate, RecordedAt = DateTime.UtcNow, RecordedByName = "demo" },
            });
        foreach (var p in patients.Where((_, i) => i % 5 == 0))
            db.PatientInsurances.Add(new PatientInsurance
            {
                PatientId = p.Id, InsurancePlanId = (p.Id % 2 == 0 ? plan1 : plan2).Id, PolicyNumber = $"POL-{p.Id:D6}",
                HolderName = p.FullName, ValidFrom = today.AddYears(-1), ValidTo = today.AddYears(1), IsPrimary = true, IsActive = true
            });

        // ── appointments, visits, vitals, lab, prescriptions, invoices (last 60 days) and upcoming bookings ──
        var icd = await db.Icd10Codes.AsNoTracking().Select(c => c.Code).ToListAsync();
        string Code(params string[] preferred) => preferred.FirstOrDefault(icd.Contains) ?? (icd.Count > 0 ? Pick(icd.ToArray()) : "");
        var byDepartment = new Dictionary<int, string[]>
        {
            [internalMed.Id] = ["J06.9", "J20.9", "I10", "E11.9", "K29.7", "M54.5", "R51", "J02.9"],
            [pediatrics.Id] = ["J06.9", "J02.9", "A09", "H66.9", "J20.9", "B34.9"],
            [gynecology.Id] = ["N76.0", "N39.0", "O26.9", "N92.0", "Z34.9"],
            [dentistry.Id] = ["K02.9", "K05.1", "K04.0"],
            [cardiology.Id] = ["I10", "I25.1", "I48", "R07.4", "I50.9"],
        };
        var titles = await db.Icd10Codes.AsNoTracking().ToDictionaryAsync(c => c.Code, c => c.LocalTitle ?? c.Title);

        var paymentMethods = new[] { "Cash", "Cash", "Cash", "Card", "Card", "Bank Transfer" };
        var visits = 0; var invoices = 0; var labOrders = 0; var rxCount = 0;
        var prescriptionDates = new List<(Prescription Rx, DateTime At)>();
        var labDates = new List<(LaboratoryOrder Order, DateTime At)>();
        var invoiceNo = 0;

        for (var dayOffset = -60; dayOffset <= 14; dayOffset++)
        {
            var day = today.AddDays(dayOffset);
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            foreach (var doctor in doctors)
            {
                var start = day.AddHours(day.DayOfWeek == DayOfWeek.Wednesday ? 12 : 8);
                var perDay = dayOffset <= 0 ? Rnd.Next(2, 6) : Rnd.Next(0, 4);
                for (var n = 0; n < perDay; n++)
                {
                    var slot = start.AddMinutes(30 * Rnd.Next(n * 2, n * 2 + 2));
                    var patient = doctor.DepartmentId == pediatrics.Id
                        ? patients[Rnd.Next(0, 10)]
                        : doctor.DepartmentId == gynecology.Id ? patients.Where(p => p.Gender == Gender.Female && p.Id > patients[9].Id).ElementAt(Rnd.Next(25)) : patients[Rnd.Next(10, 60)];
                    var past = slot < nowLocal;
                    var status = !past ? (Rnd.Next(3) == 0 ? AppointmentStatus.Pending : AppointmentStatus.Confirmed)
                        : Rnd.Next(100) switch { < 80 => AppointmentStatus.Completed, < 90 => AppointmentStatus.Cancelled, _ => AppointmentStatus.NoShow };
                    db.Appointments.Add(new Appointment
                    {
                        FacilityId = facility.Id, PatientId = patient.Id, DoctorId = doctor.Id, DepartmentId = doctor.DepartmentId,
                        ScheduledStart = slot, ScheduledEnd = slot.AddMinutes(30), Status = status,
                        Reason = Pick(["Kontroll", "Dhimbje", "Temperaturë", "Kontroll periodik", "Rezultatet e analizave", "Kollë"])
                    });
                    if (status != AppointmentStatus.Completed) continue;

                    // Visit with a diagnosis, services and (sometimes) lab work, a prescription and an invoice.
                    var dx = Code(byDepartment[doctor.DepartmentId!.Value][Rnd.Next(byDepartment[doctor.DepartmentId!.Value].Length)]);
                    var visit = new Visit
                    {
                        Status = VisitStatus.Completed,
                        FacilityId = facility.Id, PatientId = patient.Id, DoctorId = doctor.Id, VisitDate = Utc(slot),
                        ChiefComplaint = Pick(["Kollë dhe temperaturë", "Dhimbje koke", "Dhimbje barku", "Lodhje", "Kontroll i tensionit", "Dhimbje në gjoks"]),
                        Notes = "Ekzaminim fizik pa veçori të tjera.",
                        Diagnosis = titles.GetValueOrDefault(dx, dx), DiagnosisCode = dx,
                        VisitFormTemplate = doctor.DepartmentId == pediatrics.Id ? "PEDIATRICS" : doctor.DepartmentId == gynecology.Id ? "GYNECOLOGY" : doctor.DepartmentId == dentistry.Id ? "DENTISTRY" : "GENERAL",
                    };
                    var dsvc = deptServices.First(x => x.Key.Id == doctor.DepartmentId).Value;
                    var chosen = new[] { dsvc[0] }.Concat(dsvc.Skip(1).Where(_ => Rnd.Next(4) == 0)).ToList();
                    foreach (var s in chosen) visit.VisitServices.Add(new VisitService { ServiceItemId = s.Id, Quantity = 1, UnitPrice = s.Price, IsBilled = true });
                    db.Visits.Add(visit);
                    await db.SaveChangesAsync();   // the visit id is needed below
                    visits++;

                    db.VitalSigns.Add(new VitalSigns
                    {
                        PatientId = patient.Id, VisitId = visit.Id, RecordedAt = Utc(slot.AddMinutes(-5)), RecordedByName = nurse.FullName,
                        Temperature = Math.Round(36.2m + (decimal)Rnd.NextDouble() * 2.2m, 1), SystolicBp = Rnd.Next(105, 165), DiastolicBp = Rnd.Next(65, 100),
                        HeartRate = Rnd.Next(60, 110), RespiratoryRate = Rnd.Next(12, 22), Consciousness = Consciousness.Alert,
                        WeightKg = patient.DateOfBirth > today.AddYears(-15) ? Rnd.Next(10, 50) : Rnd.Next(52, 105)
                    });

                    var invoice = new Invoice
                    {
                        InvoiceNumber = $"INV-{++invoiceNo:D6}", FacilityId = facility.Id, PatientId = patient.Id, InvoiceDate = Utc(slot.AddMinutes(25)), Status = InvoiceStatus.Unpaid
                    };
                    foreach (var s in chosen)
                        invoice.Items.Add(new InvoiceItem { ServiceItemId = s.Id, Description = s.Name, UnitPrice = s.Price, Quantity = 1, LineTotal = s.Price });

                    if (Rnd.Next(10) < 3 && doctor.DepartmentId != dentistry.Id)
                    {
                        var order = new LaboratoryOrder
                        {
                            FacilityId = facility.Id, PatientId = patient.Id, VisitId = visit.Id, ReferringDoctorId = doctor.Id, OrderedAt = Utc(slot.AddMinutes(20)),
                            Priority = LabPriority.Normal, ClinicalIndication = visit.Diagnosis, IsPaid = true, PaidAt = Utc(slot.AddMinutes(30)), PaymentMethod = "Cash"
                        };
                        var picked = labTests.OrderBy(_ => Rnd.Next()).Take(Rnd.Next(2, 5)).ToList();
                        var sample = new LaboratorySample { SampleType = "Gjak", CollectedAt = Utc(slot.AddMinutes(40)), CollectedById = nurse.Id, SampleBarcode = $"S{today:yyMMdd}{labOrders + 1:D4}-{Rnd.Next(100, 999)}" };
                        order.Samples.Add(sample);
                        var finished = slot.AddHours(3) < nowLocal;
                        foreach (var t in picked)
                        {
                            var spec = tests.First(x => x.Code == t.Code);
                            var item = new LaboratoryOrderItem { DiagnosticTest = t, Price = t.Price, IsBilled = true, BilledAt = invoice.InvoiceDate };
                            if (finished)
                            {
                                var value = Math.Round(spec.Low + (decimal)Rnd.NextDouble() * (spec.High - spec.Low), spec.High > 20 ? 0 : 1);
                                item.Results.Add(new LaboratoryResult
                                {
                                    LaboratorySample = sample, Value = value.ToString(System.Globalization.CultureInfo.InvariantCulture), Unit = spec.Unit, ReferenceRange = spec.Range,
                                    Flag = Flag(value, spec.Range), EnteredById = labTech.Id, EnteredAt = Utc(slot.AddHours(2))
                                });
                            }
                            order.Items.Add(item);
                            invoice.Items.Add(new InvoiceItem { LaboratoryOrderItem = item, Description = t.Name, UnitPrice = t.Price, Quantity = 1, LineTotal = t.Price });
                        }
                        order.TotalAmount = order.Items.Sum(x => x.Price);
                        order.Status = finished ? (Rnd.Next(5) == 0 ? LaboratoryOrderStatus.Validated : LaboratoryOrderStatus.Delivered) : LaboratoryOrderStatus.InProcess;
                        if (finished)
                        {
                            order.ValidatedById = labTech.Id;
                            order.ValidatedAt = Utc(slot.AddHours(3));
                            if (order.Status == LaboratoryOrderStatus.Delivered) order.DeliveredAt = Utc(slot.AddHours(5));
                        }
                        db.LaboratoryOrders.Add(order);
                        labDates.Add((order, Utc(slot.AddMinutes(20))));
                        labOrders++;
                    }

                    if (Rnd.Next(2) == 0)
                    {
                        var rx = new Prescription { Visit = visit, Patient = patient, DoctorId = doctor.Id, Status = PrescriptionStatus.Draft, Notes = "Pas ngrënies." };
                        foreach (var med in products.OrderBy(_ => Rnd.Next()).Take(Rnd.Next(1, 3)))
                            rx.Items.Add(new PrescriptionItem
                            {
                                ProductId = med.Id, ProductName = med.Name, Dosage = "1 copë", Frequency = Pick(["2 herë në ditë", "3 herë në ditë", "1 herë në ditë"]),
                                Duration = Pick(["5 ditë", "7 ditë", "10 ditë", "30 ditë"]), Quantity = Rnd.Next(1, 4) * 10
                            });
                        db.Prescriptions.Add(rx);
                        prescriptionDates.Add((rx, Utc(slot.AddMinutes(25))));
                        rxCount++;
                    }

                    invoice.TotalAmount = invoice.Items.Sum(x => x.LineTotal);
                    var policy = patients.IndexOf(patient) % 5 == 0;
                    if (policy)
                    {
                        var plan = patient.Id % 2 == 0 ? plan1 : plan2;
                        var covered = invoice.Items.Sum(it => it.LineTotal * (it.LaboratoryOrderItem != null ? plan.LaboratoryCoveragePercent : plan.ServicesCoveragePercent) / 100m);
                        invoice.InsurerAmount = Math.Round(Math.Max(0, covered - plan.CopayPerInvoice), 2);
                    }
                    var patientShare = invoice.TotalAmount - invoice.InsurerAmount;
                    var payRoll = Rnd.Next(10);
                    var paid = payRoll < 7 ? patientShare : payRoll < 8 ? Math.Round(patientShare / 2, 2) : 0m;
                    if (paid > 0)
                        invoice.Payments.Add(new Payment { FacilityId = facility.Id, Amount = paid, PaymentDate = Utc(slot.AddMinutes(35)), Method = Pick(paymentMethods) });
                    invoice.PaidAmount = paid;
                    invoice.Status = paid >= invoice.TotalAmount ? InvoiceStatus.Paid : paid > 0 ? InvoiceStatus.PartiallyPaid : InvoiceStatus.Unpaid;
                    db.Invoices.Add(invoice);
                    invoices++;
                }
            }
            if (db.ChangeTracker.Entries().Count() > 1500) await db.SaveChangesAsync();
        }
        await db.SaveChangesAsync();

        // Real dates for records whose CreatedAt is stamped on save (used by lists, the portal and reports).
        foreach (var (rx, at) in prescriptionDates)
            await db.Prescriptions.Where(x => x.Id == rx.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.CreatedAt, at));
        foreach (var (o, at) in labDates)
            await db.LaboratoryOrders.Where(x => x.Id == o.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.CreatedAt, at));

        // ── wards, beds, admissions ──
        var wardA = new Ward { FacilityId = facility.Id, DepartmentId = internalMed.Id, Name = "Reparti i brendshëm", Code = "RB", Floor = "1", DailyRate = 40, IsActive = true };
        var wardB = new Ward { FacilityId = facility.Id, DepartmentId = pediatrics.Id, Name = "Reparti i pediatrisë", Code = "RP", Floor = "2", DailyRate = 35, IsActive = true };
        for (var b = 1; b <= 8; b++)
        {
            wardA.Beds.Add(new Bed { Code = $"RB-{b:D2}", Status = BedStatus.Available, IsActive = true });
            wardB.Beds.Add(new Bed { Code = $"RP-{b:D2}", Status = b == 8 ? BedStatus.Cleaning : BedStatus.Available, IsActive = true });
        }
        db.Wards.AddRange(wardA, wardB);
        await db.SaveChangesAsync();
        var admissions = 0;
        for (var i = 0; i < 12; i++)
        {
            var ward = i % 3 == 0 ? wardB : wardA;
            var bed = ward.Beds.Where(b => b.Status == BedStatus.Available).ElementAt(0);
            var patient = ward == wardB ? patients[i % 10] : patients[10 + i * 3];
            var admittedAt = Utc(today.AddDays(-Rnd.Next(1, 25)).AddHours(Rnd.Next(8, 20)));
            var discharged = i >= 6;
            var dx = Code(ward == wardB ? ["J18.9", "A09", "J20.9"] : ["J18.9", "I50.9", "E11.9", "N39.0"]);
            var a = new Admission
            {
                Patient = patient, FacilityId = facility.Id, WardId = ward.Id, BedId = bed.Id, AttendingDoctorId = (ward == wardB ? doctors[1] : doctors[0]).Id,
                AdmittedAt = admittedAt, AdmissionReason = "Gjendje që kërkon mbikëqyrje", AdmittingDiagnosis = titles.GetValueOrDefault(dx, dx), AdmittingDiagnosisCode = dx,
                Status = discharged ? AdmissionStatus.Discharged : AdmissionStatus.Admitted,
            };
            if (discharged)
            {
                a.DischargedAt = admittedAt.AddDays(Rnd.Next(2, 7)).AddHours(3);
                if (a.DischargedAt > DateTime.UtcNow) a.DischargedAt = DateTime.UtcNow.AddHours(-2);
                a.Disposition = DischargeDisposition.Home;
                a.DischargeDiagnosis = a.AdmittingDiagnosis;
                a.DischargeDiagnosisCode = dx;
                a.DischargeSummary = "Pacienti u përmirësua dhe lirohet në shtëpi me terapi.";
            }
            else bed.Status = BedStatus.Occupied;
            db.Admissions.Add(a);
            admissions++;
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        log.LogInformation(
            "Demo data created for '{Hospital}': {Doctors} doctors, {Staff} staff ({Accounts} sign-in accounts), {Patients} patients, {Visits} visits, " +
            "{Invoices} invoices, {Lab} lab orders, {Rx} prescriptions, {Admissions} admissions.",
            hospital.Name, doctors.Count, staff.Count, accounts, patients.Count, visits, invoices, labOrders, rxCount, admissions);
        if (string.IsNullOrWhiteSpace(demoPassword))
            log.LogWarning("Seed:DemoPassword is not set, so the demo staff have no sign-in accounts.");
    }

    private static ServiceItem Svc(string code, string name, decimal price) => new() { Code = code, Name = name, Price = price, IsActive = true };

    private static T Pick<T>(T[] items) => items[Rnd.Next(items.Length)];

    private static string Phone() => $"+383 4{Rnd.Next(3, 10)} {Rnd.Next(100, 999)} {Rnd.Next(100, 999)}";

    private static LaboratoryResultFlag Flag(decimal value, string range)
    {
        var r = range.Replace(" ", "");
        decimal Num(string s) => decimal.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        if (r.StartsWith('<')) return value >= Num(r[1..]) ? LaboratoryResultFlag.High : LaboratoryResultFlag.Normal;
        var parts = r.Split('-');
        if (parts.Length != 2) return LaboratoryResultFlag.Normal;
        return value < Num(parts[0]) ? LaboratoryResultFlag.Low : value > Num(parts[1]) ? LaboratoryResultFlag.High : LaboratoryResultFlag.Normal;
    }

    private static TimeZoneInfo ResolveZone(string? id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(id) ? "Europe/Belgrade" : id); }
        catch { return TimeZoneInfo.Local; }
    }
}
