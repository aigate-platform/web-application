using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEvent>
{
    public void Configure(EntityTypeBuilder<AuditEvent> entity)
    {
        entity.ToTable("audit_events");
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Id).HasDefaultValueSql("gen_random_uuid()");
        entity.Property(e => e.CreatedAt).HasDefaultValueSql("now()");
        entity.Property(e => e.SafeDetails).HasColumnType("jsonb").HasDefaultValueSql("'{}'::jsonb");
        entity.HasOne<User>().WithMany().HasForeignKey(e => e.ActorId).OnDelete(DeleteBehavior.NoAction);
        entity.HasIndex(e => new { e.CreatedAt, e.Id }).IsDescending(true, false).HasDatabaseName("audit_time_idx");
        entity.HasIndex(e => new { e.TargetKind, e.TargetId, e.CreatedAt }).HasDatabaseName("audit_target_idx");
        entity.HasIndex(e => e.ExpiresAt).HasDatabaseName("audit_expiry_idx");
    }
}
