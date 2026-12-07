using HrmsH.Domain.Appointments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HrmsH.Infrastructure.Persistence.Configurations;

public sealed class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> builder)
    {
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.StatusReason).HasMaxLength(300);
        builder.HasIndex(x => x.ScheduledStart);
        builder.HasIndex(x => new { x.DoctorId, x.ScheduledStart });
        builder.HasIndex(x => x.FacilityId);
    }
}

