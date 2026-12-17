using System.ComponentModel.DataAnnotations;
using Npgsql;

namespace Gateway.DataAccess.Settings;

public sealed class PostgresSettings
{
    [Required] public string Host { get; init; } = "127.0.0.1";
    [Range(1, 65535)] public int Port { get; init; } = 5435;
    [Required] public string Name { get; init; } = "gateway";
    [Required] public string User { get; init; } = "gateway_backend";
    [Required] public string Password { get; init; } = "";

    public string CreateConnectionString() => new NpgsqlConnectionStringBuilder
    {
        Host = Host,
        Port = Port,
        Database = Name,
        Username = User,
        Password = Password,
        Timeout = 3,
        CommandTimeout = 10
    }.ConnectionString;
}
