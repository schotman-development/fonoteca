using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Activity.Storage.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "activity");

            migrationBuilder.CreateTable(
                name: "events",
                schema: "activity",
                columns: table => new
                {
                    Id = table.Column<string>(type: "text", nullable: false),
                    AtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Source = table.Column<string>(type: "text", nullable: false),
                    Sentence = table.Column<string>(type: "text", nullable: false),
                    CountsJson = table.Column<string>(type: "jsonb", nullable: false),
                    FollowUpKind = table.Column<string>(type: "text", nullable: true),
                    FollowUpTargetIds = table.Column<string[]>(type: "text[]", nullable: false),
                    ScopeKind = table.Column<string>(type: "text", nullable: true),
                    ScopeId = table.Column<string>(type: "text", nullable: true),
                    UndoneUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_events", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_events_AtUtc",
                schema: "activity",
                table: "events",
                column: "AtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_events_ScopeKind_ScopeId_AtUtc",
                schema: "activity",
                table: "events",
                columns: new[] { "ScopeKind", "ScopeId", "AtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_events_Source_AtUtc",
                schema: "activity",
                table: "events",
                columns: new[] { "Source", "AtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "events",
                schema: "activity");
        }
    }
}
