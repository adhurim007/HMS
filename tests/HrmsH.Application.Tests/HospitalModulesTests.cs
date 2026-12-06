using HrmsH.Application.Common.Exceptions;
using HrmsH.Application.Menus.Dtos;
using HrmsH.Application.Organization.Hospitals;
using HrmsH.Application.Staff.Doctors;
using HrmsH.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HrmsH.Application.Tests;

public class HospitalModulesTests
{
    private sealed class FakeAccounts : IUserAccountService
    {
        public readonly List<(string Email, int? Hospital, string Role)> Created = [];
        public Task<bool> EmailExistsAsync(string email, CancellationToken ct = default) => Task.FromResult(email == "taken@test.com");
        public Task<int> CreateAsync(string email, string password, int? hospitalId, string role, CancellationToken ct = default)
        {
            Created.Add((email, hospitalId, role));
            return Task.FromResult(Created.Count);
        }
    }

    internal sealed class FakeStore(string? off = null) : IHospitalModuleStore
    {
        public readonly List<int> Invalidated = [];
        public Task<IReadOnlySet<string>> GetDisabledAsync(int hospitalId, CancellationToken ct = default) => Task.FromResult(HospitalModules.Parse(off));
        public void Invalidate(int hospitalId) => Invalidated.Add(hospitalId);
    }

    private static RegisterHospitalCommand Valid() => new()
    {
        Name = "Klinika e re", Code = "kr", FacilityName = "Qendra", Departments = ["Kardiologji", " kardiologji ", "", "Pediatri"],
        AdminEmail = "admin@test.com", AdminPassword = new string('x', 8), BrandColor = "#aabbcc", ActiveModules = ["appointments", "queue"]
    };

    [Fact]
    public async Task The_wizard_creates_hospital_facility_and_administrator_for_the_super_administrator_only()
    {
        using var t = new TestDb();
        var accounts = new FakeAccounts();
        var handler = new RegisterHospitalCommandHandler(t.Db, t.User, accounts);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => handler.Handle(Valid(), default));

        t.User.IsSuperAdmin = true;
        var r = await handler.Handle(Valid(), default);
        var h = await t.Db.Hospitals.SingleAsync();
        Assert.Equal("KR", h.Code);
        Assert.Equal("laboratory,inpatient,insurance,pharmacy", h.DisabledModules);
        var f = await t.Db.Facilities.SingleAsync();
        Assert.Equal((h.Id, $"H{h.Id}-MAIN"), (f.HospitalId, f.Code));
        Assert.Equal(["Kardiologji", "Pediatri"], t.Db.Departments.Select(d => d.Name).OrderBy(x => x));
        Assert.Equal(("admin@test.com", (int?)r.HospitalId, SystemRoles.HospitalAdmin), Assert.Single(accounts.Created));

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(Valid(), default));   // same code
        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(Valid() with { Code = null, AdminEmail = "taken@test.com" }, default));
        Assert.Single(t.Db.Hospitals);

        var v = new RegisterHospitalCommandValidator();
        Assert.True(v.Validate(Valid()).IsValid);
        Assert.False(v.Validate(Valid() with { AdminPassword = "short" }).IsValid);
        Assert.False(v.Validate(Valid() with { ActiveModules = ["billing"] }).IsValid);
        Assert.False(v.Validate(Valid() with { FacilityName = "" }).IsValid);

        var store = new FakeStore();
        var modules = await new SetHospitalModulesCommandHandler(t.Db, t.User, store).Handle(new SetHospitalModulesCommand(h.Id, HospitalModules.Optional), default);
        Assert.All(modules, m => Assert.True(m.Active));
        Assert.Null((await t.Db.Hospitals.SingleAsync()).DisabledModules);
        Assert.Equal([h.Id], store.Invalidated);
    }

    [Fact]
    public void A_switched_off_module_blocks_changes_and_leaves_the_menu()
    {
        Assert.Equal("pharmacy", HospitalModules.ModuleOfChange("Stock", "Create", "POST"));
        Assert.Equal("appointments", HospitalModules.ModuleOfChange("Portal", "Book", "POST"));
        Assert.Null(HospitalModules.ModuleOfChange("Portal", "Reply", "POST"));
        Assert.Null(HospitalModules.ModuleOfChange("Stock", "Get", "GET"));        // history stays readable
        Assert.Null(HospitalModules.ModuleOfChange("Invoices", "Create", "POST")); // always on

        MenuDto M(int id, string? url, int? parent = null) => new() { Id = id, Name = "m", MenuKey = "k" + id, Url = url, ParentId = parent, IsActive = true };
        MenuDto[] menus = [M(1, "/patients"), M(2, null), M(3, "/pharmacy/stock", 2), M(4, "/queue"), M(5, "/queue-display"), M(6, null)];
        var left = HospitalModules.FilterMenus(menus, HospitalModules.Parse("pharmacy,queue,unknown"));
        Assert.Equal([1, 5, 6], left.Select(x => x.Id));
    }
}
