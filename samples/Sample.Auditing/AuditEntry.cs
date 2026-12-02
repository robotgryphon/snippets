using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ModularContext;

namespace Sample.Auditing;

[ModuleEntity<AuditingModule>]
[EntityTypeConfiguration(typeof(AuditEntryConfiguration))]
public sealed class AuditEntry
{
    public long Id { get; set; }
    public required string EntityType { get; set; }
    public required string State { get; set; }
    public DateTimeOffset At { get; set; }
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.Property(e => e.EntityType).HasMaxLength(256);
        builder.Property(e => e.State).HasMaxLength(32);
    }
}
