using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayLink.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddTopups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Topups",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WalletId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AgentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DeclineReason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Topups", x => x.Id);
                    table.CheckConstraint("CK_Topups_Agent", "(\"SourceType\" = 'AgentCash' AND \"AgentId\" IS NOT NULL) OR (\"SourceType\" = 'SimulatedCard' AND \"AgentId\" IS NULL)");
                    table.CheckConstraint("CK_Topups_Amount", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_Topups_Users_AgentId",
                        column: x => x.AgentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Topups_Wallets_WalletId",
                        column: x => x.WalletId,
                        principalTable: "Wallets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LedgerEntries_TopupId",
                table: "LedgerEntries",
                column: "TopupId");

            migrationBuilder.CreateIndex(
                name: "IX_Topups_AgentId",
                table: "Topups",
                column: "AgentId");

            migrationBuilder.CreateIndex(
                name: "IX_Topups_WalletId_IdempotencyKey",
                table: "Topups",
                columns: new[] { "WalletId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_LedgerEntries_Topups_TopupId",
                table: "LedgerEntries",
                column: "TopupId",
                principalTable: "Topups",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LedgerEntries_Topups_TopupId",
                table: "LedgerEntries");

            migrationBuilder.DropTable(
                name: "Topups");

            migrationBuilder.DropIndex(
                name: "IX_LedgerEntries_TopupId",
                table: "LedgerEntries");
        }
    }
}
