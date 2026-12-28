using Gateway.Api.Services;
using Gateway.DataAccess.Entities;
using Xunit;

namespace Gateway.Tests.Integration;

public sealed class AccountPolicyTests
{
    [Fact]
    public void RoleMatrix()
    {
        static User Make(string role, bool primary = false) =>
            new() { Id = Guid.NewGuid(), DisplayName = "Test", Role = role, IsPrimaryAdmin = primary };
        var primary = Make("administrator", true);
        var admin = Make("administrator");
        var other = Make("administrator");
        var mod = Make("moderator");
        var user = Make("user");
        foreach (var action in Enum.GetValues<AccountAction>())
        {
            Assert.False(AccountService.Allowed(admin, primary, action));
            Assert.False(AccountService.Allowed(admin, other, action));
            Assert.False(AccountService.Allowed(admin, admin, action));
            Assert.False(AccountService.Allowed(mod, admin, action));
            Assert.False(AccountService.Allowed(user, mod, action));
            Assert.True(AccountService.Allowed(primary, admin, action));
            Assert.True(AccountService.Allowed(admin, mod, action));
            Assert.Equal(action is AccountAction.Block or AccountAction.Unblock, AccountService.Allowed(mod, user, action));
        }
    }
}
