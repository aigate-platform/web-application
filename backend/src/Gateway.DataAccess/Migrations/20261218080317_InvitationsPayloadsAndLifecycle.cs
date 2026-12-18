using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gateway.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class InvitationsPayloadsAndLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "invitations",
                schema: "backend",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    token_digest = table.Column<byte[]>(type: "bytea", nullable: false),
                    role = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    revoked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_invitations", x => x.id);
                    table.CheckConstraint("invitations_expiry_check", "expires_at > created_at");
                    table.CheckConstraint("invitations_role_check", "role IN ('editor','viewer')");
                    table.ForeignKey(
                        name: "fk_invitations_projects_project_id",
                        column: x => x.project_id,
                        principalSchema: "backend",
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_invitations_users_created_by",
                        column: x => x.created_by,
                        principalSchema: "backend",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "lifecycle_operations",
                schema: "backend",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    action = table.Column<string>(type: "text", nullable: false),
                    target_kind = table.Column<string>(type: "text", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_scope = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'{}'"),
                    file_state = table.Column<string>(type: "text", nullable: false, defaultValueSql: "'pending'"),
                    ml_state = table.Column<string>(type: "text", nullable: false, defaultValueSql: "'pending'"),
                    state = table.Column<string>(type: "text", nullable: false),
                    error_code = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    deadline_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lifecycle_operations", x => x.id);
                    table.CheckConstraint("lifecycle_action_check", "action IN ('hide','purge')");
                    table.CheckConstraint("lifecycle_file_state_check", "file_state IN ('pending','completed','failed','not_needed')");
                    table.CheckConstraint("lifecycle_ml_state_check", "ml_state IN ('pending','completed','failed','not_needed')");
                    table.CheckConstraint("lifecycle_state_check", "state IN ('pending','processing','completed','failed')");
                });

            migrationBuilder.CreateTable(
                name: "request_payloads",
                schema: "backend",
                columns: table => new
                {
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    check_id = table.Column<string>(type: "text", nullable: false),
                    ciphertext = table.Column<byte[]>(type: "bytea", nullable: false),
                    key_version = table.Column<string>(type: "text", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_request_payloads", x => new { x.request_id, x.check_id });
                    table.ForeignKey(
                        name: "fk_request_payloads_dlp_checks_request_id_check_id",
                        columns: x => new { x.request_id, x.check_id },
                        principalSchema: "backend",
                        principalTable: "dlp_checks",
                        principalColumns: new[] { "request_id", "check_id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "invitations_project_idx",
                schema: "backend",
                table: "invitations",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "ix_invitations_created_by",
                schema: "backend",
                table: "invitations",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_invitations_token_digest",
                schema: "backend",
                table: "invitations",
                column: "token_digest",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "lifecycle_pending_idx",
                schema: "backend",
                table: "lifecycle_operations",
                column: "deadline_at",
                filter: "state IN ('pending','processing')");

            migrationBuilder.CreateIndex(
                name: "payloads_expiry_idx",
                schema: "backend",
                table: "request_payloads",
                column: "expires_at");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "invitations",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "lifecycle_operations",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "request_payloads",
                schema: "backend");
        }
    }
}
