using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fonoteca.Listening.Storage.Migrations
{
    /// <inheritdoc />
    public partial class ListenBrainz : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsImported",
                schema: "listening",
                table: "plays",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "listenbrainz_links",
                schema: "listening",
                columns: table => new
                {
                    AccountId = table.Column<string>(type: "text", nullable: false),
                    ListenBrainzUser = table.Column<string>(type: "text", nullable: false),
                    Token = table.Column<byte[]>(type: "bytea", nullable: false),
                    SentThroughPlayId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_listenbrainz_links", x => x.AccountId);
                    table.ForeignKey(
                        name: "FK_listenbrainz_links_accounts_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "listening",
                        principalTable: "accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "listenbrainz_links",
                schema: "listening");

            migrationBuilder.DropColumn(
                name: "IsImported",
                schema: "listening",
                table: "plays");
        }
    }
}
