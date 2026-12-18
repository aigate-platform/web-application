using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class InvitationConfiguration : IEntityTypeConfiguration<Invitation>
{
    public void Configure(EntityTypeBuilder<Invitation> entity)
    {
        entity.ToTable("invitations", table =>
        {
            table.HasCheckConstraint("invitations_role_check", "role IN ('editor','viewer')");
            table.HasCheckConstraint("invitations_expiry_check", "expires_at > created_at");
        });
        entity.HasKey(i => i.Id);
        entity.Property(i => i.Id).HasDefaultValueSql("gen_random_uuid()");
        entity.Property(i => i.CreatedAt).HasDefaultValueSql("now()");
        entity.HasOne<Project>().WithMany().HasForeignKey(i => i.ProjectId).OnDelete(DeleteBehavior.Cascade);
        entity.HasOne<User>().WithMany().HasForeignKey(i => i.CreatedBy).OnDelete(DeleteBehavior.NoAction);
        entity.HasIndex(i => i.TokenDigest).IsUnique();
        entity.HasIndex(i => i.ProjectId).HasDatabaseName("invitations_project_idx");
    }
}
