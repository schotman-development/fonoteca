using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Listening.Storage.Migrations
{
    /// <inheritdoc />
    public partial class WaitingPlaysFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SentThroughPlayId",
                schema: "listening",
                table: "listenbrainz_links");

            migrationBuilder.AddColumn<bool>(
                name: "IsWaitingToBeSent",
                schema: "listening",
                table: "plays",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsWaitingToBeSent",
                schema: "listening",
                table: "plays");

            migrationBuilder.AddColumn<long>(
                name: "SentThroughPlayId",
                schema: "listening",
                table: "listenbrainz_links",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }
    }
}
