using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BackendProjectTemplate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class IntegrateFinancialDocumentWorkflows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SubscriptionRenewals_TenantId_BillingAccountId",
                schema: "payments",
                table: "SubscriptionRenewals");

            migrationBuilder.DropIndex(
                name: "UX_Invoices_Tenant_SubscriptionPurchase_NotVoid",
                schema: "financial_documents",
                table: "Invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invoices_Settlement",
                schema: "financial_documents",
                table: "Invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invoices_Source",
                schema: "financial_documents",
                table: "Invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invoices_Timestamps",
                schema: "financial_documents",
                table: "Invoices");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CollectionDeadlineUtc",
                schema: "payments",
                table: "SubscriptionRenewals",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubscriptionRenewalId",
                schema: "financial_documents",
                table: "Invoices",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_SubscriptionRenewals_TenantId_BillingAccountId_Id_CurrencyId",
                schema: "payments",
                table: "SubscriptionRenewals",
                columns: new[] { "TenantId", "BillingAccountId", "Id", "CurrencyId" });

            migrationBuilder.CreateTable(
                name: "TenantSettings",
                schema: "financial_documents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    AutomaticIssuanceStartsAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IssuerName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    IssuerAddressLine1 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerAddressLine2 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerCity = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerRegion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerPostalCode = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerCountryCode = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    IssuerEmail = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerPhone = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerTaxIdentifier = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerOwnerId = table.Column<Guid>(type: "uuid", nullable: true),
                    ExplicitNoTaxApproved = table.Column<bool>(type: "boolean", nullable: false),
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
                    table.PrimaryKey("PK_TenantSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TenantSettings_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "stakeholders",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_BillingAccountId_SubscriptionRenewalId_Cu~",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "BillingAccountId", "SubscriptionRenewalId", "CurrencyId" });

            migrationBuilder.CreateIndex(
                name: "UX_Invoices_Tenant_SubscriptionPurchase_NotVoid",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "SubscriptionPurchaseId" },
                unique: true,
                filter: "\"SubscriptionPurchaseId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Invoices_Tenant_SubscriptionRenewal",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "SubscriptionRenewalId" },
                unique: true,
                filter: "\"SubscriptionRenewalId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invoices_Settlement",
                schema: "financial_documents",
                table: "Invoices",
                sql: "(\"Status\" = 3\r\n    AND \"SettlementPaymentTransactionId\" IS NOT NULL AND \"PaidAtUtc\" IS NOT NULL\r\n    AND ((\"SourceType\" = 1\r\n            AND \"SettlementPaymentTransactionId\" = \"SourcePaymentTransactionId\")\r\n        OR (\"SourceType\" = 5 AND \"SubscriptionRenewalId\" IS NOT NULL)))\r\nOR (\"Status\" <> 3\r\n    AND \"SettlementPaymentTransactionId\" IS NULL AND \"PaidAtUtc\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invoices_Source",
                schema: "financial_documents",
                table: "Invoices",
                sql: "(\"SourceType\" = 1\r\n    AND \"SubscriptionPurchaseId\" IS NOT NULL AND \"SourcePaymentTransactionId\" IS NOT NULL\r\n    AND \"SubscriptionRenewalId\" IS NULL AND \"ExternalSourceId\" IS NULL)\r\nOR (\"SourceType\" = 5\r\n    AND \"SubscriptionRenewalId\" IS NOT NULL AND \"SubscriptionPurchaseId\" IS NULL\r\n    AND \"SourcePaymentTransactionId\" IS NULL AND \"ExternalSourceId\" IS NULL)\r\nOR (\"SourceType\" = 4\r\n    AND \"SubscriptionPurchaseId\" IS NULL AND \"SubscriptionRenewalId\" IS NULL\r\n    AND \"SourcePaymentTransactionId\" IS NULL\r\n    AND \"ExternalSourceId\" IS NOT NULL AND char_length(btrim(\"ExternalSourceId\")) > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invoices_Timestamps",
                schema: "financial_documents",
                table: "Invoices",
                sql: "(\"DueAtUtc\" IS NULL OR (\"IssuedAtUtc\" IS NOT NULL AND\r\n    (\"DueAtUtc\" >= \"IssuedAtUtc\" OR\r\n     (\"SourceType\" IN (1, 5) AND \"Status\" IN (2, 3)))))\r\nAND (\"Status\" <> 1 OR (\"IssuedAtUtc\" IS NULL AND \"LastStatusTransitionAtUtc\" IS NULL))\r\nAND (\"Status\" NOT IN (2, 3, 4)\r\n    OR (\"IssuedAtUtc\" IS NOT NULL AND \"LastStatusTransitionAtUtc\" >= \"IssuedAtUtc\"))\r\nAND (\"Status\" <> 4 OR (\"DueAtUtc\" IS NOT NULL AND \"LastStatusTransitionAtUtc\" > \"DueAtUtc\"))\r\nAND (\"Status\" <> 3 OR \"PaidAtUtc\" <= \"LastStatusTransitionAtUtc\")\r\nAND ((\"Status\" = 5) = (\"VoidedAtUtc\" IS NOT NULL AND \"VoidReason\" IS NOT NULL AND \"VoidedBy\" IS NOT NULL))\r\nAND (\"Status\" <> 5 OR \"LastStatusTransitionAtUtc\" = \"VoidedAtUtc\")");

            migrationBuilder.CreateIndex(
                name: "IX_TenantSettings_TenantId",
                schema: "financial_documents",
                table: "TenantSettings",
                column: "TenantId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Invoices_SubscriptionRenewals_Source",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "BillingAccountId", "SubscriptionRenewalId", "CurrencyId" },
                principalSchema: "payments",
                principalTable: "SubscriptionRenewals",
                principalColumns: new[] { "TenantId", "BillingAccountId", "Id", "CurrencyId" },
                onDelete: ReferentialAction.Restrict);

            // Additive integrity for the workflow integration. BE-DOC-01's triggers remain in place and keep enforcing
            // numbering, immutability, transitions and payment-backed settlement; these add the renewal source,
            // retrospective issuance, external-operation and wallet-receipt rules for every write path (EF, bulk, SQL).
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION financial_documents.enforce_workflow_invoice_integrity() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW."SubscriptionRenewalId" IS DISTINCT FROM OLD."SubscriptionRenewalId" THEN
                        RAISE EXCEPTION 'Invoice % renewal identity is immutable.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_WorkflowInvoices';
                    END IF;

                    -- External business operations have no trusted source verifier yet: they can never leave Draft
                    -- except by being voided.
                    IF OLD."Status" = 1 AND NEW."Status" <> 5 AND NEW."SourceType" = 4 THEN
                        RAISE EXCEPTION 'External business operation invoice % has no trusted source verifier.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_WorkflowInvoices';
                    END IF;

                    -- A due date before issuance is only legitimate for an obligation already paid by a verified payment
                    -- of its own source; the application issues and settles such invoices in one transaction.
                    IF NEW."DueAtUtc" IS NOT NULL AND NEW."IssuedAtUtc" IS NOT NULL
                       AND NEW."DueAtUtc" < NEW."IssuedAtUtc" THEN
                        IF NOT (
                            (NEW."SourceType" = 1 AND EXISTS (
                                SELECT 1
                                  FROM payments."PaymentTransactions" payment
                                 WHERE payment."Id" = NEW."SourcePaymentTransactionId"
                                   AND payment."TenantId" = NEW."TenantId"
                                   AND payment."CurrencyId" = NEW."CurrencyId"
                                   AND payment."PaymentStatus" = 3
                                   AND payment."PaymentIntent" = 2
                                   AND payment."CompletedAtUtc" IS NOT NULL
                                   AND payment."CompletedAtUtc" <= NEW."IssuedAtUtc"))
                            OR (NEW."SourceType" = 5 AND EXISTS (
                                SELECT 1
                                  FROM payments."SubscriptionRenewalAttempts" attempt
                                  JOIN payments."PaymentTransactions" payment ON payment."Id" = attempt."PaymentTransactionId"
                                 WHERE attempt."RenewalId" = NEW."SubscriptionRenewalId"
                                   AND payment."TenantId" = NEW."TenantId"
                                   AND payment."CurrencyId" = NEW."CurrencyId"
                                   AND payment."PaymentStatus" = 3
                                   AND payment."PaymentIntent" = 2
                                   AND payment."CompletedAtUtc" IS NOT NULL
                                   AND payment."CompletedAtUtc" <= NEW."IssuedAtUtc"))) THEN
                            RAISE EXCEPTION 'Retrospective invoice % requires a verified payment of its own source.', OLD."Id"
                                USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_WorkflowInvoices';
                        END IF;
                    END IF;

                    IF NEW."Status" = 3 AND NEW."SourceType" = 5 AND NOT EXISTS (
                        SELECT 1
                          FROM payments."SubscriptionRenewalAttempts"
                         WHERE "RenewalId" = NEW."SubscriptionRenewalId"
                           AND "PaymentTransactionId" = NEW."SettlementPaymentTransactionId") THEN
                        RAISE EXCEPTION 'Renewal invoice % can only be settled by a payment attempt belonging to its renewal.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_WorkflowInvoices';
                    END IF;

                    RETURN NEW;
                END;
                $$;

                DROP TRIGGER IF EXISTS "TR_FinancialDocuments_WorkflowInvoices" ON financial_documents."Invoices";
                CREATE TRIGGER "TR_FinancialDocuments_WorkflowInvoices"
                BEFORE UPDATE ON financial_documents."Invoices"
                FOR EACH ROW EXECUTE FUNCTION financial_documents.enforce_workflow_invoice_integrity();

                -- A wallet top-up receipt is only valid after the top-up's credit committed: an exact WalletFunding
                -- credit for that payment, into a wallet the paying stakeholder owns in the receipt's tenant.
                CREATE OR REPLACE FUNCTION financial_documents.enforce_workflow_receipt_integrity() RETURNS trigger
                LANGUAGE plpgsql AS $$
                DECLARE
                    payment_row record;
                BEGIN
                    SELECT "PaymentIntent", "StakeholderId"
                      INTO payment_row
                      FROM payments."PaymentTransactions"
                     WHERE "Id" = NEW."PaymentTransactionId";
                    IF FOUND AND payment_row."PaymentIntent" = 1 AND NOT EXISTS (
                        SELECT 1
                          FROM payments."WalletTransactions" credit
                          JOIN payments."Wallets" wallet ON wallet."Id" = credit."WalletId"
                         WHERE credit."PaymentTransactionId" = NEW."PaymentTransactionId"
                           AND credit."TransactionType" = 1
                           AND credit."TransactionCategory" = 1
                           AND credit."CurrencyId" = NEW."CurrencyId"
                           AND credit."Amount" = NEW."AmountReceived" * power(10::numeric, NEW."CurrencyMinorUnitExponent")
                           AND wallet."TenantId" = NEW."TenantId"
                           AND wallet."StakeholderId" = payment_row."StakeholderId"
                           AND wallet."CurrencyId" = NEW."CurrencyId") THEN
                        RAISE EXCEPTION 'Wallet receipt % requires a matching committed full wallet credit.', NEW."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_WorkflowReceipts';
                    END IF;
                    RETURN NEW;
                END;
                $$;

                DROP TRIGGER IF EXISTS "TR_FinancialDocuments_WorkflowReceipts" ON financial_documents."Receipts";
                CREATE TRIGGER "TR_FinancialDocuments_WorkflowReceipts"
                BEFORE INSERT ON financial_documents."Receipts"
                FOR EACH ROW EXECUTE FUNCTION financial_documents.enforce_workflow_receipt_integrity();
                """);
        }


        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS "TR_FinancialDocuments_WorkflowInvoices" ON financial_documents."Invoices";
                DROP TRIGGER IF EXISTS "TR_FinancialDocuments_WorkflowReceipts" ON financial_documents."Receipts";
                DROP FUNCTION IF EXISTS financial_documents.enforce_workflow_receipt_integrity();
                DROP FUNCTION IF EXISTS financial_documents.enforce_workflow_invoice_integrity();
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Invoices_SubscriptionRenewals_Source",
                schema: "financial_documents",
                table: "Invoices");

            migrationBuilder.DropTable(
                name: "TenantSettings",
                schema: "financial_documents");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_SubscriptionRenewals_TenantId_BillingAccountId_Id_CurrencyId",
                schema: "payments",
                table: "SubscriptionRenewals");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_TenantId_BillingAccountId_SubscriptionRenewalId_Cu~",
                schema: "financial_documents",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "UX_Invoices_Tenant_SubscriptionPurchase_NotVoid",
                schema: "financial_documents",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "UX_Invoices_Tenant_SubscriptionRenewal",
                schema: "financial_documents",
                table: "Invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invoices_Settlement",
                schema: "financial_documents",
                table: "Invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invoices_Source",
                schema: "financial_documents",
                table: "Invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invoices_Timestamps",
                schema: "financial_documents",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "CollectionDeadlineUtc",
                schema: "payments",
                table: "SubscriptionRenewals");

            migrationBuilder.DropColumn(
                name: "SubscriptionRenewalId",
                schema: "financial_documents",
                table: "Invoices");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionRenewals_TenantId_BillingAccountId",
                schema: "payments",
                table: "SubscriptionRenewals",
                columns: new[] { "TenantId", "BillingAccountId" });

            migrationBuilder.CreateIndex(
                name: "UX_Invoices_Tenant_SubscriptionPurchase_NotVoid",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "SubscriptionPurchaseId" },
                unique: true,
                filter: "\"SubscriptionPurchaseId\" IS NOT NULL AND \"Status\" <> 5");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invoices_Settlement",
                schema: "financial_documents",
                table: "Invoices",
                sql: "(\"Status\" = 3\n    AND \"SettlementPaymentTransactionId\" IS NOT NULL AND \"PaidAtUtc\" IS NOT NULL\n    AND \"SourceType\" = 1\n    AND \"SettlementPaymentTransactionId\" = \"SourcePaymentTransactionId\")\nOR (\"Status\" <> 3\n    AND \"SettlementPaymentTransactionId\" IS NULL AND \"PaidAtUtc\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invoices_Source",
                schema: "financial_documents",
                table: "Invoices",
                sql: "(\"SourceType\" = 1\n    AND \"SubscriptionPurchaseId\" IS NOT NULL AND \"SourcePaymentTransactionId\" IS NOT NULL\n    AND \"ExternalSourceId\" IS NULL)\nOR (\"SourceType\" = 4\n    AND \"SubscriptionPurchaseId\" IS NULL AND \"SourcePaymentTransactionId\" IS NULL\n    AND \"ExternalSourceId\" IS NOT NULL AND char_length(btrim(\"ExternalSourceId\")) > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invoices_Timestamps",
                schema: "financial_documents",
                table: "Invoices",
                sql: "(\"DueAtUtc\" IS NULL OR (\"IssuedAtUtc\" IS NOT NULL AND \"DueAtUtc\" >= \"IssuedAtUtc\"))\nAND (\"Status\" <> 1 OR (\"IssuedAtUtc\" IS NULL AND \"LastStatusTransitionAtUtc\" IS NULL))\nAND (\"Status\" NOT IN (2, 3, 4)\n    OR (\"IssuedAtUtc\" IS NOT NULL AND \"LastStatusTransitionAtUtc\" >= \"IssuedAtUtc\"))\nAND (\"Status\" <> 4 OR (\"DueAtUtc\" IS NOT NULL AND \"LastStatusTransitionAtUtc\" > \"DueAtUtc\"))\nAND (\"Status\" <> 3 OR \"PaidAtUtc\" <= \"LastStatusTransitionAtUtc\")\nAND ((\"Status\" = 5) = (\"VoidedAtUtc\" IS NOT NULL AND \"VoidReason\" IS NOT NULL AND \"VoidedBy\" IS NOT NULL))\nAND (\"Status\" <> 5 OR \"LastStatusTransitionAtUtc\" = \"VoidedAtUtc\")");
        }
    }
}
