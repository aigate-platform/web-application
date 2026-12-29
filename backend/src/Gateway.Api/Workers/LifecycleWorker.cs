using System.Text.Json;
using Gateway.Api.Services.Generation;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Api.Workers;

internal sealed class LifecycleWorker(IDbContextFactory<GatewayDbContext> factory, LifecycleService lifecycle,
    IServiceScopeFactory scopes, ILogger<LifecycleWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await factory.ExpireLifecycleAsync(stoppingToken);
                await lifecycle.ScheduleAsync(stoppingToken);
                await using var scope = scopes.CreateAsyncScope();
                await ProcessAsync(factory, scope.ServiceProvider.GetRequiredService<ILifecycleClient>(), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError("Lifecycle scan failed: {Type}", ex.GetType().Name); }
        }
    }

    internal static async Task ProcessAsync(IDbContextFactory<GatewayDbContext> factory, ILifecycleClient client, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var pending = await db.LifecycleOperations.AsNoTracking().Where(o => o.State == "pending" &&
            o.FileState == "pending" && ((o.TargetKind == "chat" || o.TargetKind == "project" || o.TargetKind == "file") && o.MlState == "pending" ||
                o.TargetKind == "personal_user" && o.Action == "purge" && o.MlState == "not_needed"))
            .OrderBy(o => o.CreatedAt).Take(10).ToArrayAsync(ct);
        foreach (var op in pending)
        {
            if (!await factory.StartLifecycleAsync(op.Id, ct)) continue;
            if (op.TargetKind == "personal_user")
            {
                var cleanup = new LifecycleCommand(op.Id, op.Action, op.TargetKind, op.TargetId,
                    null, null, op.CreatedAt, op.CreatedAt);
                var receipt = await client.SendAsync(LifecycleParticipant.File, cleanup, ct);
                await factory.AcknowledgeLifecycleAsync(op.Id, LifecycleParticipant.File, op.Id,
                    receipt is { Completed: true } && receipt.OperationId == op.Id, ct);
                continue;
            }
            var scope = JsonSerializer.Deserialize<DeletionScope>(op.TargetScope, LifecycleService.Wire);
            if (scope == null || op.TargetKind != "file" && (op.TargetKind == "chat" ? scope.ChatId : scope.ProjectId) != op.TargetId) continue;
            var shared = await LifecycleService.SharedFilesAsync(db, op, ct);
            var command = new LifecycleCommand(op.Id, op.Action, op.TargetKind, op.TargetId,
                scope.ChatId, scope.ProjectId, scope.DeletedAt, scope.PurgeAfter, scope.ActorId);
            var file = await client.SendAsync(LifecycleParticipant.File, command, ct);
            var retained = file is { Completed: true } && file.OperationId == op.Id &&
                shared.All(id => file.RetainedFileIds?.Contains(id) == true);
            if (!await factory.AcknowledgeLifecycleAsync(op.Id, LifecycleParticipant.File, op.Id, retained, ct) || !retained)
                continue;
            var ml = await client.SendAsync(LifecycleParticipant.Ml, command, ct);
            var ok = ml is { Completed: true } && ml.OperationId == op.Id;
            await factory.AcknowledgeLifecycleAsync(op.Id, LifecycleParticipant.Ml, op.Id, ok, ct,
                op.Action == "purge" && op.TargetKind != "file" ? LifecycleService.RemoveAsync : null);
        }
    }
}
