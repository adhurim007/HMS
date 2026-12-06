using HrmsH.Api.Authorization;
using HrmsH.Application.Administration.Permissions;
using HrmsH.Domain.Identity;
using HrmsH.Infrastructure.Identity;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HrmsH.Application.Tests;

public sealed class PermissionMatrixTests
{
    /// <summary>The real catalog, built from the API's controllers.</summary>
    private static readonly Lazy<PermissionCatalog> RealCatalog = new(() =>
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddControllers().AddApplicationPart(typeof(PermissionCatalog).Assembly);
        var sp = services.BuildServiceProvider();
        return new PermissionCatalog(sp.GetRequiredService<IActionDescriptorCollectionProvider>());
    });

    private static readonly Dictionary<(string, string), bool> None = new();

    [Fact]
    public void Decide_keeps_the_code_roles_without_overrides_and_lets_overrides_allow_or_deny()
    {
        string[] codeRoles = ["Reception", "Finance"];
        Assert.True(PermissionMatrix.Decide(["Reception"], codeRoles, None, "billing.create"));
        Assert.False(PermissionMatrix.Decide(["Nurse"], codeRoles, None, "billing.create"));

        var overrides = new Dictionary<(string, string), bool> { [("Nurse", "billing.create")] = true, [("Reception", "billing.create")] = false };
        Assert.True(PermissionMatrix.Decide(["Nurse"], codeRoles, overrides, "billing.create"));
        Assert.False(PermissionMatrix.Decide(["Reception"], codeRoles, overrides, "billing.create"));
        Assert.True(PermissionMatrix.Decide(["Reception", "Finance"], codeRoles, overrides, "billing.create"));   // another role still allows

        // spelling variants and the protected administrator
        Assert.True(PermissionMatrix.Decide(["Laboratori"], ["Laboratory"], None, "laboratory.view"));
        var lockout = new Dictionary<(string, string), bool> { [("HospitalAdmin", "administration.edit")] = false };
        Assert.True(PermissionMatrix.Decide(["HospitalAdmin"], ["HospitalAdmin"], lockout, "administration.edit"));
    }

    [Fact]
    public void Catalog_maps_controllers_to_modules_and_reads_the_roles_in_code()
    {
        var c = RealCatalog.Value;
        Assert.Contains("billing.view", c.Endpoints.Keys);
        Assert.Contains("pharmacy.create", c.Endpoints.Keys);
        Assert.Contains("laboratory.approve", c.Endpoints.Keys);
        Assert.Contains("billing.approve", c.Endpoints.Keys);
        Assert.DoesNotContain(c.Endpoints.Keys, k => k.StartsWith("permissions.") || k.StartsWith("auth."));

        // credit notes are issued by Finance but not by Reception
        Assert.NotEqual(DefaultAccess.None, c.DefaultFor("Finance", "billing.approve"));
        Assert.Equal(DefaultAccess.None, c.DefaultFor("Reception", "billing.approve"));
        Assert.Equal(DefaultAccess.None, c.DefaultFor("Nurse", "pharmacy.create"));
        Assert.Equal(DefaultAccess.Full, c.DefaultFor("HospitalAdmin", "administration.view"));
    }

    private static PermissionOverrideStore Store(TestDb t) => new(t.Db, new MemoryCache(new MemoryCacheOptions()));

    [Fact]
    public async Task Matrix_changes_are_stored_audited_cached_and_reset()
    {
        using var t = new TestDb();
        var catalog = RealCatalog.Value;
        var store = Store(t);
        var set = new SetRolePermissionCommandHandler(t.Db, catalog, store, t.User);
        var matrix = new GetPermissionMatrixQueryHandler(catalog, store, t.User);

        var before = await matrix.Handle(new GetPermissionMatrixQuery(), default);
        var cell = before.Modules.Single(m => m.Module == "billing").Actions.Single(a => a.Action == "approve").Cells.Single(x => x.Role == "Reception");
        Assert.False(cell.Effective);

        Assert.True((await set.Handle(new SetRolePermissionCommand("Reception", "billing.approve", true), default)).Effective);
        await set.Handle(new SetRolePermissionCommand("Finance", "billing.approve", false), default);
        var after = await matrix.Handle(new GetPermissionMatrixQuery(), default);
        var approve = after.Modules.Single(m => m.Module == "billing").Actions.Single(a => a.Action == "approve");
        Assert.True(approve.Cells.Single(x => x.Role == "Reception").Effective);
        Assert.False(approve.Cells.Single(x => x.Role == "Finance").Effective);
        Assert.Equal(2, after.OverrideCount);
        Assert.Equal(2, await t.Db.AuditLogs.CountAsync(a => a.Action == "PermissionChanged"));

        // back to default, then changed again: same row is reused
        await set.Handle(new SetRolePermissionCommand("Reception", "billing.approve", null), default);
        await set.Handle(new SetRolePermissionCommand("Reception", "billing.approve", false), default);
        Assert.Equal(2, await t.Db.RolePermissionOverrides.IgnoreQueryFilters().CountAsync());

        await Assert.ThrowsAsync<InvalidOperationException>(() => set.Handle(new SetRolePermissionCommand("HospitalAdmin", "administration.view", false), default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => set.Handle(new SetRolePermissionCommand("Nurse", "nothing.view", true), default));
        Assert.False(new SetRolePermissionCommandValidator().Validate(new SetRolePermissionCommand("Patient", "billing.view", true)).IsValid);

        Assert.Equal(2, await new ResetPermissionsCommandHandler(t.Db, store, t.User).Handle(new ResetPermissionsCommand(), default));
        Assert.Empty(await store.GetAsync(1));
    }

    [Fact]
    public async Task My_permissions_tell_the_pages_which_modules_were_opened_or_closed()
    {
        using var t = new TestDb();
        var catalog = RealCatalog.Value;
        var store = Store(t);
        var set = new SetRolePermissionCommandHandler(t.Db, catalog, store, t.User);
        await set.Handle(new SetRolePermissionCommand("Nurse", "pharmacy.view", true), default);
        await set.Handle(new SetRolePermissionCommand("Reception", "billing.view", false), default);

        var nurse = new FakeCurrentUser { HospitalId = 1, Roles = { "Nurse" } };
        var mine = await new GetMyPermissionsQueryHandler(catalog, store, nurse, new HospitalModulesTests.FakeStore()).Handle(new GetMyPermissionsQuery(), default);
        Assert.Equal(["pharmacy"], mine.GrantedViews);
        Assert.Empty(mine.DeniedViews);

        var reception = new FakeCurrentUser { HospitalId = 1, Roles = { "Reception" } };
        Assert.Equal(["billing"], (await new GetMyPermissionsQueryHandler(catalog, store, reception, new HospitalModulesTests.FakeStore()).Handle(new GetMyPermissionsQuery(), default)).DeniedViews);

        // Finance still sees billing by default, so a Reception + Finance user is not closed out
        var both = new FakeCurrentUser { HospitalId = 1, Roles = { "Reception", "Finance" } };
        Assert.Empty((await new GetMyPermissionsQueryHandler(catalog, store, both, new HospitalModulesTests.FakeStore()).Handle(new GetMyPermissionsQuery(), default)).DeniedViews);
    }
}
