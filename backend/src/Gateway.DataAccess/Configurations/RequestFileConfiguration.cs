using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class RequestFileConfiguration : IEntityTypeConfiguration<RequestFile>
{
    public void Configure(EntityTypeBuilder<RequestFile> entity)
    {
        entity.ToTable("request_files", table =>
        {
            table.HasCheckConstraint("request_files_check_1", "ordinal >= 0");
        });
        entity.HasKey(x => new { x.RequestId, x.FileId });
        entity.HasOne<GenerationRequest>().WithMany().HasForeignKey(x => x.RequestId)
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasIndex(x => new { x.RequestId, x.Ordinal }).IsUnique();
        entity.HasIndex(x => x.FileId).HasDatabaseName("request_files_file_idx");
    }
}
