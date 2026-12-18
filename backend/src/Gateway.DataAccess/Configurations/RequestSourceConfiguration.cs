using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class RequestSourceConfiguration : IEntityTypeConfiguration<RequestSource>
{
    public void Configure(EntityTypeBuilder<RequestSource> entity)
    {
        entity.ToTable("request_sources", table =>
        {
            table.HasCheckConstraint("request_sources_check_1", "ordinal >= 0");
            table.HasCheckConstraint("request_sources_check_2", "source_kind IN ('message','file')");
        });
        entity.HasKey(x => new { x.RequestId, x.Ordinal });
        entity.Property(x => x.Locator).HasColumnType("jsonb");
        entity.HasOne<GenerationRequest>().WithMany().HasForeignKey(x => x.RequestId)
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasIndex(x => new { x.SourceKind, x.SourceId }).HasDatabaseName("request_sources_reverse_idx");
    }
}
