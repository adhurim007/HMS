using HrmsH.Domain.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HrmsH.Infrastructure.Persistence.Configurations;

public sealed class OutboundMessageConfiguration : IEntityTypeConfiguration<OutboundMessage>
{
    public void Configure(EntityTypeBuilder<OutboundMessage> builder)
    {
        builder.Property(x => x.Recipient).IsRequired().HasMaxLength(256);
        builder.Property(x => x.Subject).IsRequired().HasMaxLength(300);
        builder.Property(x => x.Body).IsRequired().HasMaxLength(4000);
        builder.Property(x => x.Kind).IsRequired().HasMaxLength(64);
        builder.Property(x => x.LastError).HasMaxLength(1000);

        // The same reminder is never queued twice for one appointment and channel.
        builder.HasIndex(x => new { x.Kind, x.RelatedId, x.Channel }).IsUnique().HasFilter("[RelatedId] IS NOT NULL");
        builder.HasIndex(x => new { x.Status, x.Id });
    }
}
