using Gateway.Api.Extensions;
using Gateway.Api.Services.Settings;

const string seedArgument = "--seed-settings";
var seedSettings = args.Contains(seedArgument, StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(argument => argument != seedArgument).ToArray());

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

if (seedSettings)
{
    await using var scope = app.Services.CreateAsyncScope();
    var initializer = scope.ServiceProvider.GetRequiredService<SettingsInitializer>();
    var created = await initializer.InitializeAsync(app.Lifetime.ApplicationStopping);
    app.Logger.LogInformation("Gateway settings seed finished. Created: {Created}", created);
    return;
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

_ = app.Services.GetRequiredService<Gateway.Api.Services.Generation.RequestFingerprint>();
app.UseGatewaySessions();
app.MapControllers();

await app.RunAsync();
