using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BackendProjectTemplate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class HardenFinancialDocumentWorkflows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PayerSourcePaymentTransactionId",
                schema: "payments",
                table: "SubscriptionRenewals",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PayerStakeholderId",
                schema: "payments",
                table: "SubscriptionRenewals",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlanCode",
                schema: "payments",
                table: "SubscriptionRenewals",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlanName",
                schema: "payments",
                table: "SubscriptionRenewals",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlanName",
                schema: "payments",
                table: "SubscriptionPurchases",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlanName",
                schema: "payments",
                table: "SubscriptionPeriods",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PlanName",
                schema: "payments",
                table: "SubscriptionAllocations",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LastCommandMessageId",
                schema: "financial_documents",
                table: "ReconciliationRequests",
                type: "uuid",
                nullable: true);

            using var evidenceStream = typeof(HardenFinancialDocumentWorkflows).Assembly
                .GetManifestResourceStream("ValidateSubscriptionRenewalPayerAttribution.sql")
                ?? throw new InvalidOperationException("Missing historical payer validation SQL.");
            using var reader = new System.IO.StreamReader(evidenceStream);
            var evidenceQuery = reader.ReadToEnd();
            migrationBuilder.Sql($"""
                UPDATE payments."SubscriptionRenewals" AS renewal
                   SET "PayerSourcePaymentTransactionId" = evidence."SourcePaymentId",
                       "PayerStakeholderId" = evidence."StakeholderId"
                  FROM (
                {evidenceQuery}
                  ) AS evidence
                 WHERE renewal."Id" = evidence."RenewalId" AND evidence."ResolutionIssue" IS NULL;
                """);

            migrationBuilder.Sql("""
                UPDATE payments."SubscriptionRenewals" AS renewal
                   SET "PlanCode" = (
                       SELECT min(period."PlanCode")
                         FROM payments."SubscriptionPeriods" AS period
                        WHERE period."SubscriptionId" = renewal."SubscriptionId"
                          AND period."PeriodEndUtc" = renewal."TargetPeriodStartUtc"
                       HAVING count(DISTINCT period."PlanCode") = 1);

                DO $$
                DECLARE unresolved_ids text;
                BEGIN
                    SELECT string_agg(renewal."Id"::text, ', ' ORDER BY renewal."Id")
                      INTO unresolved_ids
                      FROM payments."SubscriptionRenewals" AS renewal
                     WHERE renewal."PayerSourcePaymentTransactionId" IS NULL
                        OR renewal."PayerStakeholderId" IS NULL;

                    IF unresolved_ids IS NOT NULL THEN
                        RAISE EXCEPTION 'Historical renewal payer attribution requires manual resolution for renewal ids: %', unresolved_ids
                            USING ERRCODE = 'check_violation',
                                  HINT = 'Resolve each renewal to one same-tenant authoritative source payment and stakeholder, then rerun the migrator.';
                    END IF;
                END;
                $$;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "PayerSourcePaymentTransactionId",
                schema: "payments",
                table: "SubscriptionRenewals",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "PayerStakeholderId",
                schema: "payments",
                table: "SubscriptionRenewals",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionRenewals_TenantId_PayerSourcePaymentTransaction~",
                schema: "payments",
                table: "SubscriptionRenewals",
                columns: new[] { "TenantId", "PayerSourcePaymentTransactionId", "CurrencyId" });

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionRenewals_TenantId_PayerStakeholderId",
                schema: "payments",
                table: "SubscriptionRenewals",
                columns: new[] { "TenantId", "PayerStakeholderId" });

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationRequests_LastCommandMessageId",
                schema: "financial_documents",
                table: "ReconciliationRequests",
                column: "LastCommandMessageId");

            migrationBuilder.AddForeignKey(
                name: "FK_SubscriptionRenewals_PaymentTransactions_TenantId_PayerSour~",
                schema: "payments",
                table: "SubscriptionRenewals",
                columns: new[] { "TenantId", "PayerSourcePaymentTransactionId", "CurrencyId" },
                principalSchema: "payments",
                principalTable: "PaymentTransactions",
                principalColumns: new[] { "TenantId", "Id", "CurrencyId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SubscriptionRenewals_Stakeholders_TenantId_PayerStakeholder~",
                schema: "payments",
                table: "SubscriptionRenewals",
                columns: new[] { "TenantId", "PayerStakeholderId" },
                principalSchema: "stakeholders",
                principalTable: "Stakeholders",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            // Serialize invoice void decisions with attempt transitions so neither transaction can validate against
            // stale state and commit an invalid combination.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION financial_documents.enforce_renewal_invoice_void_integrity() RETURNS trigger
                LANGUAGE plpgsql AS $$
                DECLARE renewal_status integer;
                BEGIN
                    IF NEW."Status" = 5 AND OLD."Status" <> 5 AND NEW."SourceType" = 5 THEN
                        SELECT "Status" INTO renewal_status
                          FROM payments."SubscriptionRenewals"
                         WHERE "Id" = NEW."SubscriptionRenewalId"
                         FOR UPDATE;

                        IF renewal_status NOT IN (7, 8) OR EXISTS (
                            SELECT 1 FROM payments."SubscriptionRenewalAttempts"
                             WHERE "RenewalId" = NEW."SubscriptionRenewalId" AND "Status" IN (1, 2, 3, 5)) THEN
                            RAISE EXCEPTION 'Renewal invoice % cannot be voided unless the renewal is exhausted or cancelled with no succeeded or unresolved payment attempt.', OLD."Id"
                                USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_RenewalInvoiceVoids';
                        END IF;
                    END IF;
                    RETURN NEW;
                END;
                $$;

                CREATE OR REPLACE FUNCTION financial_documents.synchronize_renewal_attempt_with_invoice_void() RETURNS trigger
                LANGUAGE plpgsql AS $$
                DECLARE renewal_status integer;
                DECLARE renewal_tenant_id uuid;
                BEGIN
                    IF NEW."Status" IN (1, 2, 3, 5) THEN
                        SELECT "Status", "TenantId" INTO renewal_status, renewal_tenant_id
                          FROM payments."SubscriptionRenewals"
                         WHERE "Id" = NEW."RenewalId"
                         FOR UPDATE;
                    END IF;

                    -- Pending/submitted/unknown transitions may initiate or reopen collection. Verified success is
                    -- intentionally excluded: authoritative late-payment evidence must remain recordable even after
                    -- the invoice was voided and is routed to manual reconciliation by the application workflow.
                    IF NEW."Status" IN (1, 2, 3) AND (
                        renewal_status IN (6, 7, 8, 9) OR EXISTS (
                            SELECT 1
                              FROM financial_documents."Invoices"
                             WHERE "SubscriptionRenewalId" = NEW."RenewalId"
                               AND "TenantId" = renewal_tenant_id
                               AND "SourceType" = 5
                               AND "Status" = 5)) THEN
                        RAISE EXCEPTION 'Renewal attempt % cannot start or reopen collection for a completed renewal or voided renewal invoice.', NEW."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_RenewalAttemptCollection';
                    END IF;
                    RETURN NEW;
                END;
                $$;

                DROP TRIGGER IF EXISTS "TR_FinancialDocuments_RenewalAttempts" ON payments."SubscriptionRenewalAttempts";
                CREATE TRIGGER "TR_FinancialDocuments_RenewalAttempts"
                BEFORE INSERT OR UPDATE OF "Status" ON payments."SubscriptionRenewalAttempts"
                FOR EACH ROW EXECUTE FUNCTION financial_documents.synchronize_renewal_attempt_with_invoice_void();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS "TR_FinancialDocuments_RenewalAttempts" ON payments."SubscriptionRenewalAttempts";
                DROP FUNCTION IF EXISTS financial_documents.synchronize_renewal_attempt_with_invoice_void();

                CREATE OR REPLACE FUNCTION financial_documents.enforce_renewal_invoice_void_integrity() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW."Status" = 5 AND OLD."Status" <> 5 AND NEW."SourceType" = 5 AND EXISTS (
                        SELECT 1 FROM payments."SubscriptionRenewalAttempts"
                         WHERE "RenewalId" = NEW."SubscriptionRenewalId" AND "Status" IN (1, 2, 3, 5)) THEN
                        RAISE EXCEPTION 'Renewal invoice % cannot be voided while its renewal has a succeeded or unresolved payment attempt.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_RenewalInvoiceVoids';
                    END IF;
                    RETURN NEW;
                END;
                $$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_SubscriptionRenewals_PaymentTransactions_TenantId_PayerSour~",
                schema: "payments",
                table: "SubscriptionRenewals");

            migrationBuilder.DropForeignKey(
                name: "FK_SubscriptionRenewals_Stakeholders_TenantId_PayerStakeholder~",
                schema: "payments",
                table: "SubscriptionRenewals");

            migrationBuilder.DropIndex(
                name: "IX_SubscriptionRenewals_TenantId_PayerSourcePaymentTransaction~",
                schema: "payments",
                table: "SubscriptionRenewals");

            migrationBuilder.DropIndex(
                name: "IX_SubscriptionRenewals_TenantId_PayerStakeholderId",
                schema: "payments",
                table: "SubscriptionRenewals");

            migrationBuilder.DropIndex(
                name: "IX_ReconciliationRequests_LastCommandMessageId",
                schema: "financial_documents",
                table: "ReconciliationRequests");

            migrationBuilder.DropColumn(
                name: "PayerSourcePaymentTransactionId",
                schema: "payments",
                table: "SubscriptionRenewals");

            migrationBuilder.DropColumn(
                name: "PayerStakeholderId",
                schema: "payments",
                table: "SubscriptionRenewals");

            migrationBuilder.DropColumn(
                name: "PlanCode",
                schema: "payments",
                table: "SubscriptionRenewals");

            migrationBuilder.DropColumn(
                name: "PlanName",
                schema: "payments",
                table: "SubscriptionRenewals");

            migrationBuilder.DropColumn(
                name: "PlanName",
                schema: "payments",
                table: "SubscriptionPurchases");

            migrationBuilder.DropColumn(
                name: "PlanName",
                schema: "payments",
                table: "SubscriptionPeriods");

            migrationBuilder.DropColumn(
                name: "PlanName",
                schema: "payments",
                table: "SubscriptionAllocations");

            migrationBuilder.DropColumn(
                name: "LastCommandMessageId",
                schema: "financial_documents",
                table: "ReconciliationRequests");
        }
    }
}
