using HrmsH.Domain.Queue;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HrmsH.Infrastructure.Persistence.Configurations;

public sealed class QueueTicketConfiguration : IEntityTypeConfiguration<QueueTicket>
{
    public void Configure(EntityTypeBuilder<QueueTicket> builder)
    {
        builder.Ignore(x => x.DisplayCode);
        builder.Property(x => x.Prefix).IsRequired().HasMaxLength(5);
        builder.Property(x => x.Room).HasMaxLength(50);
        builder.Property(x => x.CalledByName).HasMaxLength(256);
        builder.Property(x => x.Notes).HasMaxLength(500);
        builder.Property(x => x.ServiceDate).HasColumnType("date");
        builder.Property(x => x.RowVersion).IsRowVersion();

        // One number per facility, day and prefix.
        builder.HasIndex(x => new { x.FacilityId, x.ServiceDate, x.Prefix, x.Number }).IsUnique();
        builder.HasIndex(x => new { x.FacilityId, x.ServiceDate, x.Status });
        builder.HasIndex(x => x.PatientId);

        builder.HasOne(x => x.Patient)
            .WithMany()
            .HasForeignKey(x => x.PatientId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
