using Gateway.Api.Extensions;
using Gateway.Api.Services.Settings;

if (args.Contains("--init-primary-admin", StringComparer.Ordinal))
{
    if (args.Length != 1 || Console.IsOutputRedirected || Console.IsInputRedirected)
        throw new InvalidOperationException("Run --init-primary-admin alone in a trusted interactive terminal.");
    if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GATEWAY_MIGRATION_USER")))
        throw new InvalidOperationException("Explicit migration credentials are required.");

    await using var owner = new Gateway.DataAccess.Contexts.GatewayDbContextFactory().CreateDbContext([]);
    var password = await PrimaryAdminInitializer.InitializeAsync(owner);
    Console.WriteLine(password is null
        ? "Primary administrator already exists. No changes made."
        : $"Login: admin | Temporary password: {password}");
    return;
}

const string seedArgument = "--seed-settings";
var seedSettings = args.Contains(seedArgument, StringComparer.Ordinal);
const string demoArgument = "--seed-demo-models";
var seedDemo = args.Contains(demoArgument, StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(arg => arg is not (seedArgument or demoArgument)).ToArray());
if (seedDemo && (seedSettings || !builder.Environment.IsDevelopment() ||
    builder.Configuration["Q1Stub:Mode"] is not ("success" or "error" or "timeout")))
    throw new InvalidOperationException("Demo data requires Development and the local Q1 stub.");

builder.Services.AddGatewayLogging();
builder.Services.AddDataAccess(builder.Configuration);
builder.Services.AddGatewayApi();
if (!seedSettings)
{
    builder.Services.AddGatewaySessions(builder.Configuration);
    builder.Services.AddGeneration(builder.Configuration);
    builder.Services.AddLocalQ1Stub(builder.Configuration, builder.Environment.IsDevelopment());
}

await using var app = builder.Build();

if (seedDemo)
{
    await using var scope = app.Services.CreateAsyncScope();
    await DemoModels.SeedAsync(scope.ServiceProvider.GetRequiredService<Gateway.DataAccess.Contexts.GatewayDbContext>(),
        scope.ServiceProvider.GetRequiredService<ProviderKeys>(),
        builder.Configuration.GetSection("Demo:UserIds").Get<Guid[]>() ?? [], app.Lifetime.ApplicationStopping);
    return;
}

if (seedSettings)
{
    await using var scope = app.Services.CreateAsyncScope();
    var initializer = scope.ServiceProvider.GetRequiredService<SettingsInitializer>();
    var created = await initializer.InitializeAsync(app.Lifetime.ApplicationStopping);
    app.Logger.LogInformation("Gateway settings seed finished. Created: {Created}", created);
    return;
}

app.UseGatewayMonitoring();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

_ = app.Services.GetRequiredService<Gateway.Api.Services.Generation.RequestFingerprint>();
app.UseGatewaySessions();
app.MapControllers();

await app.RunAsync();
