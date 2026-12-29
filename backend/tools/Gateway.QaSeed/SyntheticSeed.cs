using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gateway.Api.Services.Settings;
using Gateway.DataAccess.Contexts;
using Gateway.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gateway.QaSeed;

public static class SyntheticSeed
{
    private static byte[] Digest(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    public static async Task<bool> ApplyAsync(GatewayDbContext db)
    {
        using var json = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "seed-data.json")));
        var root = json.RootElement;
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(140414)");
        if (await db.Users.AnyAsync())
        {
            await VerifyAsync(db, root);
            return false;
        }
        await new SettingsInitializer(db).InitializeAsync(default);
        AddRows(db, root, DateTime.UtcNow);
        await db.SaveChangesAsync();
        await VerifyAsync(db, root);
        await transaction.CommitAsync();
        return true;
    }

    private static async Task VerifyAsync(GatewayDbContext db, JsonElement root)
    {
        var ids = root.GetProperty("users").EnumerateArray().Select(x => x.Id("user_id")).ToArray();
        if (await db.Users.CountAsync() != ids.Length || await db.Users.CountAsync(x => ids.Contains(x.Id)) != ids.Length ||
            await db.Projects.CountAsync() != 2 || await db.ProjectMembers.CountAsync() != 2 ||
            await db.Chats.CountAsync() != 4 || await db.Invitations.CountAsync() != 3 ||
            await db.Models.CountAsync() != 2 || await db.Requests.CountAsync() != 4 ||
            await db.RequestAccounting.CountAsync() != 4 || await db.RequestAccounting.SumAsync(x => x.ChargedTokens) != 520 ||
            await db.Messages.CountAsync() != 7 || await db.DlpChecks.CountAsync() != 3 ||
            await db.Incidents.CountAsync() != 1 || await db.Notifications.CountAsync() != 3)
            throw new InvalidOperationException("Unexpected QA data. Check the isolated LK-14 container before resetting.");
    }

    internal static void AddRows(GatewayDbContext db, JsonElement root, DateTime now)
    {
        var offset = now - root.GetProperty("reference_clock").GetDateTime();
        DateTime At(JsonElement x, string key) => x.GetProperty(key).GetDateTime() + offset;
        DateTime? Optional(JsonElement x, string key) => x.GetProperty(key).ValueKind == JsonValueKind.Null ? null : At(x, key);
        JsonElement.ArrayEnumerator Rows(string name) => root.GetProperty(name).EnumerateArray();

        foreach (var x in Rows("users"))
        {
            var login = x.Text("login");
            db.Users.Add(new User
            {
                Id = x.Id("user_id"), Login = login, DisplayName = x.Text("display_name"), Role = x.Text("role"),
                IsPrimaryAdmin = x.GetProperty("is_primary_admin").GetBoolean(),
                MustChangePassword = x.GetProperty("must_change_password").GetBoolean(),
                PasswordHash = PrimaryAdminInitializer.HashPassword($"QA-only-{login}-14!"),
                BlockedAt = Optional(x, "blocked_at"), CreatedAt = At(x, "created_at"), UpdatedAt = now
            });
        }
        foreach (var x in Rows("projects"))
            db.Projects.Add(new Project { Id = x.Id("project_id"), OwnerId = x.Id("owner_id"), Title = x.Text("title"),
                CreatedAt = At(x, "created_at"), UpdatedAt = At(x, "created_at") });
        foreach (var x in Rows("members"))
            db.ProjectMembers.Add(new ProjectMember { ProjectId = x.Id("project_id"), UserId = x.Id("user_id"),
                Role = x.Text("role"), JoinedAt = At(x, "joined_at") });
        foreach (var x in Rows("chats"))
            db.Chats.Add(new Chat { Id = x.Id("chat_id"), ProjectId = x.MaybeId("project_id"),
                PersonalOwnerId = x.MaybeId("personal_owner_id"), CreatedBy = x.Id("created_by"), Title = x.Text("title"),
                CreatedAt = At(x, "created_at"), UpdatedAt = At(x, "updated_at") });
        foreach (var x in Rows("invitations"))
            db.Invitations.Add(new Invitation { Id = x.Id("invite_id"), ProjectId = x.Id("project_id"),
                CreatedBy = x.Id("created_by"), Role = x.Text("role"), TokenDigest = Digest($"qa-{x.Id("invite_id")}"),
                CreatedAt = At(x, "created_at"), ExpiresAt = At(x, "expires_at"), RevokedAt = Optional(x, "revoked_at") });
        foreach (var x in Rows("models"))
            db.Models.Add(new Model { Id = x.Id("model_id"), Provider = x.Text("provider"), DisplayName = x.Text("display_name"),
                DeploymentType = x.Text("deployment_type"), ProviderModelId = $"qa-{x.Id("model_id")}", TokenizerProfile = "demo",
                BaseUrl = "https://qa.invalid/v1", Available = x.GetProperty("available").GetBoolean(), AvailabilityCheckedAt = now,
                ContextWindow = x.GetProperty("context_window").GetInt32(), MaxInputTokens = x.GetProperty("max_input_tokens").GetInt32(),
                MaxOutputTokens = 1024, PriceRubPerToken = x.GetProperty("price_rub_per_token").GetDecimal(), CreatedAt = now, UpdatedAt = now });

        foreach (var x in Rows("messages"))
        {
            var author = x.GetProperty("author");
            var user = author.ValueKind == JsonValueKind.Object;
            db.Messages.Add(new Message { Id = x.Id("message_id"), ChatId = x.Id("chat_id"), RequestId = x.Id("request_id"),
                Role = x.Text("role"), Text = x.Text("text"), AuthorId = user ? author.Id("user_id") : null,
                AuthorLabel = user ? author.Text("display_name") : null, ModelId = x.MaybeId("model_id"), CreatedAt = At(x, "created_at") });
        }
        foreach (var item in Rows("incidents"))
        {
            var x = item.GetProperty("public");
            db.Incidents.Add(new Incident { Id = x.Id("incident_id"), RequestId = x.Id("request_id"),
                Kind = item.Text("db_kind"), EventKey = item.Text("event_key"), ActorId = x.Id("user_id"), ModelId = x.MaybeId("model_id"),
                ReplacementCount = x.GetProperty("replacement_count").GetInt64(), RuleIds = x.GetProperty("rule_ids").Deserialize<string[]>()!,
                ErrorCode = x.GetProperty("error_code").GetString(), CreatedAt = At(x, "created_at"), ExpiresAt = At(item, "expires_at") });
        }
        foreach (var x in Rows("notifications"))
            db.Notifications.Add(new Notification { Id = x.Id("notification_id"), IncidentId = x.MaybeId("incident_id"),
                RecipientId = x.Id("recipient_id"), Kind = x.Text("kind"), CreatedAt = At(x, "created_at"), ReadAt = Optional(x, "read_at") });

        foreach (var x in Rows("requests"))
        {
            var id = x.Id("request_id");
            var payload = Digest(db.Messages.Local.Single(m => m.RequestId == id && m.Role == "user").Text);
            var accepted = At(x, "accepted_at");
            var finished = At(x, "finished_at");
            var dispatch = x.MaybeId("dispatch_id");
            db.RequestAccounting.Add(new RequestAccounting
            {
                RequestId = id, ActorId = x.Id("actor_id"), IdempotencyDigest = Digest($"qa-{id}"), PayloadFingerprint = payload,
                AcceptedAt = accepted, FinishedAt = finished, Status = x.Text("status"), ModelId = x.MaybeId("model_id"),
                Attempted = x.GetProperty("attempted").GetBoolean(), UsageKind = x.Text("usage_kind"),
                InputTokens = x.GetProperty("input_tokens").Deserialize<long?>(), OutputTokens = x.GetProperty("output_tokens").Deserialize<long?>(),
                ChargedTokens = x.GetProperty("charged_tokens").GetInt64()
            });
            db.Requests.Add(new GenerationRequest
            {
                Id = id, ChatId = x.Id("chat_id"), Status = x.Text("status"), SelectionMode = x.Text("selection_mode"),
                SelectedModelId = x.MaybeId("selected_model_id"), DeadlineAt = accepted.AddMinutes(5), UpdatedAt = finished,
                DispatchId = dispatch, DispatchAt = Optional(x, "dispatch_at"), DispatchCheckId = x.GetProperty("dispatch_check_id").GetString(),
                Delivery = dispatch.HasValue ? x.Text("delivery") : null, ErrorCode = x.GetProperty("error_code").GetString(),
                FinalizeFingerprint = Digest(x.GetRawText())
            });
            if (dispatch is null) continue;
            var incident = db.Incidents.Local.SingleOrDefault(i => i.RequestId == id);
            db.DlpChecks.Add(new DlpCheck { RequestId = id, CheckId = x.Text("dispatch_check_id"), ModelId = x.Id("model_id"),
                Status = "done", PayloadSha256 = Convert.ToHexStringLower(payload), ReplacementCount = incident?.ReplacementCount ?? 0,
                TriggeredRuleIds = incident?.RuleIds ?? [], EventFingerprint = Digest($"qa-check-{dispatch}"), CreatedAt = At(x, "dispatch_at") });
        }
    }

    private static Guid Id(this JsonElement x, string key) => x.GetProperty(key).GetGuid();
    private static Guid? MaybeId(this JsonElement x, string key) => x.GetProperty(key).Deserialize<Guid?>();
    private static string Text(this JsonElement x, string key) => x.GetProperty(key).GetString() ?? throw new JsonException(key);
}
