using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class RequestPayloadConfiguration : IEntityTypeConfiguration<RequestPayload>
{
    public void Configure(EntityTypeBuilder<RequestPayload> entity)
    {
        entity.ToTable("request_payloads");
        entity.HasKey(p => new { p.RequestId, p.CheckId });
        entity.HasOne<DlpCheck>().WithOne()
            .HasForeignKey<RequestPayload>(p => new { p.RequestId, p.CheckId })
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasIndex(p => p.ExpiresAt).HasDatabaseName("payloads_expiry_idx");
    }
}
