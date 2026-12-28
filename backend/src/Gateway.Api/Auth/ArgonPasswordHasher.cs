using System.Security.Cryptography;
using System.Text;
using Gateway.DataAccess.Entities;
using Microsoft.AspNetCore.Identity;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;

namespace Gateway.Api.Auth;

internal sealed class ArgonPasswordHasher : IPasswordHasher<User>
{
    private const string Prefix = "$argon2id$v=19$m=65536,t=3,p=1$";

    public string HashPassword(User user, string password) => Create(password);

    internal static string Create(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        static string Encode(byte[] value) => Convert.ToBase64String(value).TrimEnd('=');
        return Prefix + Encode(salt) + "$" + Encode(Derive(password, salt));
    }

    public PasswordVerificationResult VerifyHashedPassword(User user, string hashedPassword, string providedPassword)
    {
        // Only accept the parameters and lengths produced by our initializer.
        if (!hashedPassword.StartsWith(Prefix, StringComparison.Ordinal) || hashedPassword.Length != Prefix.Length + 66)
            return PasswordVerificationResult.Failed;
        var parts = hashedPassword[Prefix.Length..].Split('$');
        if (parts.Length != 2 || parts[0].Length != 22 || parts[1].Length != 43)
            return PasswordVerificationResult.Failed;
        try
        {
            var salt = Convert.FromBase64String(parts[0] + "==");
            var expected = Convert.FromBase64String(parts[1] + "=");
            return salt.Length == 16 && expected.Length == 32 &&
                CryptographicOperations.FixedTimeEquals(expected, Derive(providedPassword, salt))
                ? PasswordVerificationResult.Success : PasswordVerificationResult.Failed;
        }
        catch (FormatException) { return PasswordVerificationResult.Failed; }
    }

    private static byte[] Derive(string password, byte[] salt)
    {
        var hash = new byte[32];
        var generator = new Argon2BytesGenerator();
        generator.Init(new Argon2Parameters.Builder(Argon2Parameters.Argon2id)
            .WithVersion(Argon2Parameters.Version13).WithSalt(salt)
            .WithMemoryAsKB(65536).WithIterations(3).WithParallelism(1).Build());
        var bytes = Encoding.UTF8.GetBytes(password);
        try { generator.GenerateBytes(bytes, hash); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
        return hash;
    }
}
