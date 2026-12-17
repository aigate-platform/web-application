using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class QuotaBucketConfiguration : IEntityTypeConfiguration<QuotaBucket>
{
    public void Configure(EntityTypeBuilder<QuotaBucket> entity)
    {
        entity.ToTable("quota_buckets", table =>
        {
            table.HasCheckConstraint("quota_buckets_check_1", "period IN ('hour','day','week')");
            table.HasCheckConstraint("quota_buckets_check_2", "used_tokens >= 0");
            table.HasCheckConstraint("quota_buckets_check_3", "reserved_tokens >= 0");
            table.HasCheckConstraint("quota_buckets_check_4", "ends_at > starts_at");
        });
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        entity.Property(x => x.UsedTokens).HasDefaultValueSql("0");
        entity.Property(x => x.ReservedTokens).HasDefaultValueSql("0");
        entity.HasOne<QuotaLimit>().WithMany().HasForeignKey(x => new { x.UserId, x.ModelId })
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasIndex(x => new { x.UserId, x.ModelId, x.Period, x.StartsAt }).IsUnique();
    }
}
