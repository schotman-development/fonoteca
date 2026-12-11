using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Library.Index.Migrations
{
    /// <inheritdoc />
    public partial class AlbumAndFileFormats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "BitDepth",
                schema: "library",
                table: "Songs",
                type: "integer",
                nullable: true,
                computedColumnSql: "(\"Facts\" ->> 'BitDepth')::integer",
                stored: true);

            migrationBuilder.AddColumn<int>(
                name: "BitRateKbps",
                schema: "library",
                table: "Songs",
                type: "integer",
                nullable: true,
                computedColumnSql: "(\"Facts\" ->> 'BitRateKbps')::integer",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "Codec",
                schema: "library",
                table: "Songs",
                type: "text",
                nullable: true,
                computedColumnSql: "lower(\"Facts\" ->> 'Codec')",
                stored: true);

            migrationBuilder.AddColumn<int>(
                name: "SamplingRate",
                schema: "library",
                table: "Songs",
                type: "integer",
                nullable: true,
                computedColumnSql: "(\"Facts\" ->> 'SamplingRate')::integer",
                stored: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasLabel",
                schema: "library",
                table: "Albums",
                type: "boolean",
                nullable: false,
                computedColumnSql: "coalesce(jsonb_array_length(\"Summary\" -> 'RecordLabels'), 0) > 0",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "MusicBrainzId",
                schema: "library",
                table: "Albums",
                type: "text",
                nullable: true,
                computedColumnSql: "\"Summary\" ->> 'MusicBrainzId'",
                stored: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BitDepth",
                schema: "library",
                table: "Songs");

            migrationBuilder.DropColumn(
                name: "BitRateKbps",
                schema: "library",
                table: "Songs");

            migrationBuilder.DropColumn(
                name: "Codec",
                schema: "library",
                table: "Songs");

            migrationBuilder.DropColumn(
                name: "SamplingRate",
                schema: "library",
                table: "Songs");

            migrationBuilder.DropColumn(
                name: "HasLabel",
                schema: "library",
                table: "Albums");

            migrationBuilder.DropColumn(
                name: "MusicBrainzId",
                schema: "library",
                table: "Albums");
        }
    }
}
