using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class QuotaReservationItemConfiguration : IEntityTypeConfiguration<QuotaReservationItem>
{
    public void Configure(EntityTypeBuilder<QuotaReservationItem> entity)
    {
        entity.ToTable("quota_reservation_items", table =>
        {
            table.HasCheckConstraint("quota_reservation_items_check_1", "reserved_tokens >= 0");
        });
        entity.HasKey(x => new { x.ReservationId, x.BucketId });
        entity.HasOne<QuotaReservation>().WithMany().HasForeignKey(x => x.ReservationId)
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasOne<QuotaBucket>().WithMany().HasForeignKey(x => x.BucketId)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasIndex(x => x.BucketId).HasDatabaseName("quota_items_bucket_idx");
    }
}
