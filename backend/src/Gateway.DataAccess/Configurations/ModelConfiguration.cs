using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class ModelConfiguration : IEntityTypeConfiguration<Model>
{
    public void Configure(EntityTypeBuilder<Model> entity)
    {
        entity.ToTable("models", table =>
        {
            table.HasCheckConstraint("models_check_1", "char_length(btrim(provider)) BETWEEN 1 AND 128");
            table.HasCheckConstraint("models_check_2", "deployment_type IN ('external','local')");
            table.HasCheckConstraint("models_check_3", "char_length(btrim(tokenizer_profile)) BETWEEN 1 AND 128");
            table.HasCheckConstraint("models_check_4", "context_window > 0");
            table.HasCheckConstraint("models_check_5", "max_input_tokens > 0");
            table.HasCheckConstraint("models_check_6", "max_output_tokens > 0");
            table.HasCheckConstraint("models_check_7", "price_rub_per_token >= 0 AND price_rub_per_token <= 1000000");
            table.HasCheckConstraint("models_check_8", "jsonb_typeof(generation_parameters) = 'object'");
            table.HasCheckConstraint("models_check_9", "config_version > 0");
            table.HasCheckConstraint("models_check_10", "(api_key_ciphertext IS NULL) = (api_key_key_version IS NULL)");
            table.HasCheckConstraint("models_check_11", "deployment_type = 'local' OR api_key_ciphertext IS NOT NULL");
            table.HasCheckConstraint("models_check_12", "max_input_tokens <= context_window AND max_output_tokens <= context_window");
        });
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        entity.Property(x => x.Enabled).HasDefaultValueSql("true").HasSentinel(true);
        entity.Property(x => x.Available).HasDefaultValueSql("false");
        entity.Property(x => x.PriceRubPerToken).HasPrecision(15, 8);
        entity.Property(x => x.GenerationParameters).HasColumnType("jsonb").HasDefaultValueSql("'{}'");
        entity.Property(x => x.ConfigVersion).HasDefaultValueSql("1").IsConcurrencyToken();
        entity.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        entity.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
    }
}
