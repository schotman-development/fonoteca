using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Acquisition.Storage.Migrations
{
    /// <inheritdoc />
    public partial class Downloads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "acquisition");

            migrationBuilder.CreateTable(
                name: "downloads",
                schema: "acquisition",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderId = table.Column<string>(type: "text", nullable: false),
                    AlbumId = table.Column<string>(type: "text", nullable: false),
                    Artist = table.Column<string>(type: "text", nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    AlbumJson = table.Column<string>(type: "text", nullable: false),
                    TrackIds = table.Column<string[]>(type: "text[]", nullable: true),
                    State = table.Column<string>(type: "text", nullable: false),
                    Progress = table.Column<double>(type: "double precision", nullable: false),
                    Message = table.Column<string>(type: "text", nullable: true),
                    ProviderDownloadId = table.Column<string>(type: "text", nullable: true),
                    Held = table.Column<string[]>(type: "text[]", nullable: false),
                    FiledTo = table.Column<string>(type: "text", nullable: true),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Updated = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_downloads", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_downloads_ProviderId_AlbumId",
                schema: "acquisition",
                table: "downloads",
                columns: new[] { "ProviderId", "AlbumId" },
                unique: true,
                filter: "\"State\" IN ('Queued', 'Fetching', 'AwaitingAnswer', 'Filing')");

            migrationBuilder.CreateIndex(
                name: "IX_downloads_State",
                schema: "acquisition",
                table: "downloads",
                column: "State");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "downloads",
                schema: "acquisition");
        }
    }
}
