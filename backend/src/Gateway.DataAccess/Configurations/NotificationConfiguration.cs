using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> entity)
    {
        entity.ToTable("notifications", table =>
        {
            table.HasCheckConstraint("notifications_kind_check", "kind IN ('dlp_masking','dlp_error','quota_warning')");
            table.HasCheckConstraint("notifications_threshold_check", "threshold_percent BETWEEN 1 AND 100");
            table.HasCheckConstraint("notifications_source_check", """
                (kind = 'quota_warning' AND incident_id IS NULL AND quota_bucket_id IS NOT NULL AND threshold_percent IS NOT NULL)
                OR (kind IN ('dlp_masking','dlp_error') AND incident_id IS NOT NULL AND quota_bucket_id IS NULL AND threshold_percent IS NULL)
                """);
        });
        entity.HasKey(n => n.Id);
        entity.Property(n => n.Id).HasDefaultValueSql("gen_random_uuid()");
        entity.Property(n => n.CreatedAt).HasDefaultValueSql("now()");
        entity.HasOne<User>().WithMany().HasForeignKey(n => n.RecipientId).OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<Incident>().WithMany().HasForeignKey(n => n.IncidentId).OnDelete(DeleteBehavior.Cascade);
        entity.HasOne<QuotaBucket>().WithMany().HasForeignKey(n => n.QuotaBucketId).OnDelete(DeleteBehavior.Cascade);
        entity.HasIndex(n => new { n.IncidentId, n.RecipientId }).IsUnique();
        entity.HasIndex(n => new { n.RecipientId, n.QuotaBucketId, n.ThresholdPercent }).IsUnique();
        entity.HasIndex(n => new { n.RecipientId, n.CreatedAt, n.Id }).IsDescending(false, true, false)
            .HasDatabaseName("notifications_inbox_idx");
    }
}
