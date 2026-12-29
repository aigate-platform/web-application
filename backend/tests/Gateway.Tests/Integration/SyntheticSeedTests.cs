using Gateway.QaSeed;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed class SyntheticSeedTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task SeedLoadsFixtureOnceAndPreservesCredentialsAndTimestamps()
    {
        await using var owner = postgres.OpenContext(owner: true);
        Assert.True(await SyntheticSeed.ApplyAsync(owner));
        await using var db = postgres.OpenContext();
        var user = await db.Users.SingleAsync(u => u.Login == "qa_user");
        Assert.False(user.MustChangePassword);
        Assert.StartsWith("$argon2id$", user.PasswordHash);
        Assert.True(await db.Users.AnyAsync(u => u.Login == "qa_first" && u.MustChangePassword));
        Assert.Equal("qa_primary", (await db.Users.SingleAsync(u => u.IsPrimaryAdmin)).Login);
        Assert.NotNull((await db.Users.SingleAsync(u => u.Login == "qa_blocked")).BlockedAt);
        var now = DateTime.UtcNow;
        Assert.Equal(1, await db.Invitations.CountAsync(i => i.RevokedAt == null && i.ExpiresAt > now));
        Assert.Equal(400L, await db.RequestAccounting.Where(r => r.ActorId == user.Id).SumAsync(r => r.ChargedTokens));
        Assert.Equal(120L, await db.RequestAccounting.Where(r => r.ActorId != user.Id).SumAsync(r => r.ChargedTokens));
        Assert.Null((await db.Requests.SingleAsync(r => r.Status == "failed")).Delivery);
        Assert.Equal(3, await db.DlpChecks.CountAsync());
        await using var second = postgres.OpenContext(owner: true);
        Assert.False(await SyntheticSeed.ApplyAsync(second));
        var unchanged = await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
        Assert.Equal(user.PasswordHash, unchanged.PasswordHash);
        Assert.Equal(user.CreatedAt, unchanged.CreatedAt);
        Assert.Equal(9, await db.Users.CountAsync());
    }
}
