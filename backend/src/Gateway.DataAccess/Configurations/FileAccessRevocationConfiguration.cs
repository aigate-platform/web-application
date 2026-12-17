using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class FileAccessRevocationConfiguration : IEntityTypeConfiguration<FileAccessRevocation>
{
    public void Configure(EntityTypeBuilder<FileAccessRevocation> entity)
    {
        entity.ToTable("file_access_revocations");
        entity.HasKey(r => r.Id);
        entity.Property(r => r.Id).HasDefaultValueSql("gen_random_uuid()");
        entity.Property(r => r.RevokedAt).HasDefaultValueSql("now()");
        entity.HasIndex(r => new { r.FileId, r.ChatId }).IsUnique().AreNullsDistinct(false);
    }
}
