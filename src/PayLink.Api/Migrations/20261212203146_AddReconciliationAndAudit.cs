using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace PayLink.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddReconciliationAndAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AuditLogs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                    Action = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    EntityType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    EntityId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    OldValue = table.Column<string>(type: "text", nullable: true),
                    NewValue = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    PaymentReference = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditLogs", x => x.Id);
                    table.CheckConstraint("CK_AuditLogs_Reason", "length(trim(\"Reason\")) > 0");
                    table.ForeignKey(
                        name: "FK_AuditLogs_Users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SettlementFiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BillerId = table.Column<Guid>(type: "uuid", nullable: false),
                    SettlementDate = table.Column<DateOnly>(type: "date", nullable: false),
                    FileName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    UploadedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ReconciledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    MatchedCount = table.Column<int>(type: "integer", nullable: false),
                    DifferenceCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SettlementFiles", x => x.Id);
                    table.CheckConstraint("CK_SettlementFiles_Counts", "\"MatchedCount\" >= 0 AND \"DifferenceCount\" >= 0");
                    table.ForeignKey(
                        name: "FK_SettlementFiles_Billers_BillerId",
                        column: x => x.BillerId,
                        principalTable: "Billers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SettlementEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SettlementFileId = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentReference = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    PaidAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SettlementEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SettlementEntries_SettlementFiles_SettlementFileId",
                        column: x => x.SettlementFileId,
                        principalTable: "SettlementFiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReconciliationDifferences",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SettlementFileId = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: true),
                    SettlementEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    DifferenceType = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ReviewStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReviewedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    Note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReconciliationDifferences", x => x.Id);
                    table.CheckConstraint("CK_ReconciliationDifferences_Reference", "\"PaymentId\" IS NOT NULL OR \"SettlementEntryId\" IS NOT NULL");
                    table.CheckConstraint("CK_ReconciliationDifferences_Review", "(\"ReviewStatus\" = 'Open' AND \"ReviewedBy\" IS NULL) OR (\"ReviewStatus\" = 'Reviewed' AND \"ReviewedBy\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ReconciliationDifferences_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "Payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReconciliationDifferences_SettlementEntries_SettlementEntry~",
                        column: x => x.SettlementEntryId,
                        principalTable: "SettlementEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReconciliationDifferences_SettlementFiles_SettlementFileId",
                        column: x => x.SettlementFileId,
                        principalTable: "SettlementFiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReconciliationDifferences_Users_ReviewedBy",
                        column: x => x.ReviewedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_ActorId",
                table: "AuditLogs",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_CreatedAt",
                table: "AuditLogs",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_EntityType_EntityId",
                table: "AuditLogs",
                columns: new[] { "EntityType", "EntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_PaymentReference",
                table: "AuditLogs",
                column: "PaymentReference");

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationDifferences_PaymentId",
                table: "ReconciliationDifferences",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationDifferences_ReviewedBy",
                table: "ReconciliationDifferences",
                column: "ReviewedBy");

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationDifferences_SettlementEntryId",
                table: "ReconciliationDifferences",
                column: "SettlementEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationDifferences_SettlementFileId_PaymentId",
                table: "ReconciliationDifferences",
                columns: new[] { "SettlementFileId", "PaymentId" },
                unique: true,
                filter: "\"PaymentId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationDifferences_SettlementFileId_SettlementEntryId",
                table: "ReconciliationDifferences",
                columns: new[] { "SettlementFileId", "SettlementEntryId" },
                unique: true,
                filter: "\"SettlementEntryId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SettlementEntries_PaymentReference",
                table: "SettlementEntries",
                column: "PaymentReference");

            migrationBuilder.CreateIndex(
                name: "IX_SettlementEntries_SettlementFileId_PaymentReference",
                table: "SettlementEntries",
                columns: new[] { "SettlementFileId", "PaymentReference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SettlementFiles_BillerId_SettlementDate",
                table: "SettlementFiles",
                columns: new[] { "BillerId", "SettlementDate" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuditLogs");

            migrationBuilder.DropTable(
                name: "ReconciliationDifferences");

            migrationBuilder.DropTable(
                name: "SettlementEntries");

            migrationBuilder.DropTable(
                name: "SettlementFiles");
        }
    }
}
