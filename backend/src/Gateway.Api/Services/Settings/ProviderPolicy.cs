using System.Text.Json;

namespace Gateway.Api.Services.Settings;

// Same deployment policy as Routing. No discovery, network requests or tokenizer downloads in Backend.
internal static class ProviderPolicy
{
    private sealed record Policy(string ApiFormat, Root[] ExternalApiRoots, Root? LocalApiRoot,
        Dictionary<string, JsonElement> TokenizerProfiles);
    private sealed record Root(string BaseUrl, string ProbePath, string ProbeKind, ModelProfile[] AllowedModelProfiles);
    private sealed record ModelProfile(string ProviderModelId, string TokenizerProfile, string OutputLimitField,
        string[] OptionalParameters);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        AllowDuplicateProperties = false
    };

    internal static ProviderProfile[] Load(IConfiguration config)
    {
        // Never merge the shared allowlist with a less restrictive local override.
        if (config["LLM_PROVIDER_POLICY_PATH"] is not { Length: > 0 } path)
            return config.GetSection("Catalog:Profiles").Get<ProviderProfile[]>() ?? [];
        try
        {
            using var stream = File.OpenRead(path);
            var policy = JsonSerializer.Deserialize<Policy>(stream, Options);
            if (policy is not { ApiFormat: "openai_chat_completions_compatible", TokenizerProfiles: not null,
                ExternalApiRoots: not null }) throw new JsonException();
            var profiles = new List<ProviderProfile>();
            foreach (var root in policy.ExternalApiRoots) Add(root, false);
            if (policy.LocalApiRoot != null) Add(policy.LocalApiRoot, true);
            return profiles.ToArray();

            void Add(Root root, bool local)
            {
                if (root is not { AllowedModelProfiles: not null } || string.IsNullOrWhiteSpace(root.BaseUrl) ||
                    string.IsNullOrWhiteSpace(root.ProbeKind) || string.IsNullOrWhiteSpace(root.ProbePath) ||
                    !root.ProbePath.StartsWith('/') || root.ProbePath.StartsWith("//", StringComparison.Ordinal))
                    throw new JsonException();
                foreach (var entry in root.AllowedModelProfiles)
                {
                    if (entry == null || string.IsNullOrWhiteSpace(entry.TokenizerProfile) ||
                        !policy.TokenizerProfiles.TryGetValue(entry.TokenizerProfile, out var tokenizer) ||
                        tokenizer.ValueKind != JsonValueKind.Object) continue;
                    profiles.Add(new ProviderProfile
                    {
                        DeploymentType = local ? "local" : "external",
                        BaseUrl = root.BaseUrl,
                        ProviderModelId = entry.ProviderModelId,
                        TokenizerProfile = entry.TokenizerProfile,
                        ContextWindow = local ? SettingsInitializer.Profile.GetProperty("local_llm")
                            .GetProperty("context_tokens").GetInt32() : int.MaxValue,
                        OutputLimitField = entry.OutputLimitField,
                        Temperature = entry.OptionalParameters?.Contains("temperature") == true,
                        TopP = entry.OptionalParameters?.Contains("top_p") == true
                    });
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new BadHttpRequestException("Provider policy unavailable.", StatusCodes.Status503ServiceUnavailable);
        }
    }
}
