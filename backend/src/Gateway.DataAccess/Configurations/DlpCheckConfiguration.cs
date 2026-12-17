using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class DlpCheckConfiguration : IEntityTypeConfiguration<DlpCheck>
{
    public void Configure(EntityTypeBuilder<DlpCheck> entity)
    {
        entity.ToTable("dlp_checks", table =>
        {
            table.HasCheckConstraint("dlp_checks_check_1", "status IN ('done','failed')");
            table.HasCheckConstraint("dlp_checks_check_2", "payload_sha256 ~ '^[0-9a-f]{64}$'");
            table.HasCheckConstraint("dlp_checks_check_3", "replacement_count >= 0");
            table.HasCheckConstraint("dlp_checks_check_4", "status <> 'done' OR payload_sha256 IS NOT NULL");
            table.HasCheckConstraint("dlp_checks_check_5", "status <> 'failed' OR error_code IS NOT NULL");
        });
        entity.HasKey(x => new { x.RequestId, x.CheckId });
        entity.Property(x => x.ReplacementCount).HasDefaultValueSql("0");
        entity.Property(x => x.TriggeredRuleIds).HasDefaultValueSql("'{}'");
        entity.Property(x => x.EntityCounts).HasColumnType("jsonb").HasDefaultValueSql("'{}'");
        entity.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        entity.HasOne<GenerationRequest>().WithMany().HasForeignKey(x => x.RequestId)
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasOne<Model>().WithMany().HasForeignKey(x => x.ModelId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
