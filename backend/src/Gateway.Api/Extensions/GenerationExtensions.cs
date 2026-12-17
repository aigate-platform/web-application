using Gateway.Api.Auth;
using Microsoft.AspNetCore.Authentication;
using System.Security.Cryptography;
using Gateway.Api.Services.Generation;
using Gateway.Api.Workers;

namespace Gateway.Api.Extensions;

internal static class GenerationExtensions
{
    internal static void AddGeneration(this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton<ServiceCredentials>();
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, ServiceAuthenticationHandler>(
            ServiceAuthenticationHandler.SchemeName, _ => { });
        services.AddSingleton(provider =>
        {
            var file = config["BACKEND_MASTER_KEY_FILE"];
            var development = provider.GetRequiredService<IHostEnvironment>().IsDevelopment();
            if (string.IsNullOrWhiteSpace(file) && !development)
                throw new InvalidOperationException("Set BACKEND_MASTER_KEY_FILE.");
            var key = string.IsNullOrWhiteSpace(file) ? RandomNumberGenerator.GetBytes(32) : File.ReadAllBytes(file);
            if (key.Length != 32) throw new InvalidOperationException("Expected 32 random bytes for the backend key.");
            return new RequestFingerprint(HMACSHA256.HashData(key, "generation-fingerprints-v1"u8));
        });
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
