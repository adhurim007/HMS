using HrmsH.Domain.Insurance;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HrmsH.Infrastructure.Persistence.Configurations;

public sealed class InsurerConfiguration : IEntityTypeConfiguration<Insurer>
{
    public void Configure(EntityTypeBuilder<Insurer> builder)
    {
        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Code).HasMaxLength(30);
        builder.Property(x => x.Phone).HasMaxLength(50);
        builder.Property(x => x.Email).HasMaxLength(200);
        builder.HasMany(x => x.Plans).WithOne(x => x.Insurer).HasForeignKey(x => x.InsurerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.HospitalId);
    }
}

public sealed class InsurancePlanConfiguration : IEntityTypeConfiguration<InsurancePlan>
{
    public void Configure(EntityTypeBuilder<InsurancePlan> builder)
    {
        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.ServicesCoveragePercent).HasPrecision(5, 2);
        builder.Property(x => x.LaboratoryCoveragePercent).HasPrecision(5, 2);
        builder.Property(x => x.PharmacyCoveragePercent).HasPrecision(5, 2);
        builder.Property(x => x.CopayPerInvoice).HasPrecision(18, 2);
        builder.Property(x => x.AnnualLimit).HasPrecision(18, 2);
    }
}

public sealed class PatientInsuranceConfiguration : IEntityTypeConfiguration<PatientInsurance>
{
    public void Configure(EntityTypeBuilder<PatientInsurance> builder)
    {
        builder.Property(x => x.PolicyNumber).IsRequired().HasMaxLength(60);
        builder.Property(x => x.HolderName).HasMaxLength(200);
        builder.Property(x => x.ValidFrom).HasColumnType("date");
        builder.Property(x => x.ValidTo).HasColumnType("date");
        builder.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(x => x.InsurancePlan).WithMany().HasForeignKey(x => x.InsurancePlanId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.PatientId, x.IsActive });
    }
}

public sealed class InsuranceClaimConfiguration : IEntityTypeConfiguration<InsuranceClaim>
{
    public void Configure(EntityTypeBuilder<InsuranceClaim> builder)
    {
        builder.Property(x => x.ClaimNumber).IsRequired().HasMaxLength(30);
        builder.Property(x => x.ClaimedAmount).HasPrecision(18, 2);
        builder.Property(x => x.ApprovedAmount).HasPrecision(18, 2);
        builder.Property(x => x.PaidAmount).HasPrecision(18, 2);
        builder.Property(x => x.DecisionNote).HasMaxLength(500);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => x.ClaimNumber).IsUnique();
        builder.HasIndex(x => new { x.InsurerId, x.Status });
        builder.HasIndex(x => x.InvoiceId);
        builder.HasOne(x => x.Invoice).WithMany().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
    }
}
