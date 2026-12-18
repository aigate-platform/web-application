using Gateway.DataAccess.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Gateway.DataAccess.Contexts;

public sealed class GatewayDbContextFactory : IDesignTimeDbContextFactory<GatewayDbContext>
{
    public GatewayDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
        var database = configuration.GetSection("Database").Get<PostgresSettings>() ?? new();
        var connection = new NpgsqlConnectionStringBuilder(database.CreateConnectionString())
        {
            Username = configuration["GATEWAY_MIGRATION_USER"] ?? "postgres",
            Password = configuration["GATEWAY_MIGRATION_PASSWORD"],
            Options = "-c role=gateway_backend_owner"
        };
        var options = new DbContextOptionsBuilder<GatewayDbContext>();
        GatewayDbContext.Configure(options, connection.ConnectionString);
        return new GatewayDbContext(options.Options);
    }
}
