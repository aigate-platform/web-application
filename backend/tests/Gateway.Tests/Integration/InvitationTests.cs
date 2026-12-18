using System.Security.Cryptography;
using System.Text;
using Gateway.Api.Services.Projects;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed class InvitationTests(PostgresFixture pg) : IClassFixture<PostgresFixture>
{
    private sealed class Factory(PostgresFixture fixture) : IDbContextFactory<GatewayDbContext>
    {
        public GatewayDbContext CreateDbContext() => fixture.OpenContext();
    }

    private readonly InvitationService invitations = new(new Factory(pg));
    private readonly Guid owner = Guid.NewGuid(), first = Guid.NewGuid(), second = Guid.NewGuid(), project = Guid.NewGuid();

    private async Task Seed()
    {
        await using var db = pg.OpenContext();
        foreach (var id in new[] { owner, first, second })
            db.Users.Add(new User { Id = id, Login = id.ToString(), DisplayName = "Test",
                PasswordHash = "test", Role = "user", MustChangePassword = false });
        db.Projects.Add(new Project { Id = project, OwnerId = owner, Title = "Project" });
        await db.SaveChangesAsync();
    }

    [Theory]
    [InlineData("editor", "viewer")]
    [InlineData("viewer", "editor")]
    public async Task ReusableInvitationNeverOverwritesAnExistingRole(string original, string alternative)
    {
        await Seed();
        var link = (await invitations.IssueAsync(owner, project, original, 3600, default))!;
        var next = (await invitations.IssueAsync(owner, project, alternative, 86400, default))!;
        var joined = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => invitations.AcceptAsync(first, link.Token, default)));
        Assert.Single(joined, m => m is { AlreadyMember: false });
        Assert.All(joined, m => Assert.Equal(original, m!.Role));
        var repeat = await invitations.AcceptAsync(first, next.Token, default);
        Assert.True(repeat!.AlreadyMember);
        Assert.Equal(original, repeat.Role);
        Assert.Equal(original, (await invitations.AcceptAsync(second, link.Token, default))!.Role);
        Assert.Equal("owner", (await invitations.AcceptAsync(owner, link.Token, default))!.Role);
        await using var db = pg.OpenContext();
        var saved = await db.Invitations.SingleAsync(i => i.Id == link.Id);
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(link.Token)), saved.TokenDigest);
        Assert.Equal(TimeSpan.FromHours(1), saved.ExpiresAt - saved.CreatedAt);
        Assert.Equal(2, await db.ProjectMembers.CountAsync(m => m.ProjectId == project));
        Assert.False(await db.ProjectMembers.AnyAsync(m => m.ProjectId == project && m.UserId == owner));
    }

    [Fact]
    public async Task OnlyOwnerCanIssueOrRevokeAndInactiveLinksGrantNoAccess()
    {
        await Seed();
        Assert.Null(await invitations.IssueAsync(first, project, "editor", 3600, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => invitations.IssueAsync(owner, project, "viewer", 60, default));
        var week = (await invitations.IssueAsync(owner, project, "editor", 604800, default))!;
        Assert.False(await invitations.RevokeAsync(first, project, week.Id, default));
        Assert.True(await invitations.RevokeAsync(owner, project, week.Id, default));
        Assert.Null(await invitations.AcceptAsync(first, week.Token, default));
        var expired = (await invitations.IssueAsync(owner, project, "viewer", 3600, default))!;
        var live = (await invitations.IssueAsync(owner, project, "editor", 86400, default))!;
        await using var db = pg.OpenContext();
        var now = DateTime.UtcNow;
        await db.Invitations.Where(i => i.Id == expired.Id).ExecuteUpdateAsync(set =>
            set.SetProperty(i => i.CreatedAt, now.AddHours(-2)).SetProperty(i => i.ExpiresAt, now.AddHours(-1)));
        Assert.Null(await invitations.AcceptAsync(first, expired.Token, default));
        await db.Users.Where(u => u.Id == first).ExecuteUpdateAsync(set => set.SetProperty(u => u.BlockedAt, now));
        Assert.Null(await invitations.AcceptAsync(first, live.Token, default));
        var row = await db.Projects.SingleAsync(p => p.Id == project);
        row.Title = "Renamed";
        row.DeletedBy = owner;
        row.DeletedAt = now;
        await db.SaveChangesAsync();
        Assert.Null(await invitations.AcceptAsync(second, live.Token, default));
        Assert.Empty(await db.ProjectMembers.Where(m => m.ProjectId == project).ToArrayAsync());
    }

    [Fact]
    public async Task DatabaseEnforcesRoleDigestAndExpiryAndCascadesProjectDeletion()
    {
        await Seed();
        var link = (await invitations.IssueAsync(owner, project, "editor", 3600, default))!;
        await invitations.AcceptAsync(first, link.Token, default);
        await using var db = pg.OpenContext();
        var saved = await db.Invitations.AsNoTracking().SingleAsync(i => i.Id == link.Id);
        async Task Reject(string role, byte[] digest, DateTime expiry, string sqlState)
        {
            db.Invitations.Add(new Invitation { Role = role, TokenDigest = digest, ProjectId = project,
                CreatedBy = owner, CreatedAt = saved.CreatedAt, ExpiresAt = expiry });
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(sqlState, Assert.IsType<PostgresException>(error.InnerException).SqlState);
            db.ChangeTracker.Clear();
        }
        await Reject("owner", [1], saved.ExpiresAt, PostgresErrorCodes.CheckViolation);
        await Reject("editor", [2], saved.CreatedAt, PostgresErrorCodes.CheckViolation);
        await Reject("editor", saved.TokenDigest, saved.ExpiresAt, PostgresErrorCodes.UniqueViolation);
        await db.Projects.Where(p => p.Id == project).ExecuteDeleteAsync();
        Assert.False(await db.Invitations.AnyAsync(i => i.ProjectId == project));
        Assert.False(await db.ProjectMembers.AnyAsync(m => m.ProjectId == project));
        Assert.True(await db.Users.AnyAsync(u => u.Id == first));
    }
}
