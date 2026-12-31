using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AgFocused.Api.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "client_profiles",
                columns: table => new
                {
                    client_name = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    services = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "[]"),
                    custom_domains = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "[]")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_client_profiles", x => x.client_name);
                });

            migrationBuilder.CreateTable(
                name: "settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    adguard_url = table.Column<string>(type: "TEXT", nullable: true),
                    adguard_username = table.Column<string>(type: "TEXT", nullable: true),
                    adguard_password_encrypted = table.Column<string>(type: "TEXT", nullable: true),
                    unlock_delay_sec = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 30),
                    unlock_prompt_text = table.Column<string>(type: "TEXT", nullable: false, defaultValue: "Czy na pewno chcesz zakończyć tryb skupienia?"),
                    admin_password_hash = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_settings", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "client_profiles");

            migrationBuilder.DropTable(
                name: "settings");
        }
    }
}
