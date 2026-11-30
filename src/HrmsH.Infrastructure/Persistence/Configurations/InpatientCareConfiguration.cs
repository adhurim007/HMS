using HrmsH.Domain.Clinical;
using HrmsH.Domain.Inpatient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HrmsH.Infrastructure.Persistence.Configurations;

public sealed class Icd10CodeConfiguration : IEntityTypeConfiguration<Icd10Code>
{
    public void Configure(EntityTypeBuilder<Icd10Code> builder)
    {
        builder.ToTable("Icd10Codes");
        builder.HasKey(x => x.Code);
        builder.Property(x => x.Code).HasMaxLength(10);
        builder.Property(x => x.Title).IsRequired().HasMaxLength(300);
        builder.Property(x => x.LocalTitle).HasMaxLength(300);
        builder.HasIndex(x => x.Title);
    }
}

public sealed class MedicationOrderConfiguration : IEntityTypeConfiguration<MedicationOrder>
{
    public void Configure(EntityTypeBuilder<MedicationOrder> builder)
    {
        builder.Property(x => x.DrugName).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Dose).IsRequired().HasMaxLength(100);
        builder.Property(x => x.ScheduleTimes).HasMaxLength(100);
        builder.Property(x => x.Instructions).HasMaxLength(500);
        builder.Property(x => x.OrderedByName).HasMaxLength(256);
        builder.Property(x => x.StoppedByName).HasMaxLength(256);
        builder.Property(x => x.StopReason).HasMaxLength(500);

        builder.HasOne(x => x.Admission).WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Administrations).WithOne(x => x.MedicationOrder)
            .HasForeignKey(x => x.MedicationOrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.AdmissionId, x.Status });
    }
}

public sealed class MedicationAdministrationConfiguration : IEntityTypeConfiguration<MedicationAdministration>
{
    public void Configure(EntityTypeBuilder<MedicationAdministration> builder)
    {
        builder.Property(x => x.RecordedByName).HasMaxLength(256);
        builder.Property(x => x.Notes).HasMaxLength(500);
        // One answer per scheduled dose.
        builder.HasIndex(x => new { x.MedicationOrderId, x.ScheduledFor })
            .IsUnique().HasFilter("[ScheduledFor] IS NOT NULL AND [IsDeleted] = 0");
    }
}

public sealed class NursingNoteConfiguration : IEntityTypeConfiguration<NursingNote>
{
    public void Configure(EntityTypeBuilder<NursingNote> builder)
    {
        builder.Property(x => x.Text).IsRequired().HasMaxLength(4000);
        builder.Property(x => x.AuthorName).HasMaxLength(256);
        builder.HasOne(x => x.Admission).WithMany().HasForeignKey(x => x.AdmissionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.AdmissionId, x.WrittenAt });
    }
}
