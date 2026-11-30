using HrmsH.Domain.Clinical;
using HrmsH.Domain.Inpatient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HrmsH.Infrastructure.Persistence.Configurations;

public sealed class WardConfiguration : IEntityTypeConfiguration<Ward>
{
    public void Configure(EntityTypeBuilder<Ward> builder)
    {
        builder.Property(x => x.Name).IsRequired().HasMaxLength(150);
        builder.Property(x => x.Code).HasMaxLength(20);
        builder.Property(x => x.Floor).HasMaxLength(20);
        builder.Property(x => x.DailyRate).HasPrecision(18, 2);
        builder.HasIndex(x => x.FacilityId);
        builder.HasMany(x => x.Beds).WithOne(x => x.Ward).HasForeignKey(x => x.WardId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class BedConfiguration : IEntityTypeConfiguration<Bed>
{
    public void Configure(EntityTypeBuilder<Bed> builder)
    {
        builder.Property(x => x.Code).IsRequired().HasMaxLength(30);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => new { x.WardId, x.Code }).IsUnique().HasFilter("[IsDeleted] = 0");
    }
}

public sealed class AdmissionConfiguration : IEntityTypeConfiguration<Admission>
{
    public void Configure(EntityTypeBuilder<Admission> builder)
    {
        builder.Property(x => x.AdmissionReason).HasMaxLength(1000);
        builder.Property(x => x.AdmittingDiagnosis).HasMaxLength(1000);
        builder.Property(x => x.DischargeSummary).HasMaxLength(4000);
        builder.Property(x => x.AdmittingDiagnosisCode).HasMaxLength(10);
        builder.Property(x => x.DischargeDiagnosis).HasMaxLength(1000);
        builder.Property(x => x.DischargeDiagnosisCode).HasMaxLength(10);
        builder.Property(x => x.FollowUpInstructions).HasMaxLength(2000);
        builder.Property(x => x.RowVersion).IsRowVersion();

        builder.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Movements).WithOne(x => x.Admission).HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.PatientId, x.Status });
        builder.HasIndex(x => new { x.WardId, x.Status });
        // At most one active admission per bed.
        builder.HasIndex(x => x.BedId).IsUnique().HasFilter("[Status] = 0 AND [IsDeleted] = 0").HasDatabaseName("UX_Admissions_ActiveBed");
    }
}

public sealed class BedMovementConfiguration : IEntityTypeConfiguration<BedMovement>
{
    public void Configure(EntityTypeBuilder<BedMovement> builder)
    {
        builder.Property(x => x.Reason).HasMaxLength(500);
    }
}

public sealed class VitalSignsConfiguration : IEntityTypeConfiguration<VitalSigns>
{
    public void Configure(EntityTypeBuilder<VitalSigns> builder)
    {
        builder.Property(x => x.Temperature).HasPrecision(4, 1);
        builder.Property(x => x.WeightKg).HasPrecision(6, 2);
        builder.Property(x => x.HeightCm).HasPrecision(5, 1);
        builder.Property(x => x.BloodGlucose).HasPrecision(5, 1);
        builder.Property(x => x.RecordedByName).HasMaxLength(256);
        builder.Property(x => x.Notes).HasMaxLength(1000);

        builder.HasOne(x => x.Patient).WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.PatientId, x.RecordedAt });
        builder.HasIndex(x => x.AdmissionId);
    }
}
