using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gateway.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class NotificationsAndAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "audit_events",
                schema: "backend",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_label = table.Column<string>(type: "text", nullable: false),
                    action = table.Column<string>(type: "text", nullable: false),
                    target_kind = table.Column<string>(type: "text", nullable: false),
                    target_id = table.Column<string>(type: "text", nullable: false),
                    safe_details = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'::jsonb"),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_events", x => x.id);
                    table.ForeignKey(
                        name: "fk_audit_events_users_actor_id",
                        column: x => x.actor_id,
                        principalSchema: "backend",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "notifications",
                schema: "backend",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    incident_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kind = table.Column<string>(type: "text", nullable: false),
                    quota_bucket_id = table.Column<Guid>(type: "uuid", nullable: true),
                    threshold_percent = table.Column<int>(type: "integer", nullable: true),
                    recipient_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    read_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_notifications", x => x.id);
                    table.CheckConstraint("notifications_kind_check", "kind IN ('dlp_masking','dlp_error','quota_warning')");
                    table.CheckConstraint("notifications_source_check", "(kind = 'quota_warning' AND incident_id IS NULL AND quota_bucket_id IS NOT NULL AND threshold_percent IS NOT NULL)\nOR (kind IN ('dlp_masking','dlp_error') AND incident_id IS NOT NULL AND quota_bucket_id IS NULL AND threshold_percent IS NULL)");
                    table.CheckConstraint("notifications_threshold_check", "threshold_percent BETWEEN 1 AND 100");
                    table.ForeignKey(
                        name: "fk_notifications_incidents_incident_id",
                        column: x => x.incident_id,
                        principalSchema: "backend",
                        principalTable: "incidents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_notifications_quota_buckets_quota_bucket_id",
                        column: x => x.quota_bucket_id,
                        principalSchema: "backend",
                        principalTable: "quota_buckets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_notifications_users_recipient_id",
                        column: x => x.recipient_id,
                        principalSchema: "backend",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "audit_expiry_idx",
                schema: "backend",
                table: "audit_events",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "audit_target_idx",
                schema: "backend",
                table: "audit_events",
                columns: new[] { "target_kind", "target_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "audit_time_idx",
                schema: "backend",
                table: "audit_events",
                columns: new[] { "created_at", "id" },
                descending: new[] { true, false });

            migrationBuilder.CreateIndex(
                name: "ix_audit_events_actor_id",
                schema: "backend",
                table: "audit_events",
                column: "actor_id");

            migrationBuilder.CreateIndex(
                name: "ix_notifications_incident_id_recipient_id",
                schema: "backend",
                table: "notifications",
                columns: new[] { "incident_id", "recipient_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_notifications_quota_bucket_id",
                schema: "backend",
                table: "notifications",
                column: "quota_bucket_id");

            migrationBuilder.CreateIndex(
                name: "ix_notifications_recipient_id_quota_bucket_id_threshold_percent",
                schema: "backend",
                table: "notifications",
                columns: new[] { "recipient_id", "quota_bucket_id", "threshold_percent" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "notifications_inbox_idx",
                schema: "backend",
                table: "notifications",
                columns: new[] { "recipient_id", "created_at", "id" },
                descending: new[] { false, true, false });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_events",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "notifications",
                schema: "backend");
        }
    }
}
