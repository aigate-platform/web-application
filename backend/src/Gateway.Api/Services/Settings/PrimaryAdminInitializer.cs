using System.Security.Cryptography;
using Gateway.Api.Auth;
using Gateway.DataAccess.Contexts;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Services.Settings;

internal static class PrimaryAdminInitializer
{
    internal static async Task<string?> InitializeAsync(GatewayDbContext owner)
    {
        if (await owner.Users.AnyAsync(u => u.IsPrimaryAdmin))
            return null;

        var password = RandomNumberGenerator.GetString(
            "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", 20);
        var hash = HashPassword(password);
        // Concurrent initializers must never replace the winner's credentials.
        var rows = await owner.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO backend.users (login, display_name, password_hash, role, is_primary_admin, must_change_password)
            VALUES ('admin', 'Administrator', {hash}, 'administrator', true, true)
            ON CONFLICT (is_primary_admin) WHERE is_primary_admin DO NOTHING
            """);
        return rows == 1 ? password : null;
    }

    internal static string HashPassword(string password) => ArgonPasswordHasher.Create(password);
}
