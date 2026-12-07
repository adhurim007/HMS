using HrmsH.Application.Appointments.Commands;
using HrmsH.Application.Appointments.Queries;
using HrmsH.Application.Billing.Services;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Common.Models;
using HrmsH.Application.Common.Security;
using HrmsH.Application.Patients.Queries;
using HrmsH.Application.Patients.Visits.Commands;
using HrmsH.Application.Staff.Doctors;
using HrmsH.Application.Staff.Doctors.Queries;
using HrmsH.Domain.Appointments;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Organization;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Staff;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class ClinicianScopeTests
{
    /// <summary>Two doctors, one patient each, one appointment and one visit each. The current user is doctor A.</summary>
    private static async Task<(StaffMember A, StaffMember B, Patient PA, Patient PB, Appointment ApB, Visit VB)> SeedAsync(TestDb t)
    {
        var a = new StaffMember { FullName = "Dr. A", StaffType = StaffType.Doctor, UserId = 10, DepartmentId = 3 };
        var b = new StaffMember { FullName = "Dr. B", StaffType = StaffType.Doctor, UserId = 20 };
        t.Db.StaffMembers.AddRange(a, b);
        var pa = await t.AddPatientAsync("Patient of A");
        var pb = await t.AddPatientAsync("Patient of B");
        await t.Db.SaveChangesAsync();
        var apA = new Appointment { PatientId = pa.Id, DoctorId = a.Id, ScheduledStart = t.Clock.UtcNow.AddDays(1) };
        var apB = new Appointment { PatientId = pb.Id, DoctorId = b.Id, ScheduledStart = t.Clock.UtcNow.AddDays(1) };
        var vB = new Visit { PatientId = pb.Id, DoctorId = b.Id };
        t.Db.AddRange(apA, apB, vB);
        await t.Db.SaveChangesAsync();

        t.User.UserId = 10;
        t.User.Roles.Add("Doctor");
        return (a, b, pa, pb, apB, vB);
    }

    private static CurrentClinician Clinician(TestDb t) => new(t.User, t.Db);

    [Fact]
    public async Task Doctor_only_users_see_their_own_appointments_and_patients_whatever_filter_they_send()
    {
        using var t = new TestDb();
        var (a, b, pa, _, _, _) = await SeedAsync(t);

        var list = await new GetAppointmentsQueryHandler(t.Db, t.Facility, Clinician(t)).Handle(new GetAppointmentsQuery(
            new PaginationParams(), null, null, b.Id /* asks for B's diary */, null, null, null, null), default);
        Assert.All(list.Items, x => Assert.Equal(a.Id, x.DoctorId));
        Assert.Single(list.Items);

        var patients = await new GetPatientsQueryHandler(t.Db, Clinician(t)).Handle(new GetPatientsQuery(new PaginationParams()), default);
        Assert.Equal(pa.Id, Assert.Single(patients.Items).Id);
    }

    [Fact]
    public async Task Doctors_with_an_admin_or_reception_role_are_not_restricted()
    {
        using var t = new TestDb();
        await SeedAsync(t);
        t.User.Roles.Add("Reception");     // e.g. a GP who also does the front desk

        var list = await new GetAppointmentsQueryHandler(t.Db, t.Facility, Clinician(t)).Handle(new GetAppointmentsQuery(
            new PaginationParams(), null, null, null, null, null, null, null), default);
        Assert.Equal(2, list.TotalCount);
    }

    [Fact]
    public async Task A_doctor_account_without_staff_record_gets_nothing_instead_of_everything()
    {
        using var t = new TestDb();
        await SeedAsync(t);
        t.User.UserId = 999;   // has the Doctor role, but no staff record

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new GetAppointmentsQueryHandler(t.Db, t.Facility, Clinician(t))
            .Handle(new GetAppointmentsQuery(new PaginationParams(), null, null, null, null, null, null, null), default));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            new GetPatientsQueryHandler(t.Db, Clinician(t)).Handle(new GetPatientsQuery(new PaginationParams()), default));
    }

    [Fact]
    public async Task Another_doctors_appointment_or_visit_cannot_be_read_changed_or_deleted()
    {
        using var t = new TestDb();
        var (_, _, _, _, apB, vB) = await SeedAsync(t);

        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            new GetAppointmentByIdQueryHandler(t.Db, Clinician(t)).Handle(new GetAppointmentByIdQuery(apB.Id), default));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new ChangeAppointmentStatusCommandHandler(t.Db, Clinician(t), t.Clock)
            .Handle(new ChangeAppointmentStatusCommand(apB.Id, AppointmentStatus.Cancelled), default));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            new DeleteVisitCommandHandler(t.Db, Clinician(t)).Handle(new DeleteVisitCommand(vB.Id), default));
    }

    [Fact]
    public async Task Completed_and_cancelled_appointments_are_final()
    {
        using var t = new TestDb();
        var (a, _, pa, _, _, _) = await SeedAsync(t);
        var ap = await t.Db.Appointments.FirstAsync(x => x.DoctorId == a.Id);
        var change = new ChangeAppointmentStatusCommandHandler(t.Db, Clinician(t), t.Clock);

        await change.Handle(new ChangeAppointmentStatusCommand(ap.Id, AppointmentStatus.Completed), default);
        await change.Handle(new ChangeAppointmentStatusCommand(ap.Id, AppointmentStatus.Completed), default);   // idempotent
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            change.Handle(new ChangeAppointmentStatusCommand(ap.Id, AppointmentStatus.Pending), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            change.Handle(new ChangeAppointmentStatusCommand(ap.Id, (AppointmentStatus)42), default));
    }

    [Fact]
    public async Task A_visit_with_billed_services_cannot_be_deleted()
    {
        using var t = new TestDb();
        var (a, _, pa, _, _, _) = await SeedAsync(t);
        var visit = new Visit { PatientId = pa.Id, DoctorId = a.Id };
        t.Db.Visits.Add(visit);
        await t.Db.SaveChangesAsync();
        t.Db.VisitServices.Add(new HrmsH.Domain.Patients.VisitService { VisitId = visit.Id, ServiceItemId = 1, UnitPrice = 20, IsBilled = true });
        await t.Db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new DeleteVisitCommandHandler(t.Db, Clinician(t)).Handle(new DeleteVisitCommand(visit.Id), default));
        Assert.False((await t.Db.Visits.SingleAsync(v => v.Id == visit.Id)).IsDeleted);
    }

    [Fact]
    public async Task Doctor_settings_are_private_to_the_doctor()
    {
        using var t = new TestDb();
        var (a, b, _, _, _, _) = await SeedAsync(t);
        var behavior = new DoctorOwnershipBehavior<GetDoctorWeeklyScheduleByDoctorIdQuery, HrmsH.Application.Staff.Doctors.Dtos.DoctorWeeklyScheduleDto>(Clinician(t));
        var reached = false;

        await Assert.ThrowsAsync<ForbiddenAccessException>(() => behavior.Handle(
            new GetDoctorWeeklyScheduleByDoctorIdQuery(b.Id), _ => { reached = true; return Task.FromResult(new HrmsH.Application.Staff.Doctors.Dtos.DoctorWeeklyScheduleDto()); }, default));
        Assert.False(reached);

        await behavior.Handle(new GetDoctorWeeklyScheduleByDoctorIdQuery(a.Id),
            _ => { reached = true; return Task.FromResult(new HrmsH.Application.Staff.Doctors.Dtos.DoctorWeeklyScheduleDto()); }, default);
        Assert.True(reached);
    }

    [Fact]
    public void Page_size_is_capped()
    {
        Assert.Equal(PaginationParams.MaxPageSize, new PaginationParams { PageSize = 1_000_000 }.PageSize);
        Assert.Equal(1, new PaginationParams { PageNumber = -5 }.PageNumber);
    }
}

