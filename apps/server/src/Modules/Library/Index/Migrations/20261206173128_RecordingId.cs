using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Library.Index.Migrations
{
    /// <inheritdoc />
    public partial class RecordingId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RecordingId",
                schema: "library",
                table: "Songs",
                type: "text",
                nullable: true,
                computedColumnSql: "\"Song\" ->> 'MusicBrainzId'",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_Songs_RecordingId",
                schema: "library",
                table: "Songs",
                column: "RecordingId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Songs_RecordingId",
                schema: "library",
                table: "Songs");

            migrationBuilder.DropColumn(
                name: "RecordingId",
                schema: "library",
                table: "Songs");
        }
    }
}
