using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Fonoteca.Listening.Storage.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "listening");

            migrationBuilder.CreateTable(
                name: "accounts",
                schema: "listening",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    Username = table.Column<string>(type: "text", nullable: false),
                    FoldedName = table.Column<string>(type: "text", nullable: false),
                    Roles = table.Column<int>(type: "integer", nullable: false),
                    Email = table.Column<string>(type: "text", nullable: true),
                    MaximumBitRateKbps = table.Column<int>(type: "integer", nullable: false),
                    MusicRootIds = table.Column<int[]>(type: "integer[]", nullable: true),
                    Password = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_accounts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "hearts",
                schema: "listening",
                columns: table => new
                {
                    AccountId = table.Column<string>(type: "text", nullable: false),
                    ItemId = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hearts", x => new { x.AccountId, x.ItemId });
                    table.ForeignKey(
                        name: "FK_hearts_accounts_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "listening",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "play_queues",
                schema: "listening",
                columns: table => new
                {
                    AccountId = table.Column<string>(type: "text", nullable: false),
                    SongIds = table.Column<string[]>(type: "text[]", nullable: false),
                    CurrentIndex = table.Column<int>(type: "integer", nullable: true),
                    PositionMilliseconds = table.Column<long>(type: "bigint", nullable: false),
                    ChangedBy = table.Column<string>(type: "text", nullable: false),
                    Changed = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_play_queues", x => x.AccountId);
                    table.ForeignKey(
                        name: "FK_play_queues_accounts_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "listening",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "playlists",
                schema: "listening",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    OwnerId = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Comment = table.Column<string>(type: "text", nullable: false),
                    IsPublic = table.Column<bool>(type: "boolean", nullable: false),
                    SongIds = table.Column<string[]>(type: "text[]", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Changed = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_playlists", x => x.Id);
                    table.ForeignKey(
                        name: "FK_playlists_accounts_OwnerId",
                        column: x => x.OwnerId,
                        principalSchema: "listening",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "plays",
                schema: "listening",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AccountId = table.Column<string>(type: "text", nullable: false),
                    SongId = table.Column<string>(type: "text", nullable: false),
                    AlbumId = table.Column<string>(type: "text", nullable: true),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_plays", x => x.Id);
                    table.ForeignKey(
                        name: "FK_plays_accounts_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "listening",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ratings",
                schema: "listening",
                columns: table => new
                {
                    AccountId = table.Column<string>(type: "text", nullable: false),
                    ItemId = table.Column<string>(type: "text", nullable: false),
                    Value = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ratings", x => new { x.AccountId, x.ItemId });
                    table.ForeignKey(
                        name: "FK_ratings_accounts_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "listening",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_accounts_FoldedName",
                schema: "listening",
                table: "accounts",
                column: "FoldedName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_hearts_ItemId",
                schema: "listening",
                table: "hearts",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_playlists_OwnerId",
                schema: "listening",
                table: "playlists",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_plays_AccountId_AlbumId",
                schema: "listening",
                table: "plays",
                columns: new[] { "AccountId", "AlbumId" });

            migrationBuilder.CreateIndex(
                name: "IX_plays_AccountId_SongId",
                schema: "listening",
                table: "plays",
                columns: new[] { "AccountId", "SongId" });

            migrationBuilder.CreateIndex(
                name: "IX_plays_AlbumId",
                schema: "listening",
                table: "plays",
                column: "AlbumId");

            migrationBuilder.CreateIndex(
                name: "IX_ratings_ItemId",
                schema: "listening",
                table: "ratings",
                column: "ItemId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hearts",
                schema: "listening");

            migrationBuilder.DropTable(
                name: "play_queues",
                schema: "listening");

            migrationBuilder.DropTable(
                name: "playlists",
                schema: "listening");

            migrationBuilder.DropTable(
                name: "plays",
                schema: "listening");

            migrationBuilder.DropTable(
                name: "ratings",
                schema: "listening");

            migrationBuilder.DropTable(
                name: "accounts",
                schema: "listening");
        }
    }
}
