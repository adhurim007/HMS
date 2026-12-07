using System.Reflection;
using System.Text.RegularExpressions;
using HrmsH.Api.Controllers;
using HrmsH.Application.Billing.CashRegister;
using HrmsH.Application.Billing.Payments;
using HrmsH.Application.Billing.Payments.Commands;
using HrmsH.Application.Common.Exceptions;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Identity;
using HrmsH.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace HrmsH.Application.Tests;

/// <summary>What each role may reach: the menu, the pages and the API must agree.</summary>
public sealed class RoleAccessTests
{
    private static string Frontend()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "hrmsh-frontend"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "hrmsh-frontend", "src", "app");
    }

    [Fact]
    public void Every_default_menu_opens_a_page_for_each_of_its_roles()
    {
        var routes = File.ReadAllText(Path.Combine(Frontend(), "app.routes.ts"));
        foreach (var menu in DefaultMenus.All.Where(m => m.Url != null))
        {
            var path = menu.Url!.TrimStart('/');
            var start = routes.IndexOf($"path: '{path}',", StringComparison.Ordinal);
            Assert.True(start >= 0, $"{menu.Key}: no page {path}");
            var next = routes.IndexOf("path: '", start + 7, StringComparison.Ordinal);
            var roles = Regex.Match(routes[start..next], @"roles: \[([^\]]*)\]");
            if (!roles.Success) continue;
            foreach (var role in menu.Roles.Where(r => r != SystemRoles.SuperAdmin))
                Assert.True(roles.Groups[1].Value.Contains($"'{role}'"), $"{menu.Key}: {role} gets the menu but not the page {path}");
        }
    }

    [Fact]
    public void Default_menus_are_consistent_and_never_for_patients()
    {
        var seen = new HashSet<string>();
        foreach (var menu in DefaultMenus.All)
        {
            Assert.DoesNotContain(SystemRoles.Patient, menu.Roles);
            if (menu.Parent != null) Assert.Contains(menu.Parent, seen);
            Assert.True(seen.Add(menu.Key), menu.Key);
        }
        Assert.Subset(seen, DefaultMenus.OnceForEveryRole.ToHashSet());

        foreach (var lang in new[] { "sq", "en" })
        {
            var texts = File.ReadAllText(Path.Combine(Frontend(), "core", "i18n", "locales", lang + ".json"));
            Assert.All(DefaultMenus.All, m => Assert.Contains($"\"{m.Key}\":", texts));
        }
    }

    /// <summary>A bare [Authorize] also lets patient portal accounts in.</summary>
    [Fact]
    public void Only_account_endpoints_are_open_to_any_signed_in_user()
    {
        string[] own = ["AccountSecurity", "Auth", "Menus", "Notifications", "Permissions", "Profile"];
        var open = typeof(MenusController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
            .Where(t => t.GetCustomAttributes<AuthorizeAttribute>().All(a => string.IsNullOrEmpty(a.Roles)))
            .Where(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Any(m => m.GetCustomAttribute<AllowAnonymousAttribute>() is null && m.GetCustomAttributes<AuthorizeAttribute>().All(a => string.IsNullOrEmpty(a.Roles))))
            .Select(t => t.Name.Replace("Controller", "")).Except(own);
        Assert.Empty(open);
    }

    [Fact]
    public async Task Pharmacist_collects_pharmacy_sales_only()
    {
        using var t = new TestDb();
        var patient = await t.AddPatientAsync();
        var product = await t.AddProductAsync();
        async Task<Invoice> Invoice(int? productId)
        {
            var i = await t.AddInvoiceAsync(patient.Id, 10m);
            i.InvoiceDate = t.Clock.UtcNow;
            i.Status = InvoiceStatus.Unpaid;
            t.Db.InvoiceItems.Add(new InvoiceItem { InvoiceId = i.Id, ProductId = productId, Description = "x", UnitPrice = 10m, Quantity = 1, LineTotal = 10m });
            await t.Db.SaveChangesAsync();
            return i;
        }
        var sale = await Invoice(product.Id);
        var visit = await Invoice(null);
        t.User.Roles.Add(SystemRoles.Pharmacist);
        var pay = new AddPaymentCommandHandler(t.Db, t.Facility, t.User, t.Clock);

        await pay.Handle(new AddPaymentCommand(null, sale.Id, 10m, "Card", null, null), default);
        Assert.Equal(10m, sale.PaidAmount);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => pay.Handle(new AddPaymentCommand(null, visit.Id, 10m, "Card", null, null), default));
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => new GetInvoicePaymentsQueryHandler(t.Db, t.User).Handle(new GetInvoicePaymentsQuery(visit.Id), default));

        t.User.Roles.Add(SystemRoles.Reception);
        await pay.Handle(new AddPaymentCommand(null, visit.Id, 10m, "Card", null, null), default);
        Assert.Equal(10m, visit.PaidAmount);
    }

    [Fact]
    public async Task Cashiers_see_their_own_shifts_and_finance_sees_all()
    {
        using var t = new TestDb();
        var other = await t.OpenShiftAsync();
        t.User.UserId = 2;
        t.User.Roles.Add(SystemRoles.Laboratory);
        var mine = await t.OpenShiftAsync();
        var list = new GetCashRegisterSessionsQueryHandler(t.Db, t.User, t.Facility);
        var one = new GetCashRegisterSessionByIdQueryHandler(t.Db, t.User, new FakeFacilityAccess());

        Assert.Equal(mine.Id, Assert.Single((await list.Handle(new GetCashRegisterSessionsQuery(null, null, null, false), default)).Items).Id);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() => one.Handle(new GetCashRegisterSessionByIdQuery(other.Id), default));

        t.User.Roles.Add(SystemRoles.Finance);
        Assert.Equal(2, (await list.Handle(new GetCashRegisterSessionsQuery(null, null, null, false), default)).TotalCount);
        Assert.Equal(other.Id, (await one.Handle(new GetCashRegisterSessionByIdQuery(other.Id), default)).Id);
    }
}
