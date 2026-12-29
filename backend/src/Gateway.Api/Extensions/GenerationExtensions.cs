using Gateway.Api.Auth;
using Gateway.Api.Health;
using Microsoft.AspNetCore.Authentication;
using System.Security.Cryptography;
using Gateway.Api.Services.Generation;
using Gateway.Api.Workers;
using Gateway.Api.Services.Projects;
using Gateway.Api.Services.Settings;
using Gateway.DataAccess.Repositories;

namespace Gateway.Api.Extensions;

internal static class GenerationExtensions
{
    private sealed record GenerationKeys(RequestFingerprint Fingerprints, PayloadCipher Cipher, ProviderKeys Provider);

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
                    new PayloadCipher(key), new ProviderKeys(key, !string.IsNullOrWhiteSpace(file)));
            }
            finally { CryptographicOperations.ZeroMemory(key); }
        });
        services.AddSingleton(provider => provider.GetRequiredService<GenerationKeys>().Fingerprints);
        services.AddSingleton(provider => provider.GetRequiredService<GenerationKeys>().Cipher);
        services.AddSingleton(provider => provider.GetRequiredService<GenerationKeys>().Provider);
        services.AddScoped<ModelCatalogService>();
        services.AddScoped<GatewaySettingsService>();
        services.AddScoped<DlpCheckStore>();
        services.AddScoped<Gateway.Api.Services.InvestigationService>();
        services.AddScoped<IDlpEventRecorder, DlpEventRecorder>();
        services.AddScoped<InvitationService>();
        services.AddScoped<ProjectRepository>();
        services.AddScoped<ProjectService>();
        services.AddQueueInfrastructure();
        services.AddSingleton<IndexingService>();
        services.AddHostedService(sp => sp.GetRequiredService<IndexingService>());
        services.AddSingleton<LifecycleService>();
        services.AddHostedService<LifecycleWorker>();
        services.AddHttpClient<ILifecycleClient, LifecycleClient>(c => c.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .RemoveAllLoggers();
        services.AddHttpClient<IFileBinding, FileBinding>()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            .RemoveAllLoggers();
        services.AddHttpClient<SourceFileClient>(c =>
            {
                c.Timeout = TimeSpan.FromSeconds(10);
                c.MaxResponseContentBufferSize = 64 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(3)
            })
            .RemoveAllLoggers();
        services.AddScoped<GenerationService>();
        services.AddScoped<ExecutionService>();
        services.AddScoped<AccessService>();
        services.AddScoped<FinalizationService>();
        services.AddScoped<QuotaService>();
        services.AddHostedService<GenerationWatchdog>();
        services.AddHostedService<GenerationCleanup>();
    }

    internal static void AddQueueInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<GatewayMetrics>();
        services.AddSingleton<QueueConnections>();
        services.AddSingleton<GenerationQueue>();
        services.AddSingleton<IGenerationQueue>(sp => sp.GetRequiredService<GenerationQueue>());
        services.AddSingleton<IIndexQueue>(sp => sp.GetRequiredService<GenerationQueue>());
        services.AddHealthChecks().AddCheck<RedisHealthCheck>("redis", timeout: TimeSpan.FromSeconds(3));
    }
}
