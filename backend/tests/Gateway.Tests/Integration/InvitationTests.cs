using System.Security.Cryptography;
using System.Text;
using Gateway.Api.Auth;
using Gateway.Api.Contracts;
using Gateway.Api.Services;
using Gateway.Api.Services.Projects;
using Gateway.Api.Services.Settings;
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

    private readonly InvitationService invitations = new(new Factory(pg), TimeProvider.System);
    private readonly Dictionary<Guid, CurrentUser> actors = [];
    private readonly Guid owner = Guid.NewGuid(), first = Guid.NewGuid(), second = Guid.NewGuid(), project = Guid.NewGuid();

    private async Task Seed()
    {
        await using var db = pg.OpenContext();
        await new SettingsInitializer(db).InitializeAsync(default);
        var tokens = new SessionTokens(RandomNumberGenerator.GetBytes(32), TimeProvider.System);
        foreach (var id in new[] { owner, first, second })
        {
            db.Users.Add(new User { Id = id, Login = id.ToString(), DisplayName = "Test",
                PasswordHash = "test", Role = "user", MustChangePassword = false });
            var session = tokens.Create(id, out _);
            session.Id = Guid.NewGuid();
            db.Sessions.Add(session);
            actors[id] = new(id, session.Id, "user", false, false);
        }
        db.Projects.Add(new Project { Id = project, OwnerId = owner, Title = "Project" });
        await db.SaveChangesAsync();
    }

    private async Task<MembershipResult> JoinAsync(Guid id, string token) =>
        Assert.IsType<ServiceResult<MembershipResult>.Success>(
            await invitations.AcceptAsync(actors[id], token, default)).Value;

    private async Task DeniedAsync(Guid id, string token, ServiceError reason) =>
        Assert.Equal(reason, Assert.IsType<ServiceResult<MembershipResult>.Failure>(
            await invitations.AcceptAsync(actors[id], token, default)).Error);

    [Theory]
    [InlineData("editor", "viewer")]
    [InlineData("viewer", "editor")]
    public async Task ReusableInvitationNeverOverwritesAnExistingRole(string original, string alternative)
    {
        await Seed();
        var link = (await invitations.IssueAsync(actors[owner], project, original, 3600, default))!;
        var next = (await invitations.IssueAsync(actors[owner], project, alternative, 86400, default))!;
        var joined = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => JoinAsync(first, link.Token)));
        Assert.Single(joined, m => m is { AlreadyMember: false });
        Assert.All(joined, m => Assert.Equal(original, m.Project.MyRole));
        var repeat = await JoinAsync(first, next.Token);
        Assert.True(repeat.AlreadyMember);
        Assert.Equal(original, repeat.Project.MyRole);
        Assert.Equal(original, (await JoinAsync(second, link.Token)).Project.MyRole);
        Assert.Equal("owner", (await JoinAsync(owner, link.Token)).Project.MyRole);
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
        Assert.Null(await invitations.IssueAsync(actors[first], project, "editor", 3600, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => invitations.IssueAsync(actors[owner], project, "viewer", 60, default));
        var week = (await invitations.IssueAsync(actors[owner], project, "editor", 604800, default))!;
        Assert.Equal(ServiceError.Forbidden, Assert.IsType<ServiceResult<bool>.Failure>(
            await invitations.RevokeAsync(actors[first], project, week.Id, default)).Error);
        Assert.True(Assert.IsType<ServiceResult<bool>.Success>(
            await invitations.RevokeAsync(actors[owner], project, week.Id, default)).Value);
        await DeniedAsync(first, week.Token, ServiceError.InvitationExpired);
        var expired = (await invitations.IssueAsync(actors[owner], project, "viewer", 3600, default))!;
        var live = (await invitations.IssueAsync(actors[owner], project, "editor", 86400, default))!;
        await using var db = pg.OpenContext();
        var now = DateTime.UtcNow;
        await db.Invitations.Where(i => i.Id == expired.Id).ExecuteUpdateAsync(set =>
            set.SetProperty(i => i.CreatedAt, now.AddHours(-2)).SetProperty(i => i.ExpiresAt, now.AddHours(-1)));
        await DeniedAsync(first, expired.Token, ServiceError.InvitationExpired);
        await db.Users.Where(u => u.Id == first).ExecuteUpdateAsync(set => set.SetProperty(u => u.BlockedAt, now));
        await DeniedAsync(first, live.Token, ServiceError.Forbidden);
        await db.Sessions.Where(s => s.UserId == owner).ExecuteUpdateAsync(set => set.SetProperty(s => s.RevokedAt, now));
        Assert.Null(await invitations.IssueAsync(actors[owner], project, "viewer", 3600, default));
        await DeniedAsync(owner, live.Token, ServiceError.Forbidden);
        var row = await db.Projects.SingleAsync(p => p.Id == project);
        row.Title = "Renamed";
        row.DeletedBy = owner;
        row.DeletedAt = now;
        await db.SaveChangesAsync();
        await DeniedAsync(second, live.Token, ServiceError.NotFound);
        Assert.Empty(await db.ProjectMembers.Where(m => m.ProjectId == project).ToArrayAsync());
    }

    [Fact]
    public async Task DatabaseEnforcesRoleDigestAndExpiryAndCascadesProjectDeletion()
    {
        await Seed();
        var link = (await invitations.IssueAsync(actors[owner], project, "editor", 3600, default))!;
        await JoinAsync(first, link.Token);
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
