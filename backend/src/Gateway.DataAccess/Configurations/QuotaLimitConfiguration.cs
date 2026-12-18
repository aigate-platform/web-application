using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class QuotaLimitConfiguration : IEntityTypeConfiguration<QuotaLimit>
{
    public void Configure(EntityTypeBuilder<QuotaLimit> entity)
    {
        entity.ToTable("quota_limits", table =>
        {
            table.HasCheckConstraint("quota_limits_check_1", "hour_limit >= 0");
            table.HasCheckConstraint("quota_limits_check_2", "day_limit >= 0");
            table.HasCheckConstraint("quota_limits_check_3", "week_limit >= 0");
        });
        entity.HasKey(x => new { x.UserId, x.ModelId });
        entity.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
        entity.HasOne<User>().WithMany().HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<Model>().WithMany().HasForeignKey(x => x.ModelId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
