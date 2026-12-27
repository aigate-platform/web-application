using System.Security.Cryptography;
using System.Text;
using Gateway.DataAccess.Entities;

namespace Gateway.Api.Services.Settings;

public sealed class ProviderKeys(byte[] master, bool persistent = true)
{
    private readonly byte[] key = HMACSHA256.HashData(master, "provider-api-keys-v1"u8);

    private static byte[] Binding(Model model) => Encoding.UTF8.GetBytes($"v1:{model.Id:D}:{model.BaseUrl}");

    internal void Set(Model model, string token)
    {
        if (!persistent) throw new InvalidOperationException("Set BACKEND_MASTER_KEY_FILE before storing provider keys.");
        if (string.IsNullOrWhiteSpace(token) || token.Any(c => c < 33 || c > 126))
            throw new BadHttpRequestException("Invalid provider key.");
        var plain = Encoding.UTF8.GetBytes(token);
        try
        {
            var bytes = new byte[28 + plain.Length];
            RandomNumberGenerator.Fill(bytes.AsSpan(0, 12));
            using var aes = new AesGcm(key, 16);
            aes.Encrypt(bytes.AsSpan(0, 12), plain, bytes.AsSpan(28), bytes.AsSpan(12, 16), Binding(model));
            model.ApiKeyCiphertext = bytes;
            model.ApiKeyKeyVersion = "v1";
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    // Only the trusted Routing handoff may consume this value. Never project it into a public DTO.
    internal string Open(Model model)
    {
        if (model.ApiKeyKeyVersion != "v1" || model.ApiKeyCiphertext is not { Length: > 28 } bytes)
            throw new CryptographicException("Invalid key envelope.");
        var plain = new byte[bytes.Length - 28];
        try
        {
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(bytes.AsSpan(0, 12), bytes.AsSpan(28), bytes.AsSpan(12, 16), plain, Binding(model));
            return Encoding.UTF8.GetString(plain);
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
}
