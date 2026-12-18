using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class ChatConfiguration : IEntityTypeConfiguration<Chat>
{
    public void Configure(EntityTypeBuilder<Chat> entity)
    {
        entity.ToTable("chats", table =>
        {
            table.HasCheckConstraint("chats_check_1", "(project_id IS NULL) <> (personal_owner_id IS NULL)");
            table.HasCheckConstraint("chats_check_2", "(deleted_at IS NULL AND purge_after IS NULL AND deleted_by IS NULL) OR (deleted_at IS NOT NULL AND purge_after >= deleted_at AND purge_after IS NOT NULL AND deleted_by IS NOT NULL)");
        });
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        entity.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        entity.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
        entity.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<User>().WithMany().HasForeignKey(x => x.PersonalOwnerId)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedBy)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<User>().WithMany().HasForeignKey(x => x.DeletedBy)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasIndex(x => new { x.PersonalOwnerId, x.UpdatedAt, x.Id }).HasDatabaseName("chats_personal_idx").IsDescending(false, true, false).HasFilter("deleted_at IS NULL");
        entity.HasIndex(x => new { x.ProjectId, x.UpdatedAt, x.Id }).HasDatabaseName("chats_project_idx").IsDescending(false, true, false).HasFilter("deleted_at IS NULL");
        entity.HasIndex(x => x.PurgeAfter).HasDatabaseName("chats_purge_idx").HasFilter("deleted_at IS NOT NULL");
    }
}
