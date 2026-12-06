using HrmsH.Domain.Organization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HrmsH.Infrastructure.Persistence.Configurations;

public sealed class HospitalConfiguration : IEntityTypeConfiguration<Hospital>
{
    public void Configure(EntityTypeBuilder<Hospital> builder)
    {
        builder.Property(x => x.DiscountLimitStaffPercent).HasPrecision(5, 2);
        builder.Property(x => x.DiscountLimitFinancePercent).HasPrecision(5, 2);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Code).HasMaxLength(50);
        builder.Property(x => x.Address).HasMaxLength(500);
        builder.HasIndex(x => x.Code).IsUnique();

        builder.Property(x => x.LegalName).HasMaxLength(200);
        builder.Property(x => x.TaxNumber).HasMaxLength(50);
        builder.Property(x => x.BusinessNumber).HasMaxLength(50);
        builder.Property(x => x.City).HasMaxLength(100);
        builder.Property(x => x.Phone).HasMaxLength(50);
        builder.Property(x => x.Email).HasMaxLength(200);
        builder.Property(x => x.Website).HasMaxLength(200);
        builder.Property(x => x.BankName).HasMaxLength(100);
        builder.Property(x => x.BankAccount).HasMaxLength(50);
        builder.Property(x => x.BrandColor).HasMaxLength(7);
        builder.Property(x => x.DocumentFooter).HasMaxLength(500);
        builder.Property(x => x.DisabledModules).HasMaxLength(200);
        builder.Property(x => x.LogoContentType).HasMaxLength(50);
        // Logo is varbinary(max); never loaded with lists (queries project the columns they need).
    }
}
