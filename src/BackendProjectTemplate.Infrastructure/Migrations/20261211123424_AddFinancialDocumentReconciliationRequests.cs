using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BackendProjectTemplate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddFinancialDocumentReconciliationRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReconciliationRequests",
                schema: "financial_documents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Operation = table.Column<int>(type: "integer", nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestCount = table.Column<int>(type: "integer", nullable: false),
                    LastRequestedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DeletedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReconciliationRequests", x => x.Id);
                    table.CheckConstraint("CK_ReconciliationRequests_Operation", "\"Operation\" IN (1, 2, 3)");
                    table.CheckConstraint("CK_ReconciliationRequests_RequestCount", "\"RequestCount\" >= 0");
                    table.ForeignKey(
                        name: "FK_ReconciliationRequests_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "stakeholders",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationRequests_TenantId",
                schema: "financial_documents",
                table: "ReconciliationRequests",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "UX_ReconciliationRequests_Operation_Source",
                schema: "financial_documents",
                table: "ReconciliationRequests",
                columns: new[] { "Operation", "SourceId" },
                unique: true);

            // Defence in depth for the renewal void workflow: whatever the write path, a renewal invoice can only be
            // voided while its renewal has no succeeded payment attempt and no attempt whose outcome is still
            // unresolved (Pending, Submitted or Unknown). Paid invoices are already protected by the BE-DOC-01
            // transition rules.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION financial_documents.enforce_renewal_invoice_void_integrity() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW."Status" = 5 AND OLD."Status" <> 5 AND NEW."SourceType" = 5 AND EXISTS (
                        SELECT 1
                          FROM payments."SubscriptionRenewalAttempts"
                         WHERE "RenewalId" = NEW."SubscriptionRenewalId"
                           AND "Status" IN (1, 2, 3, 5)) THEN
                        RAISE EXCEPTION 'Renewal invoice % cannot be voided while its renewal has a succeeded or unresolved payment attempt.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_RenewalInvoiceVoids';
                    END IF;
                    RETURN NEW;
                END;
                $$;

                DROP TRIGGER IF EXISTS "TR_FinancialDocuments_RenewalInvoiceVoids" ON financial_documents."Invoices";
                CREATE TRIGGER "TR_FinancialDocuments_RenewalInvoiceVoids"
                BEFORE UPDATE ON financial_documents."Invoices"
                FOR EACH ROW EXECUTE FUNCTION financial_documents.enforce_renewal_invoice_void_integrity();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS "TR_FinancialDocuments_RenewalInvoiceVoids" ON financial_documents."Invoices";
                DROP FUNCTION IF EXISTS financial_documents.enforce_renewal_invoice_void_integrity();
                """);

            migrationBuilder.DropTable(
                name: "ReconciliationRequests",
                schema: "financial_documents");
        }
    }
}
