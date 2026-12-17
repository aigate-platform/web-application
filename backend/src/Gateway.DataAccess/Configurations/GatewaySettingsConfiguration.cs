using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.DataAccess.Configurations;

internal sealed class GatewaySettingsConfiguration : IEntityTypeConfiguration<GatewaySettings>
{
    public void Configure(EntityTypeBuilder<GatewaySettings> entity)
    {
        entity.ToTable("settings", table =>
        {
            table.HasCheckConstraint("settings_singleton_check", "singleton");
            table.HasCheckConstraint("settings_file_limits_check", "library_limit_bytes > 0 AND max_file_bytes > 0 AND max_attachments > 0");
            table.HasCheckConstraint("settings_compression_check", "jsonb_typeof(compression) = 'object'");
            table.HasCheckConstraint("settings_caveman_check", "caveman_mode IN ('off','lite','medium','strong')");
            table.HasCheckConstraint("settings_retention_check", "chat_retention_seconds > 0 AND incident_retention_seconds > 0 AND audit_retention_seconds > 0 AND context_retention_seconds > 0");
            table.HasCheckConstraint("settings_version_check", "config_version > 0");
        });
        entity.HasKey(settings => settings.Singleton);
        entity.Property(settings => settings.Singleton).HasDefaultValueSql("true").ValueGeneratedNever();
        entity.Property(settings => settings.Compression).HasColumnType("jsonb");
        entity.Property(settings => settings.CavemanMode).HasDefaultValue("lite");
        entity.Property(settings => settings.ConfigVersion).HasDefaultValue(1L).IsConcurrencyToken();
        entity.Property(settings => settings.UpdatedAt).HasDefaultValueSql("now()");
        entity.HasOne<User>().WithMany().HasForeignKey(settings => settings.UpdatedBy)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
