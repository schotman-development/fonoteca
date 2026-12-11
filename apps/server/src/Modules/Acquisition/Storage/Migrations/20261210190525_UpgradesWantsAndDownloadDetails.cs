using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Acquisition.Storage.Migrations
{
    /// <inheritdoc />
    public partial class UpgradesWantsAndDownloadDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_downloads_ProviderId_AlbumId",
                schema: "acquisition",
                table: "downloads");

            migrationBuilder.AddColumn<long>(
                name: "BytesBase",
                schema: "acquisition",
                table: "downloads",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "BytesDone",
                schema: "acquisition",
                table: "downloads",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "BytesTotal",
                schema: "acquisition",
                table: "downloads",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "BytesTotalExact",
                schema: "acquisition",
                table: "downloads",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "CoverUrl",
                schema: "acquisition",
                table: "downloads",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FetchStarted",
                schema: "acquisition",
                table: "downloads",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FiledAlbumId",
                schema: "acquisition",
                table: "downloads",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FiledRootId",
                schema: "acquisition",
                table: "downloads",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Format",
                schema: "acquisition",
                table: "downloads",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReplacesJson",
                schema: "acquisition",
                table: "downloads",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Year",
                schema: "acquisition",
                table: "downloads",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "upgrade_matches",
                schema: "acquisition",
                columns: table => new
                {
                    AlbumId = table.Column<string>(type: "text", nullable: false),
                    ProviderId = table.Column<string>(type: "text", nullable: false),
                    Attempted = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Answered = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    OfferJson = table.Column<string>(type: "text", nullable: true),
                    Problem = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_upgrade_matches", x => new { x.AlbumId, x.ProviderId });
                });

            migrationBuilder.CreateTable(
                name: "wants",
                schema: "acquisition",
                columns: table => new
                {
                    AccountId = table.Column<string>(type: "text", nullable: false),
                    ArtistKey = table.Column<string>(type: "text", nullable: false),
                    TitleKey = table.Column<string>(type: "text", nullable: false),
                    Artist = table.Column<string>(type: "text", nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: true),
                    ReleaseGroupId = table.Column<string>(type: "text", nullable: true),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wants", x => new { x.AccountId, x.ArtistKey, x.TitleKey });
                });

            migrationBuilder.CreateIndex(
                name: "IX_downloads_ProviderId_AlbumId",
                schema: "acquisition",
                table: "downloads",
                columns: new[] { "ProviderId", "AlbumId" },
                unique: true,
                filter: "\"State\" IN ('Queued', 'Fetching', 'AwaitingAnswer', 'Filing', 'Paused')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "upgrade_matches",
                schema: "acquisition");

            migrationBuilder.DropTable(
                name: "wants",
                schema: "acquisition");

            migrationBuilder.DropIndex(
                name: "IX_downloads_ProviderId_AlbumId",
                schema: "acquisition",
                table: "downloads");

            migrationBuilder.DropColumn(
                name: "BytesBase",
                schema: "acquisition",
                table: "downloads");

            migrationBuilder.DropColumn(
                name: "BytesDone",
                schema: "acquisition",
                table: "downloads");

            migrationBuilder.DropColumn(
                name: "BytesTotal",
                schema: "acquisition",
                table: "downloads");

            migrationBuilder.DropColumn(
                name: "BytesTotalExact",
                schema: "acquisition",
                table: "downloads");

            migrationBuilder.DropColumn(
                name: "CoverUrl",
                schema: "acquisition",
                table: "downloads");

            migrationBuilder.DropColumn(
                name: "FetchStarted",
                schema: "acquisition",
                table: "downloads");

            migrationBuilder.DropColumn(
                name: "FiledAlbumId",
                schema: "acquisition",
                table: "downloads");

            migrationBuilder.DropColumn(
                name: "FiledRootId",
                schema: "acquisition",
                table: "downloads");

            migrationBuilder.DropColumn(
                name: "Format",
                schema: "acquisition",
                table: "downloads");

            migrationBuilder.DropColumn(
                name: "ReplacesJson",
                schema: "acquisition",
                table: "downloads");

            migrationBuilder.DropColumn(
                name: "Year",
                schema: "acquisition",
                table: "downloads");

            migrationBuilder.CreateIndex(
                name: "IX_downloads_ProviderId_AlbumId",
                schema: "acquisition",
                table: "downloads",
                columns: new[] { "ProviderId", "AlbumId" },
                unique: true,
                filter: "\"State\" IN ('Queued', 'Fetching', 'AwaitingAnswer', 'Filing')");
        }
    }
}
