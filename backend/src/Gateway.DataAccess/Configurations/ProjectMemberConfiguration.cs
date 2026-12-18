using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class ProjectMemberConfiguration : IEntityTypeConfiguration<ProjectMember>
{
    public void Configure(EntityTypeBuilder<ProjectMember> entity)
    {
        entity.ToTable("project_members", table =>
        {
            table.HasCheckConstraint("project_members_check_1", "role IN ('editor','viewer')");
        });
        entity.HasKey(x => new { x.ProjectId, x.UserId });
        entity.Property(x => x.JoinedAt).HasDefaultValueSql("now()");
        entity.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasOne<User>().WithMany().HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasIndex(x => new { x.UserId, x.ProjectId }).HasDatabaseName("project_members_user_idx");
    }
}