public sealed class ServiceAssignmentTests
{
    private static async Task<(Department Own, Department Foreign, ServiceItem S1, ServiceItem S2)> SeedAsync(TestDb t)
    {
        var ownFacility = new Facility { HospitalId = 1, Name = "Own" };
        var foreignFacility = new Facility { HospitalId = 2, Name = "Foreign" };
        t.Db.Facilities.AddRange(ownFacility, foreignFacility);
        await t.Db.SaveChangesAsync();
        var own = new Department { Name = "Cardiology", FacilityId = ownFacility.Id };
        var foreign = new Department { Name = "Cardiology", FacilityId = foreignFacility.Id };
        var s1 = new ServiceItem { Code = "ECG", Name = "ECG", Price = 15 };
        var s2 = new ServiceItem { Code = "ECHO", Name = "Echo", Price = 40 };
        t.Db.AddRange(own, foreign, s1, s2);
        await t.Db.SaveChangesAsync();
        t.User.IsHospitalAdmin = true;
        return (own, foreign, s1, s2);
    }

    [Fact]
    public async Task Another_hospitals_department_is_invisible_and_unknown_services_are_rejected()
    {
        using var t = new TestDb();
        var (own, foreign, s1, s2) = await SeedAsync(t);
        var set = new SetDepartmentServicesCommandHandler(t.Db, t.User);

        await Assert.ThrowsAsync<NotFoundException>(() => set.Handle(new SetDepartmentServicesCommand(foreign.Id, [s1.Id]), default));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            new GetDepartmentServicesQueryHandler(t.Db, t.User).Handle(new GetDepartmentServicesQuery(foreign.Id), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => set.Handle(new SetDepartmentServicesCommand(own.Id, [s1.Id, 9999]), default));

        await set.Handle(new SetDepartmentServicesCommand(own.Id, [s1.Id]), default);
        var firstRowId = (await t.Db.DepartmentServices.SingleAsync()).Id;
        await set.Handle(new SetDepartmentServicesCommand(own.Id, [s1.Id, s2.Id]), default);
        var rows = await t.Db.DepartmentServices.Where(x => x.DepartmentId == own.Id).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, r => r.Id == firstRowId);   // unchanged assignment kept, not re-created
    }

    private sealed class FakeAccounts : IUserAccountService
    {
        public int Created;
        public Task<bool> EmailExistsAsync(string email, CancellationToken ct = default) => Task.FromResult(email == "taken@test");
        public Task<int> CreateAsync(string email, string password, int? hospitalId, string role, CancellationToken ct = default)
        {
            Created++;
            return Task.FromResult(500);
        }
    }

    [Fact]
    public async Task Doctor_accounts_are_only_created_in_the_admins_own_hospital()
    {
        using var t = new TestDb();
        var (own, foreign, _, _) = await SeedAsync(t);
        var accounts = new FakeAccounts();
        var handler = new CreateDoctorWithAccountCommandHandler(t.Db, t.User, accounts, new NoMediator());

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(new CreateDoctorWithAccountCommand(
            "new@test", "Secret#123", "Dr. New", null, foreign.FacilityId, null, null, null), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(new CreateDoctorWithAccountCommand(
            "new@test", "Secret#123", "Dr. New", null, own.FacilityId, foreign.Id, null, null), default));   // department of another facility
        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(new CreateDoctorWithAccountCommand(
            "taken@test", "Secret#123", "Dr. New", null, own.FacilityId, own.Id, null, null), default));
        Assert.Equal(0, accounts.Created);
    }

    private sealed class NoMediator : IMediator
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default) where TRequest : IRequest => throw new NotSupportedException();
        public Task<object?> Send(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default) where TNotification : INotification => Task.CompletedTask;
    }
}
