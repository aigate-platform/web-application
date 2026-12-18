using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gateway.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class FileAccessRevocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "file_access_revocations",
                schema: "backend",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    file_id = table.Column<Guid>(type: "uuid", nullable: false),
                    chat_id = table.Column<Guid>(type: "uuid", nullable: true),
                    revoked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_file_access_revocations", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_file_access_revocations_file_id_chat_id",
                schema: "backend",
                table: "file_access_revocations",
                columns: new[] { "file_id", "chat_id" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "file_access_revocations",
                schema: "backend");
        }
    }
}
