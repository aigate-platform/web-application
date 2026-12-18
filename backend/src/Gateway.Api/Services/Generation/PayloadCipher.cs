using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gateway.DataAccess.Entities;

namespace Gateway.Api.Services.Generation;

internal sealed class PayloadCipher
{
    private const string Version = "v1";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] key;

    internal PayloadCipher(byte[] master)
    {
        if (master.Length != 32) throw new ArgumentException("Expected 32 bytes.", nameof(master));
        key = HMACSHA256.HashData(master, "request-payloads-v1"u8);
    }

    private static byte[] AssociatedData(Guid request, string check, string hash) =>
        Encoding.UTF8.GetBytes($"{Version}:{request:D}:{hash}:{check}");

    internal RequestPayload Encrypt(Guid request, string check, string hash, JsonElement body, DateTime expires)
    {
        ValidateBody(body);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(body);
        try
        {
            // Envelope v1: random nonce, authentication tag, encrypted body.
            var envelope = new byte[NonceSize + TagSize + bytes.Length];
            var nonce = envelope.AsSpan(0, NonceSize);
            RandomNumberGenerator.Fill(nonce);
            using var aes = new AesGcm(key, TagSize);
            aes.Encrypt(nonce, bytes, envelope.AsSpan(NonceSize + TagSize), envelope.AsSpan(NonceSize, TagSize),
                AssociatedData(request, check, hash));
            return new RequestPayload { RequestId = request, CheckId = check, KeyVersion = Version,
                Ciphertext = envelope, ExpiresAt = expires };
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    // Only the incident reader may expose this result, after authorization and audit.
    internal JsonElement? Decrypt(RequestPayload row, string hash, DateTime now)
    {
        if (row.ExpiresAt <= now) return null;
        if (row.KeyVersion != Version || row.Ciphertext.Length < NonceSize + TagSize)
            throw new CryptographicException("Invalid payload envelope.");
        var envelope = row.Ciphertext.AsSpan();
        var bytes = new byte[envelope.Length - NonceSize - TagSize];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(envelope[..NonceSize], envelope[(NonceSize + TagSize)..],
                envelope.Slice(NonceSize, TagSize), bytes, AssociatedData(row.RequestId, row.CheckId, hash));
            return JsonSerializer.Deserialize<JsonElement>(bytes);
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    // Accept only the prepared provider body, never transport headers, credentials or masking metadata.
    private static void ValidateBody(JsonElement body)
    {
        static void ValidateFields(JsonElement obj, params string[] allowed)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (obj.ValueKind != JsonValueKind.Object) throw new ArgumentException("Expected object.");
            foreach (var field in obj.EnumerateObject())
                if (!allowed.Contains(field.Name) || !names.Add(field.Name))
                    throw new ArgumentException("Invalid prepared payload field.");
        }

        ValidateFields(body, "model", "messages", "stream", "temperature", "top_p", "max_tokens", "max_completion_tokens");
        if (!body.TryGetProperty("model", out var model) || model.ValueKind != JsonValueKind.String ||
            !body.TryGetProperty("messages", out var messages) || messages.ValueKind != JsonValueKind.Array ||
            messages.GetArrayLength() == 0) throw new ArgumentException("Invalid prepared payload.");
        foreach (var field in body.EnumerateObject())
        {
            if (field.Name == "stream" && field.Value.ValueKind != JsonValueKind.False ||
                field.Name is "temperature" or "top_p" or "max_tokens" or "max_completion_tokens" &&
                field.Value.ValueKind != JsonValueKind.Number) throw new ArgumentException("Invalid model parameter.");
        }
        foreach (var message in messages.EnumerateArray())
        {
            ValidateFields(message, "role", "content");
            if (!message.TryGetProperty("role", out var role) || role.ValueKind != JsonValueKind.String ||
                !message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.String)
                throw new ArgumentException("Invalid prepared message.");
        }
    }
}
