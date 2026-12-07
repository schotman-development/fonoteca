using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Library.Index.Migrations
{
    /// <inheritdoc />
    public partial class ArtistMusicBrainzId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MusicBrainzId",
                schema: "library",
                table: "Artists",
                type: "text",
                nullable: true,
                computedColumnSql: "lower(\"Summary\" ->> 'MusicBrainzId')",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_Artists_MusicBrainzId",
                schema: "library",
                table: "Artists",
                column: "MusicBrainzId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Artists_MusicBrainzId",
                schema: "library",
                table: "Artists");

            migrationBuilder.DropColumn(
                name: "MusicBrainzId",
                schema: "library",
                table: "Artists");
        }
    }
}
