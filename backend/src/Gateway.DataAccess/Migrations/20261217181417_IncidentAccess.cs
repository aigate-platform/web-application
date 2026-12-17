using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gateway.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class IncidentAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "incidents",
                schema: "backend",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    request_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    event_key = table.Column<string>(type: "text", nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    model_id = table.Column<Guid>(type: "uuid", nullable: true),
                    replacement_count = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "0"),
                    rule_ids = table.Column<string[]>(type: "text[]", nullable: false, defaultValueSql: "'{}'"),
                    error_code = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_incidents", x => x.id);
                    table.CheckConstraint("incidents_kind_check", "kind IN ('dlp_detection','technical_error')");
                    table.CheckConstraint("incidents_replacements_check", "replacement_count >= 0");
                    table.ForeignKey(
                        name: "fk_incidents_models_model_id",
                        column: x => x.model_id,
                        principalSchema: "backend",
                        principalTable: "models",
                        principalColumn: "id");
                    table.ForeignKey(
                        name: "fk_incidents_requests_request_id",
                        column: x => x.request_id,
                        principalSchema: "backend",
                        principalTable: "requests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_incidents_users_actor_id",
                        column: x => x.actor_id,
                        principalSchema: "backend",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.CreateIndex(
                name: "incidents_one_detection",
                schema: "backend",
                table: "incidents",
                column: "request_id",
                unique: true,
                filter: "kind = 'dlp_detection'");

            migrationBuilder.CreateIndex(
                name: "ix_incidents_actor_id_model_id_created_at",
                schema: "backend",
                table: "incidents",
                columns: new[] { "actor_id", "model_id", "created_at" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "ix_incidents_created_at_id",
                schema: "backend",
                table: "incidents",
                columns: new[] { "created_at", "id" },
                descending: new[] { true, false });

            migrationBuilder.CreateIndex(
                name: "ix_incidents_expires_at",
                schema: "backend",
                table: "incidents",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_incidents_model_id",
                schema: "backend",
                table: "incidents",
                column: "model_id");

            migrationBuilder.CreateIndex(
                name: "ix_incidents_request_id_kind_event_key",
                schema: "backend",
                table: "incidents",
                columns: new[] { "request_id", "kind", "event_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_incidents_rule_ids",
                schema: "backend",
                table: "incidents",
                column: "rule_ids")
                .Annotation("Npgsql:IndexMethod", "gin");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "incidents",
                schema: "backend");
        }
    }
}
