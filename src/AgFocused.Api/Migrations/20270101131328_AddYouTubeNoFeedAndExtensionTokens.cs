using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFocused.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddYouTubeNoFeedAndExtensionTokens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "youtube_no_feed",
                table: "client_profiles",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "extension_client_tokens",
                columns: table => new
                {
                    client_name = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    token_hash = table.Column<string>(type: "TEXT", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_extension_client_tokens", x => x.client_name);
                });

            migrationBuilder.CreateIndex(
                name: "IX_extension_client_tokens_token_hash",
                table: "extension_client_tokens",
                column: "token_hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "extension_client_tokens");

            migrationBuilder.DropColumn(
                name: "youtube_no_feed",
                table: "client_profiles");
        }
    }
}
