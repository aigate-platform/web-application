using Gateway.Api.Workers;

namespace Gateway.Api.Extensions;

internal static class LocalQ1StubExtensions
{
    internal static void AddLocalQ1Stub(this IServiceCollection services, IConfiguration config, bool development)
    {
        var mode = config["Q1Stub:Mode"]?.Trim().ToLowerInvariant();
        if (mode is null or "" or "off") return;
        if (!development)
            throw new InvalidOperationException("The Q1 stub is restricted to Development.");
        if (mode is not ("success" or "error" or "timeout"))
            throw new InvalidOperationException("Q1Stub:Mode must be off, success, error or timeout.");
        var address = config["Q1Stub:ConnectionString"];
        if (string.IsNullOrWhiteSpace(address))
            throw new InvalidOperationException("Set Q1Stub:ConnectionString to a local Redis instance.");

        services.AddSingleton(new LocalQ1Options(mode, address));
        services.AddScoped<LocalQ1Handler>();
        services.AddHostedService<LocalQ1Worker>();
    }
}
