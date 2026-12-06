using HrmsH.Domain.Pharmacy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HrmsH.Infrastructure.Persistence.Configurations;

public sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.Property(x => x.Code).IsRequired().HasMaxLength(50);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.GenericName).HasMaxLength(200);
        builder.Property(x => x.Strength).HasMaxLength(100);
        builder.Property(x => x.Unit).HasMaxLength(50);
        builder.Property(x => x.DefaultSalePrice).HasPrecision(18, 2);

        builder.Property(x => x.Barcode).HasMaxLength(64);

        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasIndex(x => x.Barcode).IsUnique().HasFilter("[Barcode] IS NOT NULL AND [IsDeleted] = 0");
    }
}

public sealed class StockBatchConfiguration : IEntityTypeConfiguration<StockBatch>
{
    public void Configure(EntityTypeBuilder<StockBatch> builder)
    {
        builder.Property(x => x.BatchNumber).HasMaxLength(100);
        builder.HasIndex(x => x.ExpiryDate);
        builder.Property(x => x.UnitCost).HasPrecision(18, 4);
        // Supports FEFO allocation (ProductId + earliest expiry) and the ProductId foreign key.
        builder.HasIndex(x => new { x.ProductId, x.ExpiryDate });
        builder.HasIndex(x => new { x.FacilityId, x.ProductId });
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasOne<HrmsH.Domain.Organization.Facility>().WithMany().HasForeignKey(x => x.FacilityId).OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(x => x.Product)
            .WithMany(x => x.Batches)
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.HasIndex(x => x.MovementDate);
        builder.HasIndex(x => x.FacilityId);
    }
}

public sealed class PharmacyPurchaseInvoiceConfiguration : IEntityTypeConfiguration<PharmacyPurchaseInvoice>
{
    public void Configure(EntityTypeBuilder<PharmacyPurchaseInvoice> builder)
    {
        builder.Property(x => x.InvoiceNumber).IsRequired().HasMaxLength(50);
        builder.Property(x => x.SupplierName).HasMaxLength(200);
        builder.Property(x => x.SupplierReference).HasMaxLength(200);
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.PaidAmount).HasPrecision(18, 2);
        builder.HasIndex(x => x.InvoiceNumber).IsUnique();
        builder.HasIndex(x => x.FacilityId);
    }
}

