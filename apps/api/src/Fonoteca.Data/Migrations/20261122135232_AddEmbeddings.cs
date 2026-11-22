using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddEmbeddings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<float[]>(
                name: "Embedding",
                table: "MediaFiles",
                type: "real[]",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EmbeddingMeasuredUtc",
                table: "MediaFiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmbeddingModel",
                table: "MediaFiles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_MediaFiles_EmbeddingMeasuredUtc",
                table: "MediaFiles",
                column: "EmbeddingMeasuredUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MediaFiles_EmbeddingMeasuredUtc",
                table: "MediaFiles");

            migrationBuilder.DropColumn(
                name: "Embedding",
                table: "MediaFiles");

            migrationBuilder.DropColumn(
                name: "EmbeddingMeasuredUtc",
                table: "MediaFiles");

            migrationBuilder.DropColumn(
                name: "EmbeddingModel",
                table: "MediaFiles");
        }
    }
}
