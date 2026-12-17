using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> entity)
    {
        entity.ToTable("messages", table =>
        {
            table.HasCheckConstraint("messages_check_1", "role IN ('user','assistant')");
            table.HasCheckConstraint("messages_check_2", "index_status IN ('not_started','queued','processing','indexed','failed')");
            table.HasCheckConstraint("messages_check_3", "(role = 'user' AND author_id IS NOT NULL AND author_label IS NOT NULL AND model_id IS NULL) OR (role = 'assistant' AND author_id IS NULL AND model_id IS NOT NULL)");
        });
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        entity.Property(x => x.Version).HasDefaultValueSql("'v1'");
        entity.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        entity.Property(x => x.IndexStatus).HasDefaultValueSql("'not_started'");
        entity.HasOne<User>().WithMany().HasForeignKey(x => x.AuthorId)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<Model>().WithMany().HasForeignKey(x => x.ModelId)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<GenerationRequest>().WithMany().HasForeignKey(x => new { x.RequestId, x.ChatId }).HasPrincipalKey(x => new { x.Id, x.ChatId })
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasIndex(x => x.IndexJobId).IsUnique();
        entity.HasIndex(x => new { x.RequestId, x.Role }).IsUnique();
        entity.HasIndex(x => new { x.ChatId, x.CreatedAt, x.Id }).HasDatabaseName("messages_history_idx");
        entity.HasIndex(x => x.IndexDeadlineAt).HasDatabaseName("messages_index_deadline_idx").HasFilter("index_status IN ('queued','processing')");
    }
}
