using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Omnia.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RefreshTokensAndClipSequence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Clips_UserId",
                table: "Clips");

            migrationBuilder.AddColumn<int>(
                name: "TokenVersion",
                table: "Users",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "Sequence",
                table: "Clips",
                type: "bigint",
                nullable: false,
                defaultValue: 0L)
                .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);

            // Adding an identity column assigns values in physical order. Re-number the existing
            // rows by CreatedAt so the timeline survives the upgrade, then advance the sequence.
            migrationBuilder.Sql(
                """
                WITH ordered AS (
                    SELECT "Id", row_number() OVER (ORDER BY "CreatedAt", "Id") AS rn
                    FROM "Clips"
                )
                UPDATE "Clips" c
                SET "Sequence" = ordered.rn
                FROM ordered
                WHERE c."Id" = ordered."Id";

                SELECT setval(
                    pg_get_serial_sequence('"Clips"', 'Sequence'),
                    COALESCE((SELECT MAX("Sequence") FROM "Clips"), 1),
                    (SELECT COUNT(*) > 0 FROM "Clips"));
                """);

            migrationBuilder.CreateTable(
                name: "RefreshTokens",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    TokenHash = table.Column<string>(type: "text", nullable: false),
                    DeviceId = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefreshTokens", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RefreshTokens_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Clips_UserId_Sequence",
                table: "Clips",
                columns: new[] { "UserId", "Sequence" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_TokenHash",
                table: "RefreshTokens",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_UserId",
                table: "RefreshTokens",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RefreshTokens");

            migrationBuilder.DropIndex(
                name: "IX_Clips_UserId_Sequence",
                table: "Clips");

            migrationBuilder.DropColumn(
                name: "TokenVersion",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "Sequence",
                table: "Clips");

            migrationBuilder.CreateIndex(
                name: "IX_Clips_UserId",
                table: "Clips",
                column: "UserId");
        }
    }
}
