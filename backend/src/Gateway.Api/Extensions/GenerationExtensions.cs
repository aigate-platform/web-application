using Gateway.Api.Auth;
using Microsoft.AspNetCore.Authentication;
using System.Security.Cryptography;
using Gateway.Api.Services.Generation;
using Gateway.Api.Workers;
using Gateway.Api.Services.Projects;

namespace Gateway.Api.Extensions;

internal static class GenerationExtensions
{
    private sealed record GenerationKeys(RequestFingerprint Fingerprints, PayloadCipher Cipher);

    internal static void AddGeneration(this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton<ServiceCredentials>();
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, ServiceAuthenticationHandler>(
            ServiceAuthenticationHandler.SchemeName, _ => { });
        services.AddSingleton<GenerationKeys>(provider =>
        {
            var file = config["BACKEND_MASTER_KEY_FILE"];
            var development = provider.GetRequiredService<IHostEnvironment>().IsDevelopment();
            if (string.IsNullOrWhiteSpace(file) && !development)
                throw new InvalidOperationException("Set BACKEND_MASTER_KEY_FILE.");
            var key = string.IsNullOrWhiteSpace(file) ? RandomNumberGenerator.GetBytes(32) : File.ReadAllBytes(file);
            if (key.Length != 32) throw new InvalidOperationException("Expected 32 random bytes for the backend key.");
            try
            {
                return new GenerationKeys(new RequestFingerprint(HMACSHA256.HashData(key, "generation-fingerprints-v1"u8)),
                    new PayloadCipher(key));
            }
            finally { CryptographicOperations.ZeroMemory(key); }
        });
        services.AddSingleton(provider => provider.GetRequiredService<GenerationKeys>().Fingerprints);
        services.AddSingleton(provider => provider.GetRequiredService<GenerationKeys>().Cipher);
        services.AddScoped<DlpCheckStore>();
        services.AddScoped<IDlpEventRecorder, DlpEventRecorder>();
        services.AddScoped<InvitationService>();
        services.AddSingleton<IGenerationQueue, GenerationQueue>();
        services.AddHttpClient<IFileBinding, FileBinding>()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .RemoveAllLoggers();
        services.AddScoped<GenerationService>();
        services.AddScoped<ExecutionService>();
        services.AddScoped<AccessService>();
        services.AddScoped<FinalizationService>();
        services.AddScoped<QuotaService>();
        services.AddHostedService<GenerationWatchdog>();
        services.AddHostedService<GenerationCleanup>();
    }
}
