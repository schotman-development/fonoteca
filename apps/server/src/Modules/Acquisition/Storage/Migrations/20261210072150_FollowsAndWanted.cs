using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Acquisition.Storage.Migrations
{
    /// <inheritdoc />
    public partial class FollowsAndWanted : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dismissed",
                schema: "acquisition",
                columns: table => new
                {
                    AccountId = table.Column<string>(type: "text", nullable: false),
                    ArtistKey = table.Column<string>(type: "text", nullable: false),
                    TitleKey = table.Column<string>(type: "text", nullable: false),
                    Artist = table.Column<string>(type: "text", nullable: false),
                    Title = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dismissed", x => new { x.AccountId, x.ArtistKey, x.TitleKey });
                });

            migrationBuilder.CreateTable(
                name: "follows",
                schema: "acquisition",
                columns: table => new
                {
                    AccountId = table.Column<string>(type: "text", nullable: false),
                    Key = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_follows", x => new { x.AccountId, x.Key });
                });

            migrationBuilder.CreateTable(
                name: "searches",
                schema: "acquisition",
                columns: table => new
                {
                    ArtistKey = table.Column<string>(type: "text", nullable: false),
                    ProviderId = table.Column<string>(type: "text", nullable: false),
                    Answered = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResultsJson = table.Column<string>(type: "text", nullable: false),
                    Problem = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_searches", x => new { x.ArtistKey, x.ProviderId });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dismissed",
                schema: "acquisition");

            migrationBuilder.DropTable(
                name: "follows",
                schema: "acquisition");

            migrationBuilder.DropTable(
                name: "searches",
                schema: "acquisition");
        }
    }
}
