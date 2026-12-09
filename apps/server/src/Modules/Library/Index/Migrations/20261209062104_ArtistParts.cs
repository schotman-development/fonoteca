using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Library.Index.Migrations
{
    /// <inheritdoc />
    public partial class ArtistParts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Parts",
                schema: "library",
                table: "Artists",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            // A row without its parts would show every folder's spelling; the scan at start writes them again.
            migrationBuilder.Sql("DELETE FROM library.\"Artists\";");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Parts",
                schema: "library",
                table: "Artists");
        }
    }
}
