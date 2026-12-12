using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayLink.Api.Migrations
{
    /// <inheritdoc />
    public partial class AuditLogAppendOnly : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
        CREATE OR REPLACE FUNCTION prevent_modification() RETURNS trigger AS $$
        BEGIN
            RAISE EXCEPTION '% is append-only', TG_TABLE_NAME;
        END;
        $$ LANGUAGE plpgsql;");

            migrationBuilder.Sql(@"
        CREATE TRIGGER trg_audit_logs_append_only
        BEFORE UPDATE OR DELETE ON ""AuditLogs""
        FOR EACH ROW EXECUTE FUNCTION prevent_modification();");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP TRIGGER IF EXISTS trg_audit_logs_append_only ON ""AuditLogs"";");
            migrationBuilder.Sql(@"DROP FUNCTION IF EXISTS prevent_modification();");

        }
    }
}
