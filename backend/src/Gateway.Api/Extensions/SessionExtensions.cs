using System.Net;
using System.Security.Cryptography;
using System.Threading.RateLimiting;
using Gateway.Api.Auth;
using Gateway.Api.Mappings;
using Gateway.Api.Middleware;
using Gateway.Api.Services;
using Gateway.Api.Settings;
using Gateway.DataAccess.Repositories;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Gateway.Api.Extensions;

internal static class SessionExtensions
{
    internal const string LoginPolicy = "login";

    public static void AddGatewaySessions(this IServiceCollection services, IConfiguration config)
    {
        services.AddOptions<SessionSettings>()
            .Bind(config.GetSection("Session"))
            .Validate(s => s.IsValid(), "Configure Session:PublicOrigin (HTTPS origin) and optionally Session:TrustedProxy (IP).")
            .ValidateOnStart();

        services.AddOptions<ForwardedHeadersOptions>().Configure<IOptions<SessionSettings>>((options, session) =>
        {
            options.ForwardedHeaders = ForwardedHeaders.None;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            if (IPAddress.TryParse(session.Value.TrustedProxy, out var address))
            {
                options.KnownProxies.Add(address);
                options.ForwardLimit = 1;
                options.ForwardedHeaders = ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedFor;
            }
        });

        var attempts = config.GetValue("Session:LoginAttemptsPerMinute", 10);
        if (attempts < 1)
            throw new InvalidOperationException("Session:LoginAttemptsPerMinute must be positive.");
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) => new ValueTask(ApiErrors.FromStatus(429).WriteAsync(context.HttpContext));
            options.AddPolicy(LoginPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = attempts,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));
        });

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<SessionReader>();
        services.AddScoped<UserRepository>();
        services.AddScoped<SessionRepository>();
        services.AddScoped<AuthService>();
        services.AddScoped<AccountService>();
        services.AddSingleton<Microsoft.AspNetCore.Identity.IPasswordHasher<Gateway.DataAccess.Entities.User>, ArgonPasswordHasher>();
        services.AddScoped<JournalReader>();
        services.AddScoped<FileAccessService>();
        services.AddScoped<AuditRepository>();
        services.AddScoped<IncidentRepository>();
        static HttpMessageHandler Transport() => new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, ConnectTimeout = ServiceClient.Budget("connect")
        };
        // ServiceClient applies one deadline to the request and its response body, including streams.
        services.AddHttpClient<FileServiceClient>(c => c.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(Transport).RemoveAllLoggers();
        services.AddHttpClient<DlpServiceClient>(c => c.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(Transport).RemoveAllLoggers();
        services.AddScoped<ChatRepository>();
        services.AddScoped<ChatService>();
        services.AddHttpContextAccessor();
        services.AddScoped(provider => CurrentUser.FromPrincipal(
            provider.GetRequiredService<IHttpContextAccessor>().HttpContext!.User));
        services.AddScoped<UsageService>();
        services.AddSingleton(provider =>
        {
            var file = config["SESSION_HMAC_KEY_FILE"];
            var clock = provider.GetRequiredService<TimeProvider>();
            if (!string.IsNullOrWhiteSpace(file))
                return new SessionTokens(File.ReadAllBytes(file), clock);

            if (!provider.GetRequiredService<IHostEnvironment>().IsDevelopment())
                throw new InvalidOperationException("Set SESSION_HMAC_KEY_FILE to a file containing 32 random bytes.");

            provider.GetRequiredService<ILogger<SessionTokens>>()
                .LogWarning("No session key configured. Development sessions will expire on restart.");
            return new SessionTokens(RandomNumberGenerator.GetBytes(32), clock);
        });

        services.AddAuthentication(SessionAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, SessionAuthenticationHandler>(
                SessionAuthenticationHandler.SchemeName, _ => { });
        services.AddAuthorization(options => options.FallbackPolicy = options.DefaultPolicy);
    }

    public static void UseGatewaySessions(this WebApplication app)
    {
        // Fail before accepting requests if the configured key is unavailable.
        _ = app.Services.GetRequiredService<SessionTokens>();
        app.UseForwardedHeaders();
        app.UseRouting();
        app.UsePublicApi();
        app.Use(async (context, next) =>
        {
            if (context.GetEndpoint() is null)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
            await next(context);
        });
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseMiddleware<SessionGuard>();
        app.UseRateLimiter();
    }
}
