using System.Text.Json;
using Gateway.Api.Contracts;
using Gateway.Api.Health;
using Gateway.Api.Mappings;
using Gateway.Api.Services.Settings;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Settings;
using Microsoft.Extensions.Options;

namespace Gateway.Api.Extensions;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddGatewayApi(this IServiceCollection services)
    {
        services.AddScoped<SettingsInitializer>();
        services.AddHealthChecks().AddCheck<PostgresHealthCheck>("postgresql", timeout: TimeSpan.FromSeconds(3));
        services.AddControllers()
            .ConfigureApiBehaviorOptions(options =>
            {
                options.SuppressMapClientErrors = true;
                options.InvalidModelStateResponseFactory = action =>
                    ApiErrors.FromStatus(400).Result(action.HttpContext);
            })
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
                options.JsonSerializerOptions.Converters.Add(new QuotaInputConverter<QuotaLimits>());
                options.JsonSerializerOptions.Converters.Add(new QuotaInputConverter<QuotaReset>());
            });
        services.AddSwaggerGen(options => options.IncludeXmlComments(
            Path.Combine(AppContext.BaseDirectory, "Gateway.Api.xml")));
        return services;
    }

    public static IServiceCollection AddDataAccess(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PostgresSettings>()
            .Bind(configuration.GetSection("Database"))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        return services.AddDbContextFactory<GatewayDbContext>((provider, options) =>
            GatewayDbContext.Configure(options, provider.GetRequiredService<IOptions<PostgresSettings>>()
                .Value.CreateConnectionString()));
    }
}
