using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFocused.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddFocusSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "TEXT", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    ends_at = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                    clients = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "[]"),
                    snapshots_json = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "{}"),
                    applied_changes_json = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "{}"),
                    status = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "starting"),
                    end_reason = table.Column<string>(type: "TEXT", nullable: true),
                    stop_requested_at = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sessions", x => x.id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sessions");
        }
    }
}
