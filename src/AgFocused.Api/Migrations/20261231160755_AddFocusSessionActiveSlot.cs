using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFocused.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddFocusSessionActiveSlot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "active_slot",
                table: "sessions",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE sessions SET active_slot = 1 WHERE status IN ('starting', 'active', 'restoring')");

            migrationBuilder.CreateIndex(
                name: "IX_sessions_active_slot",
                table: "sessions",
                column: "active_slot",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_sessions_active_slot",
                table: "sessions");

            migrationBuilder.DropColumn(
                name: "active_slot",
                table: "sessions");
        }
    }
}
