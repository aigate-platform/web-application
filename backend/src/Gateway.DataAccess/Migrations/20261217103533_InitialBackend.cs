using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gateway.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class InitialBackend : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "backend");

            migrationBuilder.CreateTable(
                name: "access_gate",
                schema: "backend",
                columns: table => new
                {
                    singleton = table.Column<bool>(type: "boolean", nullable: false, defaultValueSql: "true")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_access_gate", x => x.singleton);
                    table.CheckConstraint("access_gate_singleton_check", "singleton");
                });

            migrationBuilder.CreateTable(
                name: "users",
                schema: "backend",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    login = table.Column<string>(type: "text", nullable: true),
                    display_name = table.Column<string>(type: "text", nullable: false),
                    password_hash = table.Column<string>(type: "text", nullable: true),
                    role = table.Column<string>(type: "text", nullable: false),
                    is_primary_admin = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    must_change_password = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    blocked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    deleted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                    table.CheckConstraint("users_primary_check", "NOT is_primary_admin OR (role = 'administrator' AND blocked_at IS NULL AND deleted_at IS NULL)");
                    table.CheckConstraint("users_role_check", "role IN ('user','moderator','administrator')");
                    table.CheckConstraint("users_tombstone_check", "(deleted_at IS NULL AND login IS NOT NULL AND password_hash IS NOT NULL) OR (deleted_at IS NOT NULL AND login IS NULL AND password_hash IS NULL AND blocked_at IS NULL)");
                });

            migrationBuilder.CreateTable(
                name: "settings",
                schema: "backend",
                columns: table => new
                {
                    singleton = table.Column<bool>(type: "boolean", nullable: false, defaultValueSql: "true"),
                    system_prompt = table.Column<string>(type: "text", nullable: false),
                    library_limit_bytes = table.Column<long>(type: "bigint", nullable: false),
                    max_file_bytes = table.Column<long>(type: "bigint", nullable: false),
                    max_attachments = table.Column<int>(type: "integer", nullable: false),
                    compression = table.Column<string>(type: "jsonb", nullable: false),
                    caveman_mode = table.Column<string>(type: "text", nullable: false, defaultValue: "lite"),
                    chat_retention_seconds = table.Column<long>(type: "bigint", nullable: false),
                    incident_retention_seconds = table.Column<long>(type: "bigint", nullable: false),
                    audit_retention_seconds = table.Column<long>(type: "bigint", nullable: false),
                    context_retention_seconds = table.Column<long>(type: "bigint", nullable: false),
                    quota_warning_percentages = table.Column<int[]>(type: "integer[]", nullable: false),
                    quota_timezone = table.Column<string>(type: "text", nullable: false),
                    config_version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_settings", x => x.singleton);
                    table.CheckConstraint("settings_caveman_check", "caveman_mode IN ('off','lite','medium','strong')");
                    table.CheckConstraint("settings_compression_check", "jsonb_typeof(compression) = 'object'");
                    table.CheckConstraint("settings_file_limits_check", "library_limit_bytes > 0 AND max_file_bytes > 0 AND max_attachments > 0");
                    table.CheckConstraint("settings_retention_check", "chat_retention_seconds > 0 AND incident_retention_seconds > 0 AND audit_retention_seconds > 0 AND context_retention_seconds > 0");
                    table.CheckConstraint("settings_singleton_check", "singleton");
                    table.CheckConstraint("settings_version_check", "config_version > 0");
                    table.ForeignKey(
                        name: "fk_settings_users_updated_by",
                        column: x => x.updated_by,
                        principalSchema: "backend",
                        principalTable: "users",
                        principalColumn: "id");
                });

            migrationBuilder.InsertData(
                schema: "backend",
                table: "access_gate",
                column: "singleton",
                value: true);

            migrationBuilder.CreateIndex(
                name: "ix_settings_updated_by",
                schema: "backend",
                table: "settings",
                column: "updated_by");

            migrationBuilder.CreateIndex(
                name: "users_primary_uq",
                schema: "backend",
                table: "users",
                column: "is_primary_admin",
                unique: true,
                filter: "is_primary_admin");

            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX users_login_uq ON backend.users (lower(login)) WHERE deleted_at IS NULL;

                CREATE FUNCTION backend.protect_primary_identity() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF OLD.is_primary_admin AND (NOT NEW.is_primary_admin OR NEW.deleted_at IS NOT NULL
                            OR NEW.role <> 'administrator' OR NEW.blocked_at IS NOT NULL) THEN
                        RAISE EXCEPTION 'primary administrator is protected';
                    END IF;
                    IF NOT OLD.is_primary_admin AND NEW.is_primary_admin THEN
                        RAISE EXCEPTION 'primary administrator cannot be promoted';
                    END IF;
                    RETURN NEW;
                END;
                $$;
                CREATE TRIGGER users_primary_protection BEFORE UPDATE ON backend.users
                    FOR EACH ROW EXECUTE FUNCTION backend.protect_primary_identity();

                REVOKE ALL ON backend."__EFMigrationsHistory" FROM gateway_backend;
                REVOKE DELETE ON backend.users, backend.access_gate, backend.settings FROM gateway_backend;
                REVOKE INSERT ON backend.users FROM gateway_backend;
                GRANT INSERT (id, login, display_name, password_hash, role, must_change_password,
                    blocked_at, deleted_at, created_at, updated_at) ON backend.users TO gateway_backend;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "access_gate",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "settings",
                schema: "backend");

            migrationBuilder.DropTable(
                name: "users",
                schema: "backend");

            migrationBuilder.Sql("DROP FUNCTION backend.protect_primary_identity();");
        }
    }
}
