using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gateway.DataAccess.Contexts;

public sealed class GatewayDbContext(DbContextOptions<GatewayDbContext> options) : DbContext(options)
{
    public const string Schema = "backend";

    public DbSet<User> Users => Set<User>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<GatewaySettings> GatewaySettings => Set<GatewaySettings>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<Chat> Chats => Set<Chat>();
    public DbSet<Model> Models => Set<Model>();
    public DbSet<RequestAccounting> RequestAccounting => Set<RequestAccounting>();
    public DbSet<GenerationRequest> Requests => Set<GenerationRequest>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<FileAccessRevocation> FileAccessRevocations => Set<FileAccessRevocation>();
    public DbSet<RequestFile> RequestFiles => Set<RequestFile>();
    public DbSet<RequestSource> RequestSources => Set<RequestSource>();
    public DbSet<QuotaLimit> QuotaLimits => Set<QuotaLimit>();
    public DbSet<QuotaBucket> QuotaBuckets => Set<QuotaBucket>();
    public DbSet<QuotaReservation> QuotaReservations => Set<QuotaReservation>();
    public DbSet<QuotaReservationItem> QuotaReservationItems => Set<QuotaReservationItem>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<DlpCheck> DlpChecks => Set<DlpCheck>();
    public DbSet<RequestPayload> RequestPayloads => Set<RequestPayload>();
    public DbSet<LifecycleOperation> LifecycleOperations => Set<LifecycleOperation>();
    public DbSet<AccessGate> AccessGates => Set<AccessGate>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        UpdateConfigurationVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        UpdateConfigurationVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void UpdateConfigurationVersions()
    {
        // Availability observations are tied to the current version and do not change configuration.
        foreach (var entry in ChangeTracker.Entries<Model>().Where(e => e.State == EntityState.Modified))
        {
            if (!entry.Properties.Any(p => p.IsModified && p.Metadata.Name is not
                (nameof(Entities.Model.Available) or nameof(Entities.Model.AvailabilityCheckedAt) or nameof(Entities.Model.UpdatedAt)))) continue;
            entry.Entity.ConfigVersion = checked(entry.Property(m => m.ConfigVersion).OriginalValue + 1);
            entry.Entity.UpdatedAt = DateTime.UtcNow;
        }

        foreach (var entry in ChangeTracker.Entries<GatewaySettings>().Where(e => e.State == EntityState.Modified))
        {
            entry.Entity.ConfigVersion = entry.Property(s => s.ConfigVersion).OriginalValue + 1;
            entry.Entity.UpdatedAt = DateTime.UtcNow;
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(GatewayDbContext).Assembly);
    }

    public static void Configure(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, postgres =>
                postgres.MigrationsHistoryTable("__EFMigrationsHistory", Schema))
            .UseSnakeCaseNamingConvention();
}
