using Gateway.Api.Auth;
using Gateway.Api.Services.Settings;
using Gateway.DataAccess.Entities;
using Microsoft.AspNetCore.Identity;
using Xunit;

namespace Gateway.Tests;

public sealed class ArgonPasswordTests
{
    [Fact]
    public void ExistingPasswordsWorkAndInvalidHashesFailClosed()
    {
        var user = new User { DisplayName = "Test", Role = "user" };
        var hasher = new ArgonPasswordHasher();
        const string initial = "Test-only-password-123";
        var hash = PrimaryAdminInitializer.HashPassword(initial);
        Assert.Equal(PasswordVerificationResult.Success, hasher.VerifyHashedPassword(user, hash, initial));
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(user, hash, "wrong"));
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(user, "invalid", initial));
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(user, hash.Replace("65536","99999"), initial));
    }
}
