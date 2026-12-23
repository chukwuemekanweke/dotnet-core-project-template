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
                name: "PayerStakeholderId",
                schema: "payments",
                table: "SubscriptionRenewals",
                type: "uuid",
                nullable: true);

            // Prefer the payer of the renewal's first concrete attempt. Renewals that never started an attempt retain
            // the payer of the subscription payment that was authoritative when the legacy row was created.
            migrationBuilder.Sql("""
                UPDATE payments."SubscriptionRenewals" AS renewal
                   SET "PayerStakeholderId" = COALESCE(
                       (SELECT payment."StakeholderId"
                          FROM payments."SubscriptionRenewalAttempts" AS attempt
                          JOIN payments."PaymentTransactions" AS payment ON payment."Id" = attempt."PaymentTransactionId"
                         WHERE attempt."RenewalId" = renewal."Id"
                         ORDER BY attempt."AttemptNumber"
                         LIMIT 1),
                       (SELECT payment."StakeholderId"
                          FROM payments."Subscriptions" AS subscription
                          JOIN payments."PaymentTransactions" AS payment
                            ON payment."Id" = subscription."LastSuccessfulPaymentTransactionId"
                         WHERE subscription."Id" = renewal."SubscriptionId"),
                       (SELECT account."StakeholderId"
                          FROM payments."Subscriptions" AS subscription
                          JOIN payments."BillingAccounts" AS account ON account."Id" = subscription."BillingAccountId"
                         WHERE subscription."Id" = renewal."SubscriptionId"),
                       (SELECT stakeholder."Id"
                          FROM payments."Subscriptions" AS subscription
                          JOIN stakeholders."Stakeholders" AS stakeholder ON stakeholder."TenantId" = subscription."TenantId"
                         WHERE subscription."Id" = renewal."SubscriptionId"
                         ORDER BY stakeholder."CreatedAtUtc", stakeholder."Id"
                         LIMIT 1));
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "PayerStakeholderId",
                schema: "payments",
                table: "SubscriptionRenewals",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LastCommandMessageId",
                schema: "financial_documents",
                table: "ReconciliationRequests",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionRenewals_PayerStakeholderId",
                schema: "payments",
                table: "SubscriptionRenewals",
                column: "PayerStakeholderId");

            migrationBuilder.CreateIndex(
                name: "IX_ReconciliationRequests_LastCommandMessageId",
                schema: "financial_documents",
                table: "ReconciliationRequests",
                column: "LastCommandMessageId");

            migrationBuilder.AddForeignKey(
                name: "FK_SubscriptionRenewals_Stakeholders_PayerStakeholderId",
                schema: "payments",
                table: "SubscriptionRenewals",
                column: "PayerStakeholderId",
                principalSchema: "stakeholders",
                principalTable: "Stakeholders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Both sides lock the renewal row before deciding. This closes the write-skew window where an invoice
            // void and a new/succeeded/unresolved attempt could otherwise commit from separate transactions after
            // each observed the other table in a safe state. A genuinely late attempt after a committed void remains
            // allowed so its successful payment follows the existing DLQ/manual-recovery path.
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
                            SELECT 1
                              FROM payments."SubscriptionRenewalAttempts"
                             WHERE "RenewalId" = NEW."SubscriptionRenewalId"
                               AND "Status" IN (1, 2, 3, 5)) THEN
                            RAISE EXCEPTION 'Renewal invoice % cannot be voided unless the renewal is exhausted or cancelled with no succeeded or unresolved payment attempt.', OLD."Id"
                                USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_RenewalInvoiceVoids';
                        END IF;
                    END IF;
                    RETURN NEW;
                END;
                $$;

                CREATE OR REPLACE FUNCTION financial_documents.synchronize_renewal_attempt_with_invoice_void() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW."Status" IN (1, 2, 3, 5) THEN
                        PERFORM 1
                          FROM payments."SubscriptionRenewals"
                         WHERE "Id" = NEW."RenewalId"
                         FOR UPDATE;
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
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_SubscriptionRenewals_Stakeholders_PayerStakeholderId",
                schema: "payments",
                table: "SubscriptionRenewals");

            migrationBuilder.DropIndex(
                name: "IX_SubscriptionRenewals_PayerStakeholderId",
                schema: "payments",
                table: "SubscriptionRenewals");

            migrationBuilder.DropIndex(
                name: "IX_ReconciliationRequests_LastCommandMessageId",
                schema: "financial_documents",
                table: "ReconciliationRequests");

            migrationBuilder.DropColumn(
                name: "PayerStakeholderId",
                schema: "payments",
                table: "SubscriptionRenewals");

            migrationBuilder.DropColumn(
                name: "LastCommandMessageId",
                schema: "financial_documents",
                table: "ReconciliationRequests");
        }
    }
}
