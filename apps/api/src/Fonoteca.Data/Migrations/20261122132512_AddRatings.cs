using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRatings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Ratings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordingId = table.Column<Guid>(type: "uuid", nullable: true),
                    MediaFileId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReleaseGroupId = table.Column<Guid>(type: "uuid", nullable: true),
                    ArtistId = table.Column<Guid>(type: "uuid", nullable: true),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Value = table.Column<int>(type: "integer", nullable: false),
                    RatedUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ratings", x => x.Id);
                    table.CheckConstraint("CK_Ratings_Value", "\"Value\" BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_Ratings_Artists_ArtistId",
                        column: x => x.ArtistId,
                        principalTable: "Artists",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Ratings_AspNetUsers_AccountId",
                        column: x => x.AccountId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Ratings_MediaFiles_MediaFileId",
                        column: x => x.MediaFileId,
                        principalTable: "MediaFiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Ratings_Recordings_RecordingId",
                        column: x => x.RecordingId,
                        principalTable: "Recordings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Ratings_ReleaseGroups_ReleaseGroupId",
                        column: x => x.ReleaseGroupId,
                        principalTable: "ReleaseGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Ratings_AccountId_ArtistId",
                table: "Ratings",
                columns: new[] { "AccountId", "ArtistId" },
                unique: true,
                filter: "\"ArtistId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Ratings_AccountId_MediaFileId",
                table: "Ratings",
                columns: new[] { "AccountId", "MediaFileId" },
                unique: true,
                filter: "\"MediaFileId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Ratings_AccountId_RecordingId",
                table: "Ratings",
                columns: new[] { "AccountId", "RecordingId" },
                unique: true,
                filter: "\"RecordingId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Ratings_AccountId_ReleaseGroupId",
                table: "Ratings",
                columns: new[] { "AccountId", "ReleaseGroupId" },
                unique: true,
                filter: "\"ReleaseGroupId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Ratings_ArtistId",
                table: "Ratings",
                column: "ArtistId");

            migrationBuilder.CreateIndex(
                name: "IX_Ratings_MediaFileId",
                table: "Ratings",
                column: "MediaFileId");

            migrationBuilder.CreateIndex(
                name: "IX_Ratings_RecordingId",
                table: "Ratings",
                column: "RecordingId");

            migrationBuilder.CreateIndex(
                name: "IX_Ratings_ReleaseGroupId",
                table: "Ratings",
                column: "ReleaseGroupId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Ratings");
        }
    }
}
