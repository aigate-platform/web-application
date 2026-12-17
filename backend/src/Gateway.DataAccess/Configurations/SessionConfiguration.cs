using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class SessionConfiguration : IEntityTypeConfiguration<Session>
{
    public void Configure(EntityTypeBuilder<Session> entity)
    {
        entity.ToTable("sessions", table =>
            table.HasCheckConstraint("sessions_expiry_check", "expires_at > created_at"));
        entity.HasKey(s => s.Id);
        entity.Property(s => s.Id).HasDefaultValueSql("gen_random_uuid()");
        entity.Property(s => s.CreatedAt).HasDefaultValueSql("now()");
        entity.HasOne(s => s.User).WithMany().HasForeignKey(s => s.UserId)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasIndex(s => s.TokenDigest).IsUnique().HasDatabaseName("sessions_token_digest_key");
        entity.HasIndex(s => s.UserId).HasFilter("revoked_at IS NULL").HasDatabaseName("sessions_user_idx");
        entity.HasIndex(s => s.ExpiresAt).HasDatabaseName("sessions_expiry_idx");
    }
}
