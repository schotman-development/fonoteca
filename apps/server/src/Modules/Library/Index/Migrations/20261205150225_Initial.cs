using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Library.Index.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "library");

            migrationBuilder.CreateTable(
                name: "Albums",
                schema: "library",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    RootId = table.Column<int>(type: "integer", nullable: false),
                    FolderId = table.Column<string>(type: "text", nullable: true),
                    SortKey = table.Column<string>(type: "text", nullable: false),
                    ArtistSortKey = table.Column<string>(type: "text", nullable: false),
                    SearchText = table.Column<string>(type: "text", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: true),
                    Added = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    GenreKeys = table.Column<string[]>(type: "text[]", nullable: false),
                    ArtistIds = table.Column<string[]>(type: "text[]", nullable: false),
                    CoverPath = table.Column<string>(type: "text", nullable: true),
                    PicturePath = table.Column<string>(type: "text", nullable: true),
                    Summary = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Albums", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Artists",
                schema: "library",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    SortKey = table.Column<string>(type: "text", nullable: false),
                    SearchText = table.Column<string>(type: "text", nullable: false),
                    ImageRootId = table.Column<int>(type: "integer", nullable: true),
                    ImagePath = table.Column<string>(type: "text", nullable: true),
                    Summary = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Artists", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Folders",
                schema: "library",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    RootId = table.Column<int>(type: "integer", nullable: false),
                    ParentId = table.Column<string>(type: "text", nullable: true),
                    Path = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    SortKey = table.Column<string>(type: "text", nullable: false),
                    Added = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IsAlbum = table.Column<bool>(type: "boolean", nullable: false),
                    CoverPath = table.Column<string>(type: "text", nullable: true),
                    PicturePath = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Folders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Songs",
                schema: "library",
                columns: table => new
                {
                    Key = table.Column<string>(type: "text", nullable: false),
                    RootId = table.Column<int>(type: "integer", nullable: false),
                    Path = table.Column<string>(type: "text", nullable: false),
                    SongId = table.Column<string>(type: "text", nullable: false),
                    AlbumId = table.Column<string>(type: "text", nullable: true),
                    FolderId = table.Column<string>(type: "text", nullable: true),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    Modified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Added = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Disc = table.Column<int>(type: "integer", nullable: false),
                    Track = table.Column<int>(type: "integer", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: true),
                    Genres = table.Column<string[]>(type: "text[]", nullable: false),
                    GenreKeys = table.Column<string[]>(type: "text[]", nullable: false),
                    ArtistIds = table.Column<string[]>(type: "text[]", nullable: false),
                    TitleKey = table.Column<string>(type: "text", nullable: false),
                    ArtistKey = table.Column<string>(type: "text", nullable: false),
                    SearchText = table.Column<string>(type: "text", nullable: false),
                    CoverPath = table.Column<string>(type: "text", nullable: true),
                    Song = table.Column<string>(type: "jsonb", nullable: false),
                    Facts = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Songs", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "State",
                schema: "library",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    LastChanged = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_State", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Folders_ParentId",
                schema: "library",
                table: "Folders",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_Songs_AlbumId",
                schema: "library",
                table: "Songs",
                column: "AlbumId");

            migrationBuilder.CreateIndex(
                name: "IX_Songs_FolderId",
                schema: "library",
                table: "Songs",
                column: "FolderId");

            migrationBuilder.CreateIndex(
                name: "IX_Songs_SongId",
                schema: "library",
                table: "Songs",
                column: "SongId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Albums",
                schema: "library");

            migrationBuilder.DropTable(
                name: "Artists",
                schema: "library");

            migrationBuilder.DropTable(
                name: "Folders",
                schema: "library");

            migrationBuilder.DropTable(
                name: "Songs",
                schema: "library");

            migrationBuilder.DropTable(
                name: "State",
                schema: "library");
        }
    }
}
