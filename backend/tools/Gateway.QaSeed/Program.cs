using Gateway.DataAccess.Contexts;
using Gateway.QaSeed;
using Microsoft.EntityFrameworkCore;
using Npgsql;

if (args is ["--check"])
{
    using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "seed-data.json")));
    var offline = new DbContextOptionsBuilder<GatewayDbContext>();
    GatewayDbContext.Configure(offline, "Host=127.0.0.1;Database=gateway_lk14");
    using var preview = new GatewayDbContext(offline.Options);
    var now = DateTime.UtcNow;
    SyntheticSeed.AddRows(preview, json.RootElement, now);
    // Resolve all non-null foreign keys against the fixture, without a live database.
    var entries = preview.ChangeTracker.Entries().ToArray();
    foreach (var row in entries)
    foreach (var fk in row.Metadata.GetForeignKeys())
    {
        var values = fk.Properties.Select(p => row.Property(p.Name).CurrentValue).ToArray();
        if (values.Contains(null)) continue;
        if (!entries.Any(parent => parent.Metadata == fk.PrincipalEntityType &&
            fk.PrincipalKey.Properties.Select(p => parent.Property(p.Name).CurrentValue).SequenceEqual(values)))
            throw new InvalidDataException($"Missing {fk.PrincipalEntityType.Name} for {row.Metadata.Name}.");
    }
    var usage = preview.RequestAccounting.Local;
    if (preview.Users.Local.Count != 9 || preview.Users.Local.Count(u => u.IsPrimaryAdmin) != 1 ||
        preview.Invitations.Local.Count(i => i.RevokedAt == null && i.ExpiresAt > now) != 1 ||
        preview.DlpChecks.Local.Count != 3 || preview.Messages.Local.Count != 7 ||
        usage.Sum(r => r.ChargedTokens) != 520 || usage.Count(r => r.UsageKind == "unknown") != 1)
        throw new InvalidDataException("LK-14A fixture mismatch.");
    Console.WriteLine($"LK-14 offline: {preview.ChangeTracker.Entries().Count()} entities, 520 charged tokens.");
    return;
}

if (args is not [var port] || !ushort.TryParse(port, out var number) || number == 0)
    throw new ArgumentException("Use Seed-Qa.ps1 from the repository root.");

var connection = new NpgsqlConnectionStringBuilder
{
    Host = "127.0.0.1", Port = number, Database = "gateway_lk14", Username = "postgres",
    Password = Environment.GetEnvironmentVariable("LK14_PASSWORD") ?? throw new InvalidOperationException(),
    Options = "-c role=gateway_backend_owner"
};
var options = new DbContextOptionsBuilder<GatewayDbContext>();
GatewayDbContext.Configure(options, connection.ConnectionString);
await using var db = new GatewayDbContext(options.Options);
await db.Database.MigrateAsync();
var created = await SyntheticSeed.ApplyAsync(db);
Console.WriteLine(created ? "LK-14: loaded." : "LK-14: already loaded. No changes made.");
Console.WriteLine($"Users: {await db.Users.CountAsync()}, messages: {await db.Messages.CountAsync()}, charged tokens: {await db.RequestAccounting.SumAsync(x => x.ChargedTokens)}");
