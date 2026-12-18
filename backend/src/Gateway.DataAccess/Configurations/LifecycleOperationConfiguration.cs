using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class LifecycleOperationConfiguration : IEntityTypeConfiguration<LifecycleOperation>
{
    public void Configure(EntityTypeBuilder<LifecycleOperation> entity)
    {
        entity.ToTable("lifecycle_operations", table =>
        {
            table.HasCheckConstraint("lifecycle_action_check", "action IN ('hide','purge')");
            table.HasCheckConstraint("lifecycle_file_state_check", "file_state IN ('pending','completed','failed','not_needed')");
            table.HasCheckConstraint("lifecycle_ml_state_check", "ml_state IN ('pending','completed','failed','not_needed')");
            table.HasCheckConstraint("lifecycle_state_check", "state IN ('pending','processing','completed','failed')");
        });
        entity.HasKey(o => o.Id);
        entity.Property(o => o.Id).HasDefaultValueSql("gen_random_uuid()");
        entity.Property(o => o.TargetScope).HasColumnType("jsonb").HasDefaultValueSql("'{}'");
        entity.Property(o => o.FileState).HasDefaultValueSql("'pending'");
        entity.Property(o => o.MlState).HasDefaultValueSql("'pending'");
        entity.Property(o => o.CreatedAt).HasDefaultValueSql("now()");
        entity.HasIndex(o => o.DeadlineAt).HasDatabaseName("lifecycle_pending_idx")
            .HasFilter("state IN ('pending','processing')");
    }
}
