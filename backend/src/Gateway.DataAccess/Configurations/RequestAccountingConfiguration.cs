using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class RequestAccountingConfiguration : IEntityTypeConfiguration<RequestAccounting>
{
    public void Configure(EntityTypeBuilder<RequestAccounting> entity)
    {
        entity.ToTable("request_accounting", table =>
        {
            table.HasCheckConstraint("request_accounting_check_1", "status IN ('queued','processing','completed','failed')");
            table.HasCheckConstraint("request_accounting_check_2", "usage_kind IN ('actual','estimated','unknown')");
            table.HasCheckConstraint("request_accounting_check_3", "input_tokens >= 0");
            table.HasCheckConstraint("request_accounting_check_4", "output_tokens >= 0");
            table.HasCheckConstraint("request_accounting_check_5", "charged_tokens >= 0");
            table.HasCheckConstraint("request_accounting_check_6", "(status IN ('completed','failed')) = (finished_at IS NOT NULL)");
            table.HasCheckConstraint("request_accounting_check_7", "usage_kind = 'unknown' OR (input_tokens IS NOT NULL AND output_tokens IS NOT NULL)");
            table.HasCheckConstraint("request_accounting_check_8", "status <> 'completed' OR (model_id IS NOT NULL AND usage_kind <> 'unknown' AND charged_tokens = input_tokens + output_tokens)");
            table.HasCheckConstraint("request_accounting_check_9", "status = 'completed' OR charged_tokens = 0");
        });
        entity.HasKey(x => x.RequestId);
        entity.Property(x => x.RequestId).HasDefaultValueSql("gen_random_uuid()");
        entity.Property(x => x.Attempted).HasDefaultValueSql("false");
        entity.Property(x => x.UsageKind).HasDefaultValueSql("'unknown'");
        entity.Property(x => x.ChargedTokens).HasDefaultValueSql("0");
        entity.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<Model>().WithMany().HasForeignKey(x => x.ModelId)
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasIndex(x => new { x.ActorId, x.IdempotencyDigest }).IsUnique();
        entity.HasIndex(x => new { x.ActorId, x.AcceptedAt, x.ModelId }).HasDatabaseName("accounting_user_time_idx");
        entity.HasIndex(x => new { x.AcceptedAt, x.ModelId }).HasDatabaseName("accounting_time_idx");
    }
}
