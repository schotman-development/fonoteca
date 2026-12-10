using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Plugins.Storage.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "plugins");

            migrationBuilder.CreateTable(
                name: "enabled",
                schema: "plugins",
                columns: table => new
                {
                    PluginId = table.Column<string>(type: "text", nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_enabled", x => x.PluginId);
                });

            migrationBuilder.CreateTable(
                name: "settings",
                schema: "plugins",
                columns: table => new
                {
                    PluginId = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Value = table.Column<string>(type: "text", nullable: true),
                    SealedValue = table.Column<byte[]>(type: "bytea", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_settings", x => new { x.PluginId, x.Name });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "enabled",
                schema: "plugins");

            migrationBuilder.DropTable(
                name: "settings",
                schema: "plugins");
        }
    }
}
