using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> entity)
    {
        entity.ToTable("users", table =>
        {
            table.HasCheckConstraint("users_role_check", "role IN ('user','moderator','administrator')");
            table.HasCheckConstraint("users_primary_check", "NOT is_primary_admin OR (role = 'administrator' AND blocked_at IS NULL AND deleted_at IS NULL)");
            table.HasCheckConstraint("users_tombstone_check", "(deleted_at IS NULL AND login IS NOT NULL AND password_hash IS NOT NULL) OR (deleted_at IS NOT NULL AND login IS NULL AND password_hash IS NULL AND blocked_at IS NULL)");
        });
        entity.HasKey(user => user.Id);
        entity.Property(user => user.Id).HasDefaultValueSql("gen_random_uuid()");
        entity.Property(user => user.IsPrimaryAdmin).HasDefaultValue(false);
        entity.Property(user => user.MustChangePassword).HasDefaultValue(true);
        entity.Property(user => user.CreatedAt).HasDefaultValueSql("now()");
        entity.Property(user => user.UpdatedAt).HasDefaultValueSql("now()");
        entity.HasIndex(user => user.IsPrimaryAdmin).HasDatabaseName("users_primary_uq")
            .IsUnique().HasFilter("is_primary_admin");
    }
}
