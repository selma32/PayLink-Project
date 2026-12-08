using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayLink.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddBillerCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Billers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Category = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IntegrationType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    BaseUrl = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    TimeoutSeconds = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Billers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "BillerServices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BillerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    MinAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    MaxAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillerServices", x => x.Id);
                    table.CheckConstraint("CK_BillerServices_MinMax", "\"MinAmount\" <= \"MaxAmount\"");
                    table.ForeignKey(
                        name: "FK_BillerServices_Billers_BillerId",
                        column: x => x.BillerId,
                        principalTable: "Billers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServiceInputFields",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ServiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    FieldType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IsRequired = table.Column<bool>(type: "boolean", nullable: false),
                    DisplayOrder = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceInputFields", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServiceInputFields_BillerServices_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "BillerServices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Billers_Code",
                table: "Billers",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BillerServices_BillerId",
                table: "BillerServices",
                column: "BillerId");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceInputFields_ServiceId_Name",
                table: "ServiceInputFields",
                columns: new[] { "ServiceId", "Name" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Wallets_Billers_BillerId",
                table: "Wallets",
                column: "BillerId",
                principalTable: "Billers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Wallets_Billers_BillerId",
                table: "Wallets");

            migrationBuilder.DropTable(
                name: "ServiceInputFields");

            migrationBuilder.DropTable(
                name: "BillerServices");

            migrationBuilder.DropTable(
                name: "Billers");
        }
    }
}
