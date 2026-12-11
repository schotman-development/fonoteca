using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Library.Index.Migrations
{
    /// <inheritdoc />
    public partial class AnalysisOfFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Analysis",
                schema: "library",
                columns: table => new
                {
                    SongKey = table.Column<string>(type: "text", nullable: false),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    Modified = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IntegratedLufs = table.Column<double>(type: "double precision", nullable: true),
                    PeakDb = table.Column<double>(type: "double precision", nullable: true),
                    BitDepth = table.Column<int>(type: "integer", nullable: true),
                    MeasuredUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Analysis", x => x.SongKey);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Analysis",
                schema: "library");
        }
    }
}
