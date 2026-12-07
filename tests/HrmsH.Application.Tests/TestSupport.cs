using HrmsH.Application.Common.Interfaces;
using HrmsH.Domain.Billing;
using HrmsH.Domain.Patients;
using HrmsH.Domain.Pharmacy;
using HrmsH.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HrmsH.Application.Tests;

public sealed class FakeCurrentUser : ICurrentUserService
{
    public int? UserId { get; set; } = 1;
    public string? UserName { get; set; } = "cashier@test";
    public int? HospitalId { get; set; } = 1;
    public int? PatientId { get; set; }
    public bool IsSuperAdmin { get; set; }
    public bool IsHospitalAdmin { get; set; }
    public HashSet<string> Roles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool IsInRole(string role) => Roles.Contains(role);
}

public sealed class FakeFacilityContext : IFacilityContextService
{
    public int? ActiveFacilityId { get; set; }
}

public sealed class FakeClock : IDateTime
{
    public DateTime UtcNow { get; set; } = new(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc);
    public TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

public sealed class FakeFacilityAccess : IFacilityAccessService
{
    public HashSet<int> Allowed { get; } = new();
    public Task<bool> CanAccessFacilityAsync(int facilityId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Allowed.Contains(facilityId));
    public Task<int?> GetDefaultFacilityIdAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<int?>(null);
}

/// <summary>Fresh in-memory HrmsDbContext per test, plus small seed helpers.</summary>
public sealed class TestDb : IDisposable
{
    public FakeCurrentUser User { get; } = new();
    public FakeClock Clock { get; } = new();
    public FakeFacilityContext Facility { get; } = new();
    public HrmsDbContext Db { get; }

    private readonly DbContextOptions<HrmsDbContext> _options;

    public TestDb()
    {
        _options = new DbContextOptionsBuilder<HrmsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        Db = new HrmsDbContext(_options, User, Clock);
    }

    /// <summary>A second context on the same database, acting as another user.</summary>
    public HrmsDbContext ContextFor(FakeCurrentUser user) => new(_options, user, Clock);

    public async Task<Patient> AddPatientAsync(string name = "Test Patient")
    {
        var p = new Patient { HospitalId = User.HospitalId, FullName = name, MedicalRecordNumber = Guid.NewGuid().ToString("N")[..10] };
        Db.Patients.Add(p);
        await Db.SaveChangesAsync();
        return p;
    }

    public async Task<Product> AddProductAsync(decimal price = 5m)
    {
        var p = new Product { Code = "P" + Guid.NewGuid().ToString("N")[..6], Name = "Paracetamol", DefaultSalePrice = price };
        Db.Products.Add(p);
        await Db.SaveChangesAsync();
        return p;
    }

    public async Task<StockBatch> AddBatchAsync(int productId, int qty, DateTime? expiry, decimal unitCost = 1m)
    {
        var b = new StockBatch { ProductId = productId, QuantityOnHand = qty, ExpiryDate = expiry, UnitCost = unitCost };
        Db.StockBatches.Add(b);
        await Db.SaveChangesAsync();
        return b;
    }

    public async Task<Invoice> AddInvoiceAsync(int patientId, decimal total)
    {
        var i = new Invoice { InvoiceNumber = "INV-T-" + Guid.NewGuid().ToString("N")[..6], PatientId = patientId, TotalAmount = total };
        Db.Invoices.Add(i);
        await Db.SaveChangesAsync();
        return i;
    }

    /// <summary>A cash shift of the test user, so cash can be taken.</summary>
    public async Task<CashRegisterSession> OpenShiftAsync()
    {
        var s = new CashRegisterSession { OpenedByUserId = User.UserId!.Value, OpenedByName = "cashier@test", OpenedAt = Clock.UtcNow, Status = CashRegisterSessionStatus.Open };
        Db.CashRegisterSessions.Add(s);
        await Db.SaveChangesAsync();
        return s;
    }

    public void Dispose() => Db.Dispose();
}
