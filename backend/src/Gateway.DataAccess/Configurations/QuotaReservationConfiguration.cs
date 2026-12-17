using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class QuotaReservationConfiguration : IEntityTypeConfiguration<QuotaReservation>
{
    public void Configure(EntityTypeBuilder<QuotaReservation> entity)
    {
        entity.ToTable("quota_reservations", table =>
        {
            table.HasCheckConstraint("quota_reservations_check_1", "input_estimate >= 0");
            table.HasCheckConstraint("quota_reservations_check_2", "output_estimate >= 0");
            table.HasCheckConstraint("quota_reservations_check_3", "state IN ('active','settled','released')");
            table.HasCheckConstraint("quota_reservations_check_4", "(state = 'active') = (closed_at IS NULL)");
        });
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        entity.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        entity.HasOne<RequestAccounting>().WithMany().HasForeignKey(x => x.RequestId)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<Model>().WithMany().HasForeignKey(x => x.ModelId)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasIndex(x => x.RequestId).IsUnique();
    }
}
