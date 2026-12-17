using DotNet.Testcontainers.Builders;
using Gateway.DataAccess.Contexts;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed class PostgresFixture : IAsyncLifetime
{
    private const string RuntimePassword = "test-runtime-only";
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithUsername("postgres")
        .WithDatabase("gateway")
        .WithEnvironment("GATEWAY_BACKEND_PASSWORD", RuntimePassword)
        .WithResourceMapping(FilePath.Of(Path.Combine(AppContext.BaseDirectory, "00_backend_bootstrap.sql")),
            DirectoryPath.Of("/docker-entrypoint-initdb.d/"))
        .Build();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var owner = OpenContext(owner: true);
        await owner.Database.MigrateAsync();
    }

    public GatewayDbContext OpenContext(bool owner = false)
    {
        var connection = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString());
        if (owner)
        {
            connection.Options = "-c role=gateway_backend_owner";
        }
        else
        {
            connection.Username = "gateway_backend";
            connection.Password = RuntimePassword;
        }

        var options = new DbContextOptionsBuilder<GatewayDbContext>();
        GatewayDbContext.Configure(options, connection.ConnectionString);
        return new GatewayDbContext(options.Options);
    }

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();
}
