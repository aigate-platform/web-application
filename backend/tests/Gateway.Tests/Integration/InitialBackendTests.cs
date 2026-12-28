using System.Text.Json;
using Gateway.Api.Services.Settings;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed class InitialBackendTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task ReapplyingMigrationAndSeedPreservesEditedSettings()
    {
        await using var db = postgres.OpenContext();
        Assert.True(await new SettingsInitializer(db).InitializeAsync(default));
        var settings = await db.GatewaySettings.SingleAsync();
        Assert.Equal(1, settings.ConfigVersion);
        Assert.False(string.IsNullOrWhiteSpace(settings.SystemPrompt));
        Assert.Equal(20_000_000_000L, settings.LibraryLimitBytes);
        Assert.Equal(10_000_000L, settings.MaxFileBytes);
        Assert.Equal(10, settings.MaxAttachments);
        using var compression = JsonDocument.Parse(settings.Compression);
        Assert.True(compression.RootElement.GetProperty("enabled").GetBoolean());
        Assert.Equal("gentle", compression.RootElement.GetProperty("mode").GetString());
        Assert.Equal("lite", settings.CavemanMode);
        Assert.Equal(30 * 86_400L, settings.ChatRetentionSeconds);
        Assert.Equal(90 * 86_400L, settings.IncidentRetentionSeconds);
        Assert.Equal(90 * 86_400L, settings.ContextRetentionSeconds);
        Assert.Equal(180 * 86_400L, settings.AuditRetentionSeconds);
        Assert.Equal("UTC", settings.QuotaTimezone);
        Assert.Equal(new[] { 20, 10 }, settings.QuotaWarningPercentages);

        await using var other = postgres.OpenContext();
        var stale = await other.GatewaySettings.SingleAsync();
        settings.MaxAttachments = 3;
        await db.SaveChangesAsync();
        stale.MaxAttachments = 5;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => other.SaveChangesAsync());

        await using var owner = postgres.OpenContext(owner: true);
        await owner.Database.MigrateAsync();
        Assert.Empty(await owner.Database.GetPendingMigrationsAsync());
        await using var fresh = postgres.OpenContext();
        Assert.False(await new SettingsInitializer(fresh).InitializeAsync(default));
        var saved = await fresh.GatewaySettings.SingleAsync();
        Assert.Equal(3, saved.MaxAttachments);
        Assert.Equal(2, saved.ConfigVersion);
    }

    [Fact]
    public async Task AccessGateHasExactlyOneProtectedRow()
    {
        await using var db = postgres.OpenContext();
        Assert.True((await db.AccessGates.SingleAsync()).Singleton);
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("INSERT INTO backend.access_gate DEFAULT VALUES"));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
        var delete = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("DELETE FROM backend.access_gate"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, delete.SqlState);
    }

    [Fact]
    public async Task ActiveLoginIsUniqueIgnoringCase()
    {
        await using var db = postgres.OpenContext();
        db.Users.Add(new User { Login = "Alice", DisplayName = "Alice", PasswordHash = "test", Role = "user" });
        await db.SaveChangesAsync();
        db.Users.Add(new User { Login = "alice", DisplayName = "Other", PasswordHash = "test", Role = "user" });
        var duplicate = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal("users_login_uq", Assert.IsType<PostgresException>(duplicate.InnerException).ConstraintName);
    }

    [Fact]
    public async Task RuntimeCannotCreateOrBlockPrimaryAdmin()
    {
        await using var db = postgres.OpenContext();
        const string insert = """
            INSERT INTO backend.users(login, display_name, password_hash, role, is_primary_admin)
            VALUES ('admin', 'Admin', 'test', 'administrator', true)
            """;
        var denied = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(insert));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
        await using var owner = postgres.OpenContext(owner: true);
        var password = await PrimaryAdminInitializer.InitializeAsync(owner);
        Assert.NotNull(password);
        Assert.Equal(20, password.Length);
        var first = await owner.Users.AsNoTracking().SingleAsync(u => u.IsPrimaryAdmin);
        Assert.Equal("administrator", first.Role);
        Assert.True(first.MustChangePassword);
        Assert.StartsWith("$argon2id$v=19$", first.PasswordHash);
        Assert.Null(await PrimaryAdminInitializer.InitializeAsync(owner));
        var second = await owner.Users.AsNoTracking().SingleAsync(u => u.IsPrimaryAdmin);
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(first.PasswordHash, second.PasswordHash);
        var changed = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("UPDATE backend.users SET is_primary_admin = false WHERE is_primary_admin"));
        Assert.Equal(PostgresErrorCodes.RaiseException, changed.SqlState);
        var blocked = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("UPDATE backend.users SET blocked_at = now() WHERE is_primary_admin"));
        Assert.Equal(PostgresErrorCodes.RaiseException, blocked.SqlState);
        var demoted = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("UPDATE backend.users SET role = 'user' WHERE is_primary_admin"));
        Assert.Equal(PostgresErrorCodes.RaiseException, demoted.SqlState);
        var deleted = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("DELETE FROM backend.users WHERE is_primary_admin"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, deleted.SqlState);
    }

    [Fact]
    public async Task RuntimeCannotChangeMigrationHistoryOrUsePublicSchema()
    {
        await using var db = postgres.OpenContext();
        var canUsePublic = await db.Database
            .SqlQuery<bool>($"""SELECT has_schema_privilege(current_user, 'public', 'USAGE') AS "Value" """)
            .SingleAsync();
        Assert.False(canUsePublic);
        var denied = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlRawAsync("""DELETE FROM backend."__EFMigrationsHistory" WHERE false"""));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
    }

    [Fact]
    public async Task RuntimeCannotPromoteAnExistingAccountToPrimary()
    {
        await using var db = postgres.OpenContext();
        var account = new User
        {
            Login = "regular-admin", DisplayName = "Admin", PasswordHash = "test", Role = "administrator"
        };
        db.Users.Add(account);
        await db.SaveChangesAsync();
        var denied = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE backend.users SET is_primary_admin = true WHERE id = {account.Id}"));
        Assert.Equal(PostgresErrorCodes.RaiseException, denied.SqlState);
        Assert.False(await db.Users.AsNoTracking().Where(u => u.Id == account.Id)
            .Select(u => u.IsPrimaryAdmin).SingleAsync());
    }
}
