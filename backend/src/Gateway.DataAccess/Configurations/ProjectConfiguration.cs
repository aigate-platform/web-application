using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> entity)
    {
        entity.ToTable("projects", table =>
        {
            table.HasCheckConstraint("projects_check_1", "deleted_at IS NULL OR deleted_by IS NOT NULL");
        });
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        entity.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        entity.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
        entity.HasOne<User>().WithMany().HasForeignKey(x => x.OwnerId)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<User>().WithMany().HasForeignKey(x => x.DeletedBy)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasIndex(x => x.OwnerId).HasDatabaseName("projects_owner_idx").HasFilter("deleted_at IS NULL");
    }
}
