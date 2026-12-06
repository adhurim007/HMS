using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Portal;
using HrmsH.Application.Staff.Doctors.Queries;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Diagnostics;
using HrmsH.Domain.Organization;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Staff;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class PortalTests
{
    private sealed class FakeAccounts : IPortalAccountService
    {
        public readonly Dictionary<int, PortalAccountInfo> ByPatient = new();
        public Task<PortalAccountInfo?> FindByPatientAsync(int patientId, CancellationToken ct = default) =>
            Task.FromResult(ByPatient.GetValueOrDefault(patientId));
        public Task<bool> EmailExistsAsync(string email, CancellationToken ct = default) =>
            Task.FromResult(ByPatient.Values.Any(a => a.Email == email));
        public Task<int> CreateAsync(string email, string password, int patientId, int? hospitalId, CancellationToken ct = default)
        {
            ByPatient[patientId] = new PortalAccountInfo(100 + patientId, email, false);
            return Task.FromResult(100 + patientId);
        }
        public Task DisableAsync(int patientId, CancellationToken ct = default)
        {
            if (ByPatient.TryGetValue(patientId, out var a)) ByPatient[patientId] = a with { IsDisabled = true };
            return Task.CompletedTask;
        }
        public Task RelinkAsync(int fromPatientId, int toPatientId, CancellationToken ct = default)
        {
            if (ByPatient.Remove(fromPatientId, out var a)) ByPatient[toPatientId] = a;
            return Task.CompletedTask;
        }
    }

    /// <summary>Routes the queries the portal handlers send to each other.</summary>
    private sealed class PortalMediator : IMediator
    {
        private readonly TestDb _t;
        public PortalMediator(TestDb t) => _t = t;

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) => request switch
        {
            GetPortalSlotsQuery q => (Task<TResponse>)(object)new GetPortalSlotsQueryHandler(_t.Db, _t.User, _t.Clock, this).Handle(q, cancellationToken),
            GetDoctorCalendarSlotsByDoctorIdQuery q => (Task<TResponse>)(object)new GetDoctorCalendarSlotsByDoctorIdQueryHandler(_t.Db).Handle(q, cancellationToken),
            _ => throw new NotSupportedException(request.GetType().Name)
        };

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification => Task.CompletedTask;
    }

    private static async Task<Patient> PatientAsync(TestDb t, string name, string mrn)
    {
        var p = new Patient { HospitalId = 1, FullName = name, MedicalRecordNumber = mrn, DateOfBirth = new DateTime(1985, 4, 12) };
        t.Db.Patients.Add(p);
        await t.Db.SaveChangesAsync();
        return p;
    }

    private static void ActAsPatient(TestDb t, Patient p)
    {
        t.User.PatientId = p.Id;
        t.User.Roles.Clear();
        t.User.Roles.Add("Patient");
    }

    [Fact]
    public async Task Activation_needs_the_code_record_number_and_birth_date_and_works_once()
    {
        using var t = new TestDb();
        var p = await PatientAsync(t, "Arta", "MRN-77");
        var accounts = new FakeAccounts();
        t.User.Roles.Add("Reception");
        var inv = await new CreatePortalInvitationCommandHandler(t.Db, accounts, t.User, t.Clock).Handle(new CreatePortalInvitationCommand(p.Id), default);
        Assert.Matches("^[A-Z2-9]{4}-[A-Z2-9]{4}$", inv.Code);
        Assert.Equal(PortalCode.Hash(inv.Code), (await t.Db.PatientPortalInvitations.SingleAsync()).CodeHash);   // only the hash is stored
        Assert.DoesNotContain(inv.Code.Replace("-", ""), (await t.Db.PatientPortalInvitations.SingleAsync()).CodeHash);

        var activate = new ActivatePortalAccountCommandHandler(t.Db, accounts, t.Clock);
        var wrongBirth = await activate.Handle(new ActivatePortalAccountCommand("MRN-77", new DateOnly(1985, 4, 13), inv.Code, "arta@test", "Secret#123"), default);
        Assert.False(wrongBirth.Succeeded);
        Assert.Equal(ActivatePortalAccountCommandHandler.Mismatch, wrongBirth.Error);   // same message whatever was wrong
        Assert.Equal(1, (await t.Db.PatientPortalInvitations.SingleAsync()).FailedAttempts);

        var ok = await activate.Handle(new ActivatePortalAccountCommand(" mrn-77 ", new DateOnly(1985, 4, 12), inv.Code.ToLowerInvariant().Replace("-", ""), "arta@test", "Secret#123"), default);
        Assert.True(ok.Succeeded);
        Assert.Equal("arta@test", accounts.ByPatient[p.Id].Email);

        var again = await activate.Handle(new ActivatePortalAccountCommand("MRN-77", new DateOnly(1985, 4, 12), inv.Code, "other@test", "Secret#123"), default);
        Assert.False(again.Succeeded);   // used
    }

    [Fact]
    public async Task A_code_is_burnt_after_five_wrong_tries_and_expires_after_a_week()
    {
        using var t = new TestDb();
        var p = await PatientAsync(t, "Besa", "MRN-1");
        var accounts = new FakeAccounts();
        var inv = await new CreatePortalInvitationCommandHandler(t.Db, accounts, t.User, t.Clock).Handle(new CreatePortalInvitationCommand(p.Id), default);
        var activate = new ActivatePortalAccountCommandHandler(t.Db, accounts, t.Clock);
        for (var i = 0; i < PortalCode.MaxFailedAttempts; i++)
            await activate.Handle(new ActivatePortalAccountCommand("WRONG", new DateOnly(1985, 4, 12), inv.Code, "b@test", "Secret#123"), default);
        Assert.False((await activate.Handle(new ActivatePortalAccountCommand("MRN-1", new DateOnly(1985, 4, 12), inv.Code, "b@test", "Secret#123"), default)).Succeeded);

        var fresh = await new CreatePortalInvitationCommandHandler(t.Db, accounts, t.User, t.Clock).Handle(new CreatePortalInvitationCommand(p.Id), default);
        t.Clock.UtcNow = t.Clock.UtcNow.AddDays(8);
        Assert.False((await activate.Handle(new ActivatePortalAccountCommand("MRN-1", new DateOnly(1985, 4, 12), fresh.Code, "b@test", "Secret#123"), default)).Succeeded);
        Assert.Empty(accounts.ByPatient);
    }

    [Fact]
    public async Task A_patient_sees_only_their_own_records_and_only_validated_results()
    {
        using var t = new TestDb();
        var me = await PatientAsync(t, "Me", "M-1");
        var other = await PatientAsync(t, "Other", "M-2");
        var myInvoice = new Invoice { InvoiceNumber = "INV-1", PatientId = me.Id, TotalAmount = 100, InsurerAmount = 60, Status = InvoiceStatus.Unpaid };
        var otherInvoice = new Invoice { InvoiceNumber = "INV-2", PatientId = other.Id, TotalAmount = 50, Status = InvoiceStatus.Unpaid };
        var validated = new LaboratoryOrder { PatientId = me.Id, Status = LaboratoryOrderStatus.Validated, ValidatedAt = t.Clock.UtcNow };
        var preliminary = new LaboratoryOrder { PatientId = me.Id, Status = LaboratoryOrderStatus.Completed };
        t.Db.AddRange(myInvoice, otherInvoice, validated, preliminary);
        await t.Db.SaveChangesAsync();
        t.Db.Payments.Add(new Payment { InvoiceId = myInvoice.Id, Amount = 15, PaymentDate = t.Clock.UtcNow });
        await t.Db.SaveChangesAsync();
        ActAsPatient(t, me);

        var invoices = await new GetPortalInvoicesQueryHandler(t.Db, t.User).Handle(new GetPortalInvoicesQuery(), default);
        var inv = Assert.Single(invoices);
        Assert.Equal(40m, inv.PatientShare);
        Assert.Equal(25m, inv.Balance);

        var results = await new GetPortalLabResultsQueryHandler(t.Db, t.User).Handle(new GetPortalLabResultsQuery(), default);
        Assert.Equal(validated.Id, Assert.Single(results).Id);

        var docs = new GetPortalDocumentQueryHandler(t.Db, t.User, new PortalMediator(t));
        await Assert.ThrowsAsync<NotFoundException>(() => docs.Handle(new GetPortalDocumentQuery(PortalDocumentKind.Invoice, otherInvoice.Id), default));
        await Assert.ThrowsAsync<NotFoundException>(() => docs.Handle(new GetPortalDocumentQuery(PortalDocumentKind.LabReport, preliminary.Id), default));

        t.User.PatientId = null;   // a staff token has no patient
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new GetPortalInvoicesQueryHandler(t.Db, t.User).Handle(new GetPortalInvoicesQuery(), default));
    }

    private static async Task<StaffMember> BookableDoctorAsync(TestDb t)
    {
        var facility = new Facility { HospitalId = 1, Name = "Clinic" };
        t.Db.Facilities.Add(facility);
        var doctor = new StaffMember { FullName = "Dr. Online", StaffType = StaffType.Doctor };
        t.Db.StaffMembers.Add(doctor);
        await t.Db.SaveChangesAsync();
        t.Db.StaffFacilityAssignments.Add(new StaffFacilityAssignment { StaffMemberId = doctor.Id, FacilityId = facility.Id });
        // Tuesday 08:00–10:00, 30-minute slots (FakeClock: Monday 30.11.2026 10:00 UTC).
        t.Db.DoctorWeeklyScheduleDays.Add(new HrmsH.Domain.Staff.DoctorWeeklyScheduleDay { StaffMemberId = doctor.Id, DayOfWeek = 2, StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(10) });
        await t.Db.SaveChangesAsync();
        return doctor;
    }

    [Fact]
    public async Task Patients_book_free_slots_only_and_within_the_limits()
    {
        using var t = new TestDb();
        var me = await PatientAsync(t, "Me", "M-1");
        var doctor = await BookableDoctorAsync(t);
        ActAsPatient(t, me);
        var mediator = new PortalMediator(t);

        var slots = await mediator.Send(new GetPortalSlotsQuery(doctor.Id, new DateOnly(2026, 12, 1), 1));
        Assert.Equal(4, slots.Count);   // 08:00, 08:30, 09:00, 09:30

        var book = new BookPortalAppointmentCommandHandler(t.Db, t.User, t.Clock, mediator);
        var a = await book.Handle(new BookPortalAppointmentCommand(doctor.Id, slots[0].Start, "check-up"), default);
        Assert.Equal("Pending", a.Status);
        Assert.Equal("Booked online: check-up", a.Reason);
        Assert.NotNull((await t.Db.Appointments.SingleAsync()).FacilityId);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>       // same slot again
            book.Handle(new BookPortalAppointmentCommand(doctor.Id, slots[0].Start, null), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>       // second appointment with the same doctor that day
            book.Handle(new BookPortalAppointmentCommand(doctor.Id, slots[1].Start, null), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>       // a time that is not a slot
            book.Handle(new BookPortalAppointmentCommand(doctor.Id, slots[0].Start.AddMinutes(10), null), default));

        var free = await mediator.Send(new GetPortalSlotsQuery(doctor.Id, new DateOnly(2026, 12, 1), 1));
        Assert.Equal(3, free.Count);
    }

    [Fact]
    public async Task Online_cancellation_closes_24_hours_before_the_appointment()
    {
        using var t = new TestDb();
        var me = await PatientAsync(t, "Me", "M-1");
        var soon = new Appointment { PatientId = me.Id, ScheduledStart = t.Clock.UtcNow.AddHours(5), Status = AppointmentStatus.Confirmed };
        var later = new Appointment { PatientId = me.Id, ScheduledStart = t.Clock.UtcNow.AddDays(3), Status = AppointmentStatus.Pending };
        t.Db.AddRange(soon, later);
        await t.Db.SaveChangesAsync();
        ActAsPatient(t, me);
        var cancel = new CancelPortalAppointmentCommandHandler(t.Db, t.User, t.Clock);

        await Assert.ThrowsAsync<InvalidOperationException>(() => cancel.Handle(new CancelPortalAppointmentCommand(soon.Id), default));
        await cancel.Handle(new CancelPortalAppointmentCommand(later.Id), default);
        Assert.Equal(AppointmentStatus.Cancelled, (await t.Db.Appointments.SingleAsync(a => a.Id == later.Id)).Status);

        var list = await new GetPortalAppointmentsQueryHandler(t.Db, t.User, t.Clock).Handle(new GetPortalAppointmentsQuery(), default);
        Assert.False(list.Single(a => a.Id == soon.Id).CanCancel);
    }
}
