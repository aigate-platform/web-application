using Gateway.Api.Services.Settings;
using Xunit;

namespace Gateway.Tests;

public sealed class PrimaryAdminPasswordTests
{
    [Fact]
    public void HashUsesFreshSaltAndArgon2idEncoding()
    {
        const string sample = "TestPasswordOnly1234";
        var first = PrimaryAdminInitializer.HashPassword(sample);
        var second = PrimaryAdminInitializer.HashPassword(sample);
        Assert.StartsWith("$argon2id$v=19$m=65536,t=3,p=1$", first);
        Assert.DoesNotContain(sample, first);
        var fields = first.Split('$');
        Assert.Equal(6, fields.Length);
        Assert.Equal(16, Convert.FromBase64String(fields[4] + "==").Length);
        Assert.Equal(32, Convert.FromBase64String(fields[5] + "=").Length);
        Assert.NotEqual(fields[4], second.Split('$')[4]);
        Assert.NotEqual(fields[5], second.Split('$')[5]);
    }
}
