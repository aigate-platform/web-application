using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class GenerationRequestConfiguration : IEntityTypeConfiguration<GenerationRequest>
{
    public void Configure(EntityTypeBuilder<GenerationRequest> entity)
    {
        entity.ToTable("requests", table =>
        {
            table.HasCheckConstraint("requests_check_1", "status IN ('queued','processing','completed','failed')");
            table.HasCheckConstraint("requests_check_2", "stage IN ('preparing','extracting','retrieving','compressing','masking','checking_quota','generating','restoring')");
            table.HasCheckConstraint("requests_check_3", "selection_mode IN ('auto','manual')");
            table.HasCheckConstraint("requests_check_4", "delivery IN ('not_sent','attempted_unknown','provider_responded')");
            table.HasCheckConstraint("requests_check_5", "(selection_mode = 'manual') = (selected_model_id IS NOT NULL)");
            table.HasCheckConstraint("requests_check_6", "(dispatch_id IS NULL) = (dispatch_at IS NULL)");
            table.HasCheckConstraint("requests_check_7", "(dispatch_id IS NULL) = (dispatch_check_id IS NULL)");
            table.HasCheckConstraint("requests_check_8", "delivery IS NULL OR dispatch_id IS NOT NULL");
            table.HasCheckConstraint("requests_check_9", "status <> 'completed' OR dispatch_id IS NOT NULL");
            table.HasCheckConstraint("requests_check_10", "status <> 'failed' OR error_code IS NOT NULL");
        });
        entity.HasKey(x => x.Id);
        entity.HasAlternateKey(x => new { x.Id, x.ChatId });
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.Property(x => x.SelectedSkillIds).HasDefaultValueSql("'{}'");
        entity.Property(x => x.ProcessingConfig).HasColumnType("jsonb");
        entity.Property(x => x.Warnings).HasColumnType("jsonb").HasDefaultValueSql("'[]'");
        entity.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
        entity.HasOne<RequestAccounting>().WithMany().HasForeignKey(x => x.Id)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<Chat>().WithMany().HasForeignKey(x => x.ChatId)
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasOne<Model>().WithMany().HasForeignKey(x => x.SelectedModelId)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasIndex(x => x.ExecutionId).IsUnique();
        entity.HasIndex(x => x.DispatchId).IsUnique();
        entity.HasIndex(x => x.ChatId, "requests_one_active_chat").HasDatabaseName("requests_one_active_chat").IsUnique().HasFilter("status IN ('queued','processing')");
        entity.HasIndex(x => x.ChatId).HasDatabaseName("requests_chat_idx");
        entity.HasIndex(x => x.DeadlineAt).HasDatabaseName("requests_deadline_idx").HasFilter("status IN ('queued','processing')");
    }
}
