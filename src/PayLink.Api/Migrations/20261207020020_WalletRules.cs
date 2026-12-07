using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayLink.Api.Migrations
{
    /// <inheritdoc />
    public partial class WalletRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Wallets_UserId",
                table: "Wallets");

            migrationBuilder.CreateIndex(
                name: "IX_Wallets_BillerId",
                table: "Wallets",
                column: "BillerId",
                unique: true,
                filter: "\"BillerId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Wallets_UserId_WalletType",
                table: "Wallets",
                columns: new[] { "UserId", "WalletType" },
                unique: true,
                filter: "\"UserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Wallets_WalletType",
                table: "Wallets",
                column: "WalletType",
                unique: true,
                filter: "\"UserId\" IS NULL AND \"BillerId\" IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Wallets_Owner",
                table: "Wallets",
                sql: "(\"WalletType\" IN ('Customer','Agent') AND \"UserId\" IS NOT NULL AND \"BillerId\" IS NULL) OR (\"WalletType\" = 'BillerPayable' AND \"BillerId\" IS NOT NULL AND \"UserId\" IS NULL) OR (\"WalletType\" IN ('FeeIncome','ExternalFunding') AND \"UserId\" IS NULL AND \"BillerId\" IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Wallets_BillerId",
                table: "Wallets");

            migrationBuilder.DropIndex(
                name: "IX_Wallets_UserId_WalletType",
                table: "Wallets");

            migrationBuilder.DropIndex(
                name: "IX_Wallets_WalletType",
                table: "Wallets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Wallets_Owner",
                table: "Wallets");

            migrationBuilder.CreateIndex(
                name: "IX_Wallets_UserId",
                table: "Wallets",
                column: "UserId");
        }
    }
}
