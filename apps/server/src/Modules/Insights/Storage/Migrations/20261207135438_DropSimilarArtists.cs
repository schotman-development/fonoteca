using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Insights.Storage.Migrations
{
    /// <inheritdoc />
    public partial class DropSimilarArtists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Similar",
                schema: "insights",
                table: "artists");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Similar",
                schema: "insights",
                table: "artists",
                type: "jsonb",
                nullable: false,
                defaultValue: "");
        }
    }
}
