using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gateway.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class GenerationAndQuota : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "models",
                schema: "backend",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    provider = table.Column<string>(type: "text", nullable: false),
                    deployment_type = table.Column<string>(type: "text", nullable: false),
                    tokenizer_profile = table.Column<string>(type: "text", nullable: false),
                    provider_model_id = table.Column<string>(type: "text", nullable: false),
                    display_name = table.Column<string>(type: "text", nullable: false),
                    base_url = table.Column<string>(type: "text", nullable: false),
                    api_key_ciphertext = table.Column<byte[]>(type: "bytea", nullable: true),
                    api_key_key_version = table.Column<string>(type: "text", nullable: true),
                    enabled = table.Column<bool>(type: "boolean", nullable: false, defaultValueSql: "true"),
                    available = table.Column<bool>(type: "boolean", nullable: false, defaultValueSql: "false"),
                    availability_checked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    context_window = table.Column<int>(type: "integer", nullable: false),
                    max_input_tokens = table.Column<int>(type: "integer", nullable: false),
                    max_output_tokens = table.Column<int>(type: "integer", nullable: false),
                    price_rub_per_token = table.Column<decimal>(type: "numeric(15,8)", precision: 15, scale: 8, nullable: false),
                    generation_parameters = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'"),
                    config_version = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "1"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_models", x => x.id);
                    table.CheckConstraint("models_check_1", "char_length(btrim(provider)) BETWEEN 1 AND 128");
                    table.CheckConstraint("models_check_10", "(api_key_ciphertext IS NULL) = (api_key_key_version IS NULL)");
                    table.CheckConstraint("models_check_11", "deployment_type = 'local' OR api_key_ciphertext IS NOT NULL");
                    table.CheckConstraint("models_check_12", "max_input_tokens <= context_window AND max_output_tokens <= context_window");
                    table.CheckConstraint("models_check_2", "deployment_type IN ('external','local')");
                    table.CheckConstraint("models_check_3", "char_length(btrim(tokenizer_profile)) BETWEEN 1 AND 128");
                    table.CheckConstraint("models_check_4", "context_window > 0");
                    table.CheckConstraint("models_check_5", "max_input_tokens > 0");
                    table.CheckConstraint("models_check_6", "max_output_tokens > 0");
                    table.CheckConstraint("models_check_7", "price_rub_per_token >= 0 AND price_rub_per_token <= 1000000");
                    table.CheckConstraint("models_check_8", "jsonb_typeof(generation_parameters) = 'object'");
                    table.CheckConstraint("models_check_9", "config_version > 0");
                });

            migrationBuilder.CreateTable(
                name: "projects",
                schema: "backend",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_projects", x => x.id);
                    table.CheckConstraint("projects_check_1", "deleted_at IS NULL OR deleted_by IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_projects_users_deleted_by",
                        column: x => x.deleted_by,
                        principalSchema: "backend",
                        principalTable: "users",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_projects_users_owner_id",
                        column: x => x.owner_id,
                        principalSchema: "backend",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "quota_limits",
                schema: "backend",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    model_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hour_limit = table.Column<long>(type: "bigint", nullable: false),
                    day_limit = table.Column<long>(type: "bigint", nullable: false),
                    week_limit = table.Column<long>(type: "bigint", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quota_limits", x => new { x.user_id, x.model_id });
                    table.CheckConstraint("quota_limits_check_1", "hour_limit >= 0");
                    table.CheckConstraint("quota_limits_check_2", "day_limit >= 0");
                    table.CheckConstraint("quota_limits_check_3", "week_limit >= 0");
                    table.ForeignKey(
                        name: "fk_quota_limits_models_model_id",
                        column: x => x.model_id,
                        principalSchema: "backend",
                        principalTable: "models",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_quota_limits_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "backend",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "request_accounting",
                schema: "backend",
                columns: table => new
                {
                    request_id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_digest = table.Column<byte[]>(type: "bytea", nullable: false),
                    payload_fingerprint = table.Column<byte[]>(type: "bytea", nullable: false),
                    accepted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    model_id = table.Column<Guid>(type: "uuid", nullable: true),
                    finished_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    attempted = table.Column<bool>(type: "boolean", nullable: false, defaultValueSql: "false"),
                    usage_kind = table.Column<string>(type: "text", nullable: false, defaultValueSql: "'unknown'"),
                    input_tokens = table.Column<long>(type: "bigint", nullable: true),
                    output_tokens = table.Column<long>(type: "bigint", nullable: true),
                    charged_tokens = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "0")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_request_accounting", x => x.request_id);
                    table.CheckConstraint("request_accounting_check_1", "status IN ('queued','processing','completed','failed')");
                    table.CheckConstraint("request_accounting_check_2", "usage_kind IN ('actual','estimated','unknown')");
                    table.CheckConstraint("request_accounting_check_3", "input_tokens >= 0");
                    table.CheckConstraint("request_accounting_check_4", "output_tokens >= 0");
                    table.CheckConstraint("request_accounting_check_5", "charged_tokens >= 0");
                    table.CheckConstraint("request_accounting_check_6", "(status IN ('completed','failed')) = (finished_at IS NOT NULL)");
                    table.CheckConstraint("request_accounting_check_7", "usage_kind = 'unknown' OR (input_tokens IS NOT NULL AND output_tokens IS NOT NULL)");
                    table.CheckConstraint("request_accounting_check_8", "status <> 'completed' OR (model_id IS NOT NULL AND usage_kind <> 'unknown' AND charged_tokens = input_tokens + output_tokens)");
                    table.CheckConstraint("request_accounting_check_9", "status = 'completed' OR charged_tokens = 0");
                    table.ForeignKey(
                        name: "fk_request_accounting_models_model_id",
                        column: x => x.model_id,
                        principalSchema: "backend",
                        principalTable: "models",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_request_accounting_users_actor_id",
                        column: x => x.actor_id,
                        principalSchema: "backend",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "chats",
                schema: "backend",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    personal_owner_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    purge_after = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chats", x => x.id);
                    table.CheckConstraint("chats_check_1", "(project_id IS NULL) <> (personal_owner_id IS NULL)");
                    table.CheckConstraint("chats_check_2", "(deleted_at IS NULL AND purge_after IS NULL AND deleted_by IS NULL) OR (deleted_at IS NOT NULL AND purge_after >= deleted_at AND purge_after IS NOT NULL AND deleted_by IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_chats_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "backend",
                        principalTable: "projects",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_chats_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "backend",
                        principalTable: "users",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_chats_users_deleted_by",
                        column: x => x.deleted_by,
                        principalSchema: "backend",
                        principalTable: "users",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_chats_users_personal_owner_id",
                        column: x => x.personal_owner_id,
                        principalSchema: "backend",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "project_members",
                schema: "backend",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "text", nullable: false),
                    joined_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_members", x => new { x.project_id, x.user_id });
                    table.CheckConstraint("project_members_check_1", "role IN ('editor','viewer')");
                    table.ForeignKey(
                        name: "fk_project_members_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "backend",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_project_members_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "backend",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "quota_buckets",
                schema: "backend",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    model_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period = table.Column<string>(type: "text", nullable: false),
                    starts_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    used_tokens = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "0"),
                    reserved_tokens = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "0"),
                    last_reset_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quota_buckets", x => x.id);
                    table.CheckConstraint("quota_buckets_check_1", "period IN ('hour','day','week')");
                    table.CheckConstraint("quota_buckets_check_2", "used_tokens >= 0");
                    table.CheckConstraint("quota_buckets_check_3", "reserved_tokens >= 0");
                    table.CheckConstraint("quota_buckets_check_4", "ends_at > starts_at");
                    table.ForeignKey(
                        name: "fk_quota_buckets_quota_limits_user_id_model_id",
                        columns: x => new { x.user_id, x.model_id },
                        principalSchema: "backend",
                        principalTable: "quota_limits",
                        principalColumns: new[] { "user_id", "model_id" });
                });

            migrationBuilder.CreateTable(
                name: "quota_reservations",
                schema: "backend",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    model_id = table.Column<Guid>(type: "uuid", nullable: false),
                    input_estimate = table.Column<long>(type: "bigint", nullable: false),
                    output_estimate = table.Column<long>(type: "bigint", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    closed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quota_reservations", x => x.id);
                    table.CheckConstraint("quota_reservations_check_1", "input_estimate >= 0");
                    table.CheckConstraint("quota_reservations_check_2", "output_estimate >= 0");
                    table.CheckConstraint("quota_reservations_check_3", "state IN ('active','settled','released')");
                    table.CheckConstraint("quota_reservations_check_4", "(state = 'active') = (closed_at IS NULL)");
                    table.ForeignKey(
                        name: "fk_quota_reservations_models_model_id",
                        column: x => x.model_id,
                        principalSchema: "backend",
                        principalTable: "models",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_quota_reservations_request_accounting_request_id",
                        column: x => x.request_id,
                        principalSchema: "backend",
                        principalTable: "request_accounting",
                        principalColumn: "request_id");
                });

            migrationBuilder.CreateTable(
                name: "requests",
                schema: "backend",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    chat_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    stage = table.Column<string>(type: "text", nullable: true),
                    deadline_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    execution_id = table.Column<Guid>(type: "uuid", nullable: true),
                    worker_id = table.Column<string>(type: "text", nullable: true),
                    selection_mode = table.Column<string>(type: "text", nullable: false),
                    selected_model_id = table.Column<Guid>(type: "uuid", nullable: true),
                    selected_skill_ids = table.Column<Guid[]>(type: "uuid[]", nullable: false, defaultValueSql: "'{}'"),
                    dispatch_id = table.Column<Guid>(type: "uuid", nullable: true),
                    dispatch_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    dispatch_check_id = table.Column<string>(type: "text", nullable: true),
                    delivery = table.Column<string>(type: "text", nullable: true),
                    processing_config = table.Column<string>(type: "jsonb", nullable: true),
                    warnings = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'"),
                    error_code = table.Column<string>(type: "text", nullable: true),
                    finalize_fingerprint = table.Column<byte[]>(type: "bytea", nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_requests", x => x.id);
                    table.UniqueConstraint("ak_requests_id_chat_id", x => new { x.id, x.chat_id });
                    table.CheckConstraint("requests_check_1", "status IN ('queued','processing','completed','failed')");
                    table.CheckConstraint("requests_check_10", "status <> 'failed' OR error_code IS NOT NULL");
                    table.CheckConstraint("requests_check_2", "stage IN ('preparing','extracting','retrieving','compressing','masking','checking_quota','generating','restoring')");
                    table.CheckConstraint("requests_check_3", "selection_mode IN ('auto','manual')");
                    table.CheckConstraint("requests_check_4", "delivery IN ('not_sent','attempted_unknown','provider_responded')");
                    table.CheckConstraint("requests_check_5", "(selection_mode = 'manual') = (selected_model_id IS NOT NULL)");
                    table.CheckConstraint("requests_check_6", "(dispatch_id IS NULL) = (dispatch_at IS NULL)");
                    table.CheckConstraint("requests_check_7", "(dispatch_id IS NULL) = (dispatch_check_id IS NULL)");
                    table.CheckConstraint("requests_check_8", "delivery IS NULL OR dispatch_id IS NOT NULL");
                    table.CheckConstraint("requests_check_9", "status <> 'completed' OR dispatch_id IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_requests_chats_chat_id",
                        column: x => x.chat_id,
                        principalSchema: "backend",
                        principalTable: "chats",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_requests_models_selected_model_id",
                        column: x => x.selected_model_id,
                        principalSchema: "backend",
                        principalTable: "models",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_requests_request_accounting_id",
                        column: x => x.id,
                        principalSchema: "backend",
                        principalTable: "request_accounting",
                        principalColumn: "request_id");
                });

            migrationBuilder.CreateTable(
                name: "quota_reservation_items",
                schema: "backend",
                columns: table => new
                {
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bucket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reserved_tokens = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quota_reservation_items", x => new { x.reservation_id, x.bucket_id });
                    table.CheckConstraint("quota_reservation_items_check_1", "reserved_tokens >= 0");
                    table.ForeignKey(
                        name: "fk_quota_reservation_items_quota_buckets_bucket_id",
                        column: x => x.bucket_id,
                        principalSchema: "backend",
                        principalTable: "quota_buckets",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_quota_reservation_items_quota_reservations_reservation_id",
                        column: x => x.reservation_id,
                        principalSchema: "backend",
                        principalTable: "quota_reservations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "dlp_checks",
                schema: "backend",
                columns: table => new
                {
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    check_id = table.Column<string>(type: "text", nullable: false),
                    model_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    payload_sha256 = table.Column<string>(type: "text", nullable: true),
                    replacement_count = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "0"),
                    triggered_rule_ids = table.Column<string[]>(type: "text[]", nullable: false, defaultValueSql: "'{}'"),
                    entity_counts = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'"),
                    error_code = table.Column<string>(type: "text", nullable: true),
                    event_fingerprint = table.Column<byte[]>(type: "bytea", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dlp_checks", x => new { x.request_id, x.check_id });
                    table.CheckConstraint("dlp_checks_check_1", "status IN ('done','failed')");
                    table.CheckConstraint("dlp_checks_check_2", "payload_sha256 ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("dlp_checks_check_3", "replacement_count >= 0");
                    table.CheckConstraint("dlp_checks_check_4", "status <> 'done' OR payload_sha256 IS NOT NULL");
                    table.CheckConstraint("dlp_checks_check_5", "status <> 'failed' OR error_code IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_dlp_checks_models_model_id",
                        column: x => x.model_id,
                        principalSchema: "backend",
                        principalTable: "models",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_dlp_checks_requests_request_id",
                        column: x => x.request_id,
                        principalSchema: "backend",
                        principalTable: "requests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "messages",
                schema: "backend",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    chat_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "text", nullable: false),
                    text = table.Column<string>(type: "text", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: true),
                    author_label = table.Column<string>(type: "text", nullable: true),
                    model_id = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<string>(type: "text", nullable: false, defaultValueSql: "'v1'"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    index_job_id = table.Column<Guid>(type: "uuid", nullable: true),
                    index_status = table.Column<string>(type: "text", nullable: false, defaultValueSql: "'not_started'"),
                    index_deadline_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    index_error_code = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_messages", x => x.id);
                    table.CheckConstraint("messages_check_1", "role IN ('user','assistant')");
                    table.CheckConstraint("messages_check_2", "index_status IN ('not_started','queued','processing','indexed','failed')");
                    table.CheckConstraint("messages_check_3", "(role = 'user' AND author_id IS NOT NULL AND author_label IS NOT NULL AND model_id IS NULL) OR (role = 'assistant' AND author_id IS NULL AND model_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_messages_models_model_id",
                        column: x => x.model_id,
                        principalSchema: "backend",
                        principalTable: "models",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_messages_requests_request_id_chat_id",
                        columns: x => new { x.request_id, x.chat_id },
                        principalSchema: "backend",
                        principalTable: "requests",
                        principalColumns: new[] { "id", "chat_id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_messages_users_author_id",
                        column: x => x.author_id,
                        principalSchema: "backend",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "request_files",
                schema: "backend",
                columns: table => new
                {
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ordinal = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_request_files", x => new { x.request_id, x.file_id });
                    table.CheckConstraint("request_files_check_1", "ordinal >= 0");
                    table.ForeignKey(
                        name: "fk_request_files_requests_request_id",
                        column: x => x.request_id,
                        principalSchema: "backend",
                        principalTable: "requests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "request_sources",
                schema: "backend",
                columns: table => new
                {
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ordinal = table.Column<int>(type: "integer", nullable: false),
                    source_kind = table.Column<string>(type: "text", nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<string>(type: "text", nullable: false),
                    chat_id = table.Column<Guid>(type: "uuid", nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    locator = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_request_sources", x => new { x.request_id, x.ordinal });
                    table.CheckConstraint("request_sources_check_1", "ordinal >= 0");
                    table.CheckConstraint("request_sources_check_2", "source_kind IN ('message','file')");
                    table.ForeignKey(
                        name: "fk_request_sources_requests_request_id",
                        column: x => x.request_id,
                        principalSchema: "backend",
                        principalTable: "requests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "chats_personal_idx",
                schema: "backend",
                table: "chats",
                columns: new[] { "personal_owner_id", "updated_at", "id" },
                descending: new[] { false, true, false },
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "chats_project_idx",
                schema: "backend",
                table: "chats",
                columns: new[] { "project_id", "updated_at", "id" },
                descending: new[] { false, true, false },
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "chats_purge_idx",
                schema: "backend",
                table: "chats",
                column: "purge_after",
                filter: "deleted_at IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_chats_created_by",
                schema: "backend",
                table: "chats",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_chats_deleted_by",
                schema: "backend",
                table: "chats",
                column: "deleted_by");

            migrationBuilder.CreateIndex(
                name: "ix_dlp_checks_model_id",
                schema: "backend",
                table: "dlp_checks",
                column: "model_id");

            migrationBuilder.CreateIndex(
                name: "ix_messages_author_id",
                schema: "backend",
                table: "messages",
                column: "author_id");

            migrationBuilder.CreateIndex(
                name: "ix_messages_index_job_id",
                schema: "backend",
                table: "messages",
                column: "index_job_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_messages_model_id",
                schema: "backend",
                table: "messages",
                column: "model_id");

            migrationBuilder.CreateIndex(
                name: "ix_messages_request_id_chat_id",
                schema: "backend",
                table: "messages",
                columns: new[] { "request_id", "chat_id" });

            migrationBuilder.CreateIndex(
                name: "ix_messages_request_id_role",
                schema: "backend",
                table: "messages",
                columns: new[] { "request_id", "role" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "messages_history_idx",
                schema: "backend",
                table: "messages",
                columns: new[] { "chat_id", "created_at", "id" });

            migrationBuilder.CreateIndex(
                name: "messages_index_deadline_idx",
                schema: "backend",
                table: "messages",
                column: "index_deadline_at",
                filter: "index_status IN ('queued','processing')");

            migrationBuilder.CreateIndex(
                name: "project_members_user_idx",
                schema: "backend",
                table: "project_members",
                columns: new[] { "user_id", "project_id" });

            migrationBuilder.CreateIndex(
                name: "ix_projects_deleted_by",
                schema: "backend",
                table: "projects",
                column: "deleted_by");

            migrationBuilder.CreateIndex(
                name: "projects_owner_idx",
                schema: "backend",
                table: "projects",
                column: "owner_id",
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_quota_buckets_user_id_model_id_period_starts_at",
                schema: "backend",
                table: "quota_buckets",
                columns: new[] { "user_id", "model_id", "period", "starts_at" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_quota_limits_model_id",
                schema: "backend",
                table: "quota_limits",
                column: "model_id");

            migrationBuilder.CreateIndex(
                name: "quota_items_bucket_idx",
                schema: "backend",
                table: "quota_reservation_items",
                column: "bucket_id");

            migrationBuilder.CreateIndex(
                name: "ix_quota_reservations_model_id",
                schema: "backend",
                table: "quota_reservations",
                column: "model_id");

            migrationBuilder.CreateIndex(
                name: "ix_quota_reservations_request_id",
                schema: "backend",
                table: "quota_reservations",
                column: "request_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "accounting_time_idx",
                schema: "backend",
                table: "request_accounting",
                columns: new[] { "accepted_at", "model_id" });

            migrationBuilder.CreateIndex(
                name: "accounting_user_time_idx",
                schema: "backend",
                table: "request_accounting",
                columns: new[] { "actor_id", "accepted_at", "model_id" });

            migrationBuilder.CreateIndex(
                name: "ix_request_accounting_actor_id_idempotency_digest",
                schema: "backend",
                table: "request_accounting",
                columns: new[] { "actor_id", "idempotency_digest" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_request_accounting_model_id",
                schema: "backend",
                table: "request_accounting",
                column: "model_id");

            migrationBuilder.CreateIndex(
                name: "ix_request_files_request_id_ordinal",
                schema: "backend",
                table: "request_files",
                columns: new[] { "request_id", "ordinal" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "request_files_file_idx",
                schema: "backend",
                table: "request_files",
                column: "file_id");

            migrationBuilder.CreateIndex(
                name: "request_sources_reverse_idx",
                schema: "backend",
                table: "request_sources",
                columns: new[] { "source_kind", "source_id" });

            migrationBuilder.CreateIndex(
                name: "requests_one_active_chat",
                schema: "backend",
                table: "requests",
                column: "chat_id",
                unique: true,
                filter: "status IN ('queued','processing')");

            migrationBuilder.CreateIndex(
                name: "ix_requests_dispatch_id",
                schema: "backend",
                table: "requests",
                column: "dispatch_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_requests_execution_id",
                schema: "backend",
                table: "requests",
                column: "execution_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_requests_selected_model_id",
                schema: "backend",
                table: "requests",
                column: "selected_model_id");

            migrationBuilder.CreateIndex(
                name: "requests_chat_idx",
                schema: "backend",
                table: "requests",
                column: "chat_id");

            migrationBuilder.CreateIndex(
                name: "requests_deadline_idx",
                schema: "backend",
                table: "requests",
                column: "deadline_at",
                filter: "status IN ('queued','processing')");

            migrationBuilder.Sql("""
                ALTER TABLE backend.requests ADD CONSTRAINT dispatch_check_fk
                FOREIGN KEY(id, dispatch_check_id) REFERENCES backend.dlp_checks(request_id, check_id)
                DEFERRABLE INITIALLY DEFERRED;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE backend.requests DROP CONSTRAINT dispatch_check_fk");

            migrationBuilder.DropTable(
                name: "dlp_checks",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "messages",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "project_members",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "quota_reservation_items",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "request_files",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "request_sources",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "quota_buckets",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "quota_reservations",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "requests",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "quota_limits",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "chats",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "request_accounting",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "projects",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "models",
                schema: "backend");
        }
    }
}
