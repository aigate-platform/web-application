using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class IncidentConfiguration : IEntityTypeConfiguration<Incident>
{
    public void Configure(EntityTypeBuilder<Incident> entity)
    {
        entity.ToTable("incidents", table =>
        {
            table.HasCheckConstraint("incidents_kind_check", "kind IN ('dlp_detection','technical_error')");
            table.HasCheckConstraint("incidents_replacements_check", "replacement_count >= 0");
        });
        entity.HasKey(i => i.Id);
        entity.Property(i => i.Id).HasDefaultValueSql("gen_random_uuid()");
        entity.Property(i => i.ReplacementCount).HasDefaultValueSql("0");
        entity.Property(i => i.RuleIds).HasDefaultValueSql("'{}'");
        entity.Property(i => i.CreatedAt).HasDefaultValueSql("now()");
        entity.HasOne<GenerationRequest>().WithMany().HasForeignKey(i => i.RequestId).OnDelete(DeleteBehavior.Cascade);
        entity.HasOne<User>().WithMany().HasForeignKey(i => i.ActorId).OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<Model>().WithMany().HasForeignKey(i => i.ModelId).OnDelete(DeleteBehavior.NoAction);
        entity.HasIndex(i => new { i.RequestId, i.Kind, i.EventKey }).IsUnique();
        entity.HasIndex(i => i.RequestId).IsUnique().HasFilter("kind = 'dlp_detection'").HasDatabaseName("incidents_one_detection");
        entity.HasIndex(i => new { i.CreatedAt, i.Id }).IsDescending(true, false);
        entity.HasIndex(i => new { i.ActorId, i.ModelId, i.CreatedAt }).IsDescending(false, false, true);
        entity.HasIndex(i => i.RuleIds).HasMethod("gin");
        entity.HasIndex(i => i.ExpiresAt);
    }
}
