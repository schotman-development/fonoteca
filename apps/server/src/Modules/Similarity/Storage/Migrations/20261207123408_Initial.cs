using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Similarity.Storage.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "similarity");

            migrationBuilder.CreateTable(
                name: "vectors",
                schema: "similarity",
                columns: table => new
                {
                    SongId = table.Column<string>(type: "text", nullable: false),
                    Model = table.Column<string>(type: "text", nullable: false),
                    Values = table.Column<float[]>(type: "real[]", nullable: true),
                    HeardAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_vectors", x => x.SongId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_vectors_Model",
                schema: "similarity",
                table: "vectors",
                column: "Model");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "vectors",
                schema: "similarity");
        }
    }
}
