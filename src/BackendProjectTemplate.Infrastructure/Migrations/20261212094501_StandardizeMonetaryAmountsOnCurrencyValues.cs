using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BackendProjectTemplate.Infrastructure.Migrations
{
    /// <summary>
    /// Standardizes first-party monetary columns on actual currency amounts. Payment, wallet and subscription amounts that
    /// were stored as whole minor units are widened to numeric(28,9) and divided by ten to their own currency's decimal
    /// places (NGN 150050 becomes 1500.50; XOF stays unchanged). Invoice, invoice-line and receipt amounts already were
    /// actual amounts and are not touched; their integrity triggers now compare payment amounts directly. The migration
    /// stops, without changing anything, if any amount has no resolvable currency or is not a whole minor-unit value.
    /// Down reverses the conversion exactly and refuses to run rather than truncate an amount the legacy columns cannot
    /// represent.
    /// </summary>
    public partial class StandardizeMonetaryAmountsOnCurrencyValues : Migration
    {
        /// <summary>Collects every legacy minor-unit amount with its currency precision.</summary>
        private const string CreateWorkTablesSql = """
            -- Work tables for this migration only. The precision table mirrors Domain.Common.Money.CurrencyPrecision at the time of
            -- the migration; a currency missing from it has no defined precision and stops the migration.
            CREATE TEMPORARY TABLE "MonetaryCurrencyPrecision" ("CurrencyCode" text PRIMARY KEY, "DecimalPlaces" integer NOT NULL);
            INSERT INTO "MonetaryCurrencyPrecision" ("CurrencyCode", "DecimalPlaces") VALUES
                ('EUR', 2), ('GBP', 2), ('GHS', 2), ('KES', 2), ('NGN', 2), ('USD', 2), ('XAF', 0), ('XOF', 0), ('ZAR', 2);

            -- Every persisted first-party amount that used whole minor units, with the currency it belongs to.
            CREATE TEMPORARY TABLE "MonetaryValues" AS
            SELECT values_row."Column", values_row."Id", values_row."Value", values_row."LegacyLimit", precision_row."DecimalPlaces"
            FROM (
                SELECT 'PaymentTransactions.Amount'::text AS "Column", t."Id", t."Amount" AS "Value", 10000000000000000::numeric AS "LegacyLimit", currency."CurrencyCode"
                FROM payments."PaymentTransactions" t
                LEFT JOIN payments."Currencies" currency ON currency."Id" = t."CurrencyId"
                UNION ALL
                SELECT 'PaymentTransactions.AmountPaid'::text AS "Column", t."Id", t."AmountPaid" AS "Value", 10000000000000000::numeric AS "LegacyLimit", currency."CurrencyCode"
                FROM payments."PaymentTransactions" t
                LEFT JOIN payments."Currencies" currency ON currency."Id" = t."CurrencyId"
                WHERE t."AmountPaid" IS NOT NULL
                UNION ALL
                SELECT 'Wallets.Balance'::text AS "Column", t."Id", t."Balance" AS "Value", 10000000000000000::numeric AS "LegacyLimit", currency."CurrencyCode"
                FROM payments."Wallets" t
                LEFT JOIN payments."Currencies" currency ON currency."Id" = t."CurrencyId"
                UNION ALL
                SELECT 'WalletTransactions.Amount'::text AS "Column", t."Id", t."Amount" AS "Value", 10000000000000000::numeric AS "LegacyLimit", currency."CurrencyCode"
                FROM payments."WalletTransactions" t
                LEFT JOIN payments."Currencies" currency ON currency."Id" = t."CurrencyId"
                UNION ALL
                SELECT 'SubscriptionActivations.Amount'::text AS "Column", t."Id", t."Amount" AS "Value", 10000000000000000::numeric AS "LegacyLimit", currency."CurrencyCode"
                FROM payments."SubscriptionActivations" t
                LEFT JOIN payments."Currencies" currency ON currency."Id" = t."CurrencyId"
                UNION ALL
                SELECT 'SubscriptionPurchases.ExpectedAmount'::text AS "Column", t."Id", t."ExpectedAmount" AS "Value", 1000000000000000000::numeric AS "LegacyLimit", currency."CurrencyCode"
                FROM payments."SubscriptionPurchases" t
                LEFT JOIN payments."Currencies" currency ON currency."Id" = t."ExpectedCurrencyId"
                UNION ALL
                SELECT 'SubscriptionPeriods.Price'::text AS "Column", t."Id", t."Price" AS "Value", 1000000000000000000::numeric AS "LegacyLimit", currency."CurrencyCode"
                FROM payments."SubscriptionPeriods" t
                LEFT JOIN payments."Currencies" currency ON currency."Id" = t."CurrencyId"
                UNION ALL
                SELECT 'SubscriptionRenewals.ExpectedPrice'::text AS "Column", t."Id", t."ExpectedPrice" AS "Value", 1000000000000000000::numeric AS "LegacyLimit", currency."CurrencyCode"
                FROM payments."SubscriptionRenewals" t
                LEFT JOIN payments."Currencies" currency ON currency."Id" = t."CurrencyId"
                UNION ALL
                SELECT 'SubscriptionAllocations.NominalPrice'::text AS "Column", t."Id", t."NominalPrice" AS "Value", 1000000000000000000::numeric AS "LegacyLimit", currency."CurrencyCode"
                FROM payments."SubscriptionAllocations" t
                LEFT JOIN payments."Currencies" currency ON currency."Id" = t."CurrencyId"
                UNION ALL
                SELECT 'SubscriptionPlanPrices.Price'::text, t."Id", t."Price", 1000000000000000000::numeric, currency."CurrencyCode"
                FROM payments."SubscriptionPlanPrices" t
                LEFT JOIN payments."SubscriptionPlans" plan ON plan."Id" = t."PlanId"
                LEFT JOIN payments."Currencies" currency ON currency."Id" = plan."CurrencyId"
            ) values_row
            LEFT JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(values_row."CurrencyCode"));
            """;
        /// <summary>Stops the migration when an amount has no resolvable currency or is not a whole minor-unit value.</summary>
        private const string ValidateLegacyAmountsSql = """
            DO $$
            DECLARE
                unresolved text;
                ambiguous text;
            BEGIN
                SELECT string_agg(format('%s %s', "Column", "Id"), ', ' ORDER BY "Column", "Id")
                  INTO unresolved
                  FROM (SELECT "Column", "Id" FROM "MonetaryValues" WHERE "DecimalPlaces" IS NULL ORDER BY "Column", "Id" LIMIT 50) rows_without_currency;
                IF unresolved IS NOT NULL THEN
                    RAISE EXCEPTION 'Monetary standardization stopped: these amounts have no currency with a supported precision, so they cannot be converted safely: %', unresolved;
                END IF;

                -- Legacy amounts were whole minor units. Anything else has an unknown representation and is never guessed.
                SELECT string_agg(format('%s %s = %s', "Column", "Id", "Value"), ', ' ORDER BY "Column", "Id")
                  INTO ambiguous
                  FROM (SELECT "Column", "Id", "Value" FROM "MonetaryValues" WHERE "Value" <> trunc("Value") ORDER BY "Column", "Id" LIMIT 50) fractional_rows;
                IF ambiguous IS NOT NULL THEN
                    RAISE EXCEPTION 'Monetary standardization stopped: these amounts are not whole minor units, so their representation is ambiguous: %', ambiguous;
                END IF;
            END;
            $$;
            """;
        /// <summary>Converts each legacy amount using its own currency precision.</summary>
        private const string ConvertLegacyAmountsSql = """
            -- Whole minor units become actual currency amounts: NGN 150050 becomes 1500.50, XOF 1500 stays 1500.
            UPDATE payments."PaymentTransactions" t
               SET "Amount" = t."Amount" / power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId";

            UPDATE payments."PaymentTransactions" t
               SET "AmountPaid" = t."AmountPaid" / power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId" AND t."AmountPaid" IS NOT NULL;

            UPDATE payments."Wallets" t
               SET "Balance" = t."Balance" / power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId";

            UPDATE payments."WalletTransactions" t
               SET "Amount" = t."Amount" / power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId";

            UPDATE payments."SubscriptionActivations" t
               SET "Amount" = t."Amount" / power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId";

            UPDATE payments."SubscriptionPurchases" t
               SET "ExpectedAmount" = t."ExpectedAmount" / power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."ExpectedCurrencyId";

            UPDATE payments."SubscriptionPeriods" t
               SET "Price" = t."Price" / power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId";

            UPDATE payments."SubscriptionRenewals" t
               SET "ExpectedPrice" = t."ExpectedPrice" / power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId";

            UPDATE payments."SubscriptionAllocations" t
               SET "NominalPrice" = t."NominalPrice" / power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId";

            UPDATE payments."SubscriptionPlanPrices" t
               SET "Price" = t."Price" / power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."SubscriptionPlans" plan
              JOIN payments."Currencies" currency ON currency."Id" = plan."CurrencyId"
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE plan."Id" = t."PlanId";
            """;
        /// <summary>Refuses a rollback that would lose value.</summary>
        private const string ValidateRollbackSql = """
            DO $$
            DECLARE
                unresolved text;
                irreversible text;
            BEGIN
                SELECT string_agg(format('%s %s', "Column", "Id"), ', ' ORDER BY "Column", "Id")
                  INTO unresolved
                  FROM (SELECT "Column", "Id" FROM "MonetaryValues" WHERE "DecimalPlaces" IS NULL ORDER BY "Column", "Id" LIMIT 50) rows_without_currency;
                IF unresolved IS NOT NULL THEN
                    RAISE EXCEPTION 'Monetary rollback stopped: these amounts have no currency with a supported precision: %', unresolved;
                END IF;

                -- Rolling back must be lossless: refuse rather than truncate an amount the legacy columns cannot hold.
                SELECT string_agg(format('%s %s = %s', "Column", "Id", "Value"), ', ' ORDER BY "Column", "Id")
                  INTO irreversible
                  FROM (
                      SELECT "Column", "Id", "Value"
                        FROM "MonetaryValues"
                       WHERE "Value" * power(10::numeric, "DecimalPlaces") <> trunc("Value" * power(10::numeric, "DecimalPlaces"))
                          OR abs("Value" * power(10::numeric, "DecimalPlaces")) >= "LegacyLimit"
                       ORDER BY "Column", "Id"
                       LIMIT 50) unrepresentable_rows;
                IF irreversible IS NOT NULL THEN
                    RAISE EXCEPTION 'Monetary rollback stopped: these amounts cannot be represented as legacy whole minor units without loss: %', irreversible;
                END IF;
            END;
            $$;
            """;
        /// <summary>Restores whole minor units for a rollback.</summary>
        private const string RevertAmountsSql = """
            -- Actual currency amounts become whole minor units again: NGN 1500.50 becomes 150050.
            UPDATE payments."PaymentTransactions" t
               SET "Amount" = t."Amount" * power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId";

            UPDATE payments."PaymentTransactions" t
               SET "AmountPaid" = t."AmountPaid" * power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId" AND t."AmountPaid" IS NOT NULL;

            UPDATE payments."Wallets" t
               SET "Balance" = t."Balance" * power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId";

            UPDATE payments."WalletTransactions" t
               SET "Amount" = t."Amount" * power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId";

            UPDATE payments."SubscriptionActivations" t
               SET "Amount" = t."Amount" * power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId";

            UPDATE payments."SubscriptionPurchases" t
               SET "ExpectedAmount" = t."ExpectedAmount" * power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."ExpectedCurrencyId";

            UPDATE payments."SubscriptionPeriods" t
               SET "Price" = t."Price" * power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId";

            UPDATE payments."SubscriptionRenewals" t
               SET "ExpectedPrice" = t."ExpectedPrice" * power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId";

            UPDATE payments."SubscriptionAllocations" t
               SET "NominalPrice" = t."NominalPrice" * power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."Currencies" currency
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE currency."Id" = t."CurrencyId";

            UPDATE payments."SubscriptionPlanPrices" t
               SET "Price" = t."Price" * power(10::numeric, precision_row."DecimalPlaces")
              FROM payments."SubscriptionPlans" plan
              JOIN payments."Currencies" currency ON currency."Id" = plan."CurrencyId"
              JOIN "MonetaryCurrencyPrecision" precision_row ON precision_row."CurrencyCode" = upper(btrim(currency."CurrencyCode"))
             WHERE plan."Id" = t."PlanId";
            """;
        /// <summary>Removes the migration work tables.</summary>
        private const string DropWorkTablesSql = """
            DROP TABLE "MonetaryValues";
            DROP TABLE "MonetaryCurrencyPrecision";
            """;
        /// <summary>Document triggers compare actual payment and credit amounts directly, without rescaling.</summary>
        private const string CurrentDocumentIntegrityFunctionsSql = """
            CREATE OR REPLACE FUNCTION financial_documents.enforce_invoice_integrity() RETURNS trigger
            LANGUAGE plpgsql AS $$
            DECLARE
                payment_row record;
                line_count bigint;
                line_subtotal numeric;
                line_discount numeric;
                line_tax numeric;
                line_total numeric;
            BEGIN
                IF TG_OP = 'INSERT' THEN
                    IF NEW."Status" <> 1 OR NEW."PublicNumber" IS NOT NULL OR NEW."SettlementPaymentTransactionId" IS NOT NULL
                       OR NEW."LastStatusTransitionAtUtc" IS NOT NULL THEN
                        RAISE EXCEPTION 'Invoice % must be persisted as a draft before it is issued.', NEW."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                    END IF;
                    RETURN NEW;
                END IF;

                IF TG_OP = 'DELETE' THEN
                    IF OLD."Status" <> 1 THEN
                        RAISE EXCEPTION 'Issued invoice % cannot be deleted.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                    END IF;
                    RETURN OLD;
                END IF;

                IF (NEW."Id", NEW."TenantId", NEW."BillingAccountId", NEW."BillingAccountOwnerType", NEW."SourceType",
                    NEW."SubscriptionPurchaseId", NEW."SourcePaymentTransactionId", NEW."ExternalSourceId", NEW."CurrencyId",
                    NEW."CurrencyCode", NEW."CurrencyMinorUnitExponent", NEW."DocumentVersion",
                    NEW."MonetaryRepresentationVersion", NEW."CreatedAtUtc", NEW."CreatedBy")
                   IS DISTINCT FROM
                   (OLD."Id", OLD."TenantId", OLD."BillingAccountId", OLD."BillingAccountOwnerType", OLD."SourceType",
                    OLD."SubscriptionPurchaseId", OLD."SourcePaymentTransactionId", OLD."ExternalSourceId", OLD."CurrencyId",
                    OLD."CurrencyCode", OLD."CurrencyMinorUnitExponent", OLD."DocumentVersion",
                    OLD."MonetaryRepresentationVersion", OLD."CreatedAtUtc", OLD."CreatedBy") THEN
                    RAISE EXCEPTION 'Invoice % identity is immutable.', OLD."Id"
                        USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                END IF;

                IF OLD."Status" <> 1 THEN
                    IF NEW."IsDeleted" THEN
                        RAISE EXCEPTION 'Issued invoice % cannot be deleted.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                    END IF;

                    IF (NEW."PublicNumber", NEW."NumberSeries", NEW."NumberSequence", NEW."IssuedAtUtc", NEW."DueAtUtc",
                        NEW."Subtotal", NEW."TotalDiscount", NEW."TaxAmount", NEW."GrandTotal",
                        NEW."IssuerName", NEW."IssuerAddressLine1", NEW."IssuerAddressLine2", NEW."IssuerCity",
                        NEW."IssuerRegion", NEW."IssuerPostalCode", NEW."IssuerCountryCode", NEW."IssuerEmail",
                        NEW."IssuerPhone", NEW."IssuerTaxIdentifier", NEW."IssuerOwnerId",
                        NEW."RecipientName", NEW."RecipientAddressLine1", NEW."RecipientAddressLine2", NEW."RecipientCity",
                        NEW."RecipientRegion", NEW."RecipientPostalCode", NEW."RecipientCountryCode", NEW."RecipientEmail",
                        NEW."RecipientPhone", NEW."RecipientTaxIdentifier", NEW."RecipientOwnerId")
                       IS DISTINCT FROM
                       (OLD."PublicNumber", OLD."NumberSeries", OLD."NumberSequence", OLD."IssuedAtUtc", OLD."DueAtUtc",
                        OLD."Subtotal", OLD."TotalDiscount", OLD."TaxAmount", OLD."GrandTotal",
                        OLD."IssuerName", OLD."IssuerAddressLine1", OLD."IssuerAddressLine2", OLD."IssuerCity",
                        OLD."IssuerRegion", OLD."IssuerPostalCode", OLD."IssuerCountryCode", OLD."IssuerEmail",
                        OLD."IssuerPhone", OLD."IssuerTaxIdentifier", OLD."IssuerOwnerId",
                        OLD."RecipientName", OLD."RecipientAddressLine1", OLD."RecipientAddressLine2", OLD."RecipientCity",
                        OLD."RecipientRegion", OLD."RecipientPostalCode", OLD."RecipientCountryCode", OLD."RecipientEmail",
                        OLD."RecipientPhone", OLD."RecipientTaxIdentifier", OLD."RecipientOwnerId") THEN
                        RAISE EXCEPTION 'Issued invoice % content is immutable.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                    END IF;
                END IF;

                IF NEW."Status" = OLD."Status" THEN
                    IF (NEW."SettlementPaymentTransactionId", NEW."PaidAtUtc", NEW."VoidedAtUtc", NEW."VoidReason",
                        NEW."VoidedBy", NEW."LastStatusTransitionAtUtc")
                       IS DISTINCT FROM
                       (OLD."SettlementPaymentTransactionId", OLD."PaidAtUtc", OLD."VoidedAtUtc", OLD."VoidReason",
                        OLD."VoidedBy", OLD."LastStatusTransitionAtUtc") THEN
                        RAISE EXCEPTION 'Invoice % lifecycle metadata cannot change without a transition.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                    END IF;
                    RETURN NEW;
                END IF;

                IF NOT ((OLD."Status" = 1 AND NEW."Status" IN (2, 5))
                     OR (OLD."Status" = 2 AND NEW."Status" IN (3, 4, 5))
                     OR (OLD."Status" = 4 AND NEW."Status" IN (3, 5))) THEN
                    RAISE EXCEPTION 'Invoice % cannot transition from status % to %.', OLD."Id", OLD."Status", NEW."Status"
                        USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                END IF;

                IF OLD."LastStatusTransitionAtUtc" IS NOT NULL
                   AND NEW."LastStatusTransitionAtUtc" < OLD."LastStatusTransitionAtUtc" THEN
                    RAISE EXCEPTION 'Invoice % state change instant cannot regress.', OLD."Id"
                        USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                END IF;

                IF NEW."Status" = 2 THEN
                    SELECT count(*), coalesce(sum("Subtotal"), 0), coalesce(sum("Discount"), 0),
                           coalesce(sum("TaxAmount"), 0), coalesce(sum("Total"), 0)
                      INTO line_count, line_subtotal, line_discount, line_tax, line_total
                      FROM financial_documents."InvoiceLines"
                     WHERE "InvoiceId" = NEW."Id" AND NOT "IsDeleted";
                    IF line_count = 0
                       OR (line_subtotal, line_discount, line_tax, line_total)
                          IS DISTINCT FROM (NEW."Subtotal", NEW."TotalDiscount", NEW."TaxAmount", NEW."GrandTotal") THEN
                        RAISE EXCEPTION 'Invoice % totals do not match its committed lines.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                    END IF;
                END IF;

                IF NEW."Status" = 3 THEN
                    SELECT "TenantId", "CurrencyId", "Amount", "PaymentStatus", "PaymentIntent", "CompletedAtUtc"
                      INTO payment_row
                      FROM payments."PaymentTransactions"
                     WHERE "Id" = NEW."SettlementPaymentTransactionId";
                    IF NOT FOUND
                       OR payment_row."PaymentStatus" <> 3
                       OR payment_row."PaymentIntent" <> 2
                       OR payment_row."CompletedAtUtc" IS NULL
                       OR payment_row."TenantId" <> NEW."TenantId"
                       OR payment_row."CurrencyId" <> NEW."CurrencyId"
                       OR payment_row."Amount" <> NEW."GrandTotal"
                       OR NEW."PaidAtUtc" IS DISTINCT FROM payment_row."CompletedAtUtc" THEN
                        RAISE EXCEPTION 'Invoice % can only be settled by its verified source payment.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                    END IF;
                END IF;

                RETURN NEW;
            END;
            $$;

            CREATE OR REPLACE FUNCTION financial_documents.enforce_receipt_integrity() RETURNS trigger
            LANGUAGE plpgsql AS $$
            DECLARE
                payment_row record;
            BEGIN
                IF TG_OP <> 'INSERT' THEN
                    RAISE EXCEPTION 'Receipt % is immutable after issuance.', OLD."Id"
                        USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Receipts';
                END IF;

                SELECT "TenantId", "CurrencyId", "Amount", "PaymentStatus", "CompletedAtUtc"
                  INTO payment_row
                  FROM payments."PaymentTransactions"
                 WHERE "Id" = NEW."PaymentTransactionId";
                IF NOT FOUND
                   OR payment_row."PaymentStatus" <> 3
                   OR payment_row."CompletedAtUtc" IS DISTINCT FROM NEW."VerifiedPaymentAtUtc"
                   OR payment_row."TenantId" <> NEW."TenantId"
                   OR payment_row."CurrencyId" <> NEW."CurrencyId"
                   OR payment_row."Amount" <> NEW."AmountReceived" THEN
                    RAISE EXCEPTION 'Receipt % is not backed by its verified payment.', NEW."Id"
                        USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Receipts';
                END IF;

                RETURN NEW;
            END;
            $$;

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
                       AND credit."Amount" = NEW."AmountReceived"
                       AND wallet."TenantId" = NEW."TenantId"
                       AND wallet."StakeholderId" = payment_row."StakeholderId"
                       AND wallet."CurrencyId" = NEW."CurrencyId") THEN
                    RAISE EXCEPTION 'Wallet receipt % requires a matching committed full wallet credit.', NEW."Id"
                        USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_WorkflowReceipts';
                END IF;
                RETURN NEW;
            END;
            $$;
            """;
        /// <summary>The trigger functions as installed by AddFinancialDocumentsDomain and IntegrateFinancialDocumentWorkflows.</summary>
        private const string LegacyDocumentIntegrityFunctionsSql = """
            CREATE OR REPLACE FUNCTION financial_documents.enforce_invoice_integrity() RETURNS trigger
            LANGUAGE plpgsql AS $$
            DECLARE
                payment_row record;
                line_count bigint;
                line_subtotal numeric;
                line_discount numeric;
                line_tax numeric;
                line_total numeric;
            BEGIN
                IF TG_OP = 'INSERT' THEN
                    IF NEW."Status" <> 1 OR NEW."PublicNumber" IS NOT NULL OR NEW."SettlementPaymentTransactionId" IS NOT NULL
                       OR NEW."LastStatusTransitionAtUtc" IS NOT NULL THEN
                        RAISE EXCEPTION 'Invoice % must be persisted as a draft before it is issued.', NEW."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                    END IF;
                    RETURN NEW;
                END IF;

                IF TG_OP = 'DELETE' THEN
                    IF OLD."Status" <> 1 THEN
                        RAISE EXCEPTION 'Issued invoice % cannot be deleted.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                    END IF;
                    RETURN OLD;
                END IF;

                IF (NEW."Id", NEW."TenantId", NEW."BillingAccountId", NEW."BillingAccountOwnerType", NEW."SourceType",
                    NEW."SubscriptionPurchaseId", NEW."SourcePaymentTransactionId", NEW."ExternalSourceId", NEW."CurrencyId",
                    NEW."CurrencyCode", NEW."CurrencyMinorUnitExponent", NEW."DocumentVersion",
                    NEW."MonetaryRepresentationVersion", NEW."CreatedAtUtc", NEW."CreatedBy")
                   IS DISTINCT FROM
                   (OLD."Id", OLD."TenantId", OLD."BillingAccountId", OLD."BillingAccountOwnerType", OLD."SourceType",
                    OLD."SubscriptionPurchaseId", OLD."SourcePaymentTransactionId", OLD."ExternalSourceId", OLD."CurrencyId",
                    OLD."CurrencyCode", OLD."CurrencyMinorUnitExponent", OLD."DocumentVersion",
                    OLD."MonetaryRepresentationVersion", OLD."CreatedAtUtc", OLD."CreatedBy") THEN
                    RAISE EXCEPTION 'Invoice % identity is immutable.', OLD."Id"
                        USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                END IF;

                IF OLD."Status" <> 1 THEN
                    IF NEW."IsDeleted" THEN
                        RAISE EXCEPTION 'Issued invoice % cannot be deleted.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                    END IF;

                    IF (NEW."PublicNumber", NEW."NumberSeries", NEW."NumberSequence", NEW."IssuedAtUtc", NEW."DueAtUtc",
                        NEW."Subtotal", NEW."TotalDiscount", NEW."TaxAmount", NEW."GrandTotal",
                        NEW."IssuerName", NEW."IssuerAddressLine1", NEW."IssuerAddressLine2", NEW."IssuerCity",
                        NEW."IssuerRegion", NEW."IssuerPostalCode", NEW."IssuerCountryCode", NEW."IssuerEmail",
                        NEW."IssuerPhone", NEW."IssuerTaxIdentifier", NEW."IssuerOwnerId",
                        NEW."RecipientName", NEW."RecipientAddressLine1", NEW."RecipientAddressLine2", NEW."RecipientCity",
                        NEW."RecipientRegion", NEW."RecipientPostalCode", NEW."RecipientCountryCode", NEW."RecipientEmail",
                        NEW."RecipientPhone", NEW."RecipientTaxIdentifier", NEW."RecipientOwnerId")
                       IS DISTINCT FROM
                       (OLD."PublicNumber", OLD."NumberSeries", OLD."NumberSequence", OLD."IssuedAtUtc", OLD."DueAtUtc",
                        OLD."Subtotal", OLD."TotalDiscount", OLD."TaxAmount", OLD."GrandTotal",
                        OLD."IssuerName", OLD."IssuerAddressLine1", OLD."IssuerAddressLine2", OLD."IssuerCity",
                        OLD."IssuerRegion", OLD."IssuerPostalCode", OLD."IssuerCountryCode", OLD."IssuerEmail",
                        OLD."IssuerPhone", OLD."IssuerTaxIdentifier", OLD."IssuerOwnerId",
                        OLD."RecipientName", OLD."RecipientAddressLine1", OLD."RecipientAddressLine2", OLD."RecipientCity",
                        OLD."RecipientRegion", OLD."RecipientPostalCode", OLD."RecipientCountryCode", OLD."RecipientEmail",
                        OLD."RecipientPhone", OLD."RecipientTaxIdentifier", OLD."RecipientOwnerId") THEN
                        RAISE EXCEPTION 'Issued invoice % content is immutable.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                    END IF;
                END IF;

                IF NEW."Status" = OLD."Status" THEN
                    IF (NEW."SettlementPaymentTransactionId", NEW."PaidAtUtc", NEW."VoidedAtUtc", NEW."VoidReason",
                        NEW."VoidedBy", NEW."LastStatusTransitionAtUtc")
                       IS DISTINCT FROM
                       (OLD."SettlementPaymentTransactionId", OLD."PaidAtUtc", OLD."VoidedAtUtc", OLD."VoidReason",
                        OLD."VoidedBy", OLD."LastStatusTransitionAtUtc") THEN
                        RAISE EXCEPTION 'Invoice % lifecycle metadata cannot change without a transition.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                    END IF;
                    RETURN NEW;
                END IF;

                IF NOT ((OLD."Status" = 1 AND NEW."Status" IN (2, 5))
                     OR (OLD."Status" = 2 AND NEW."Status" IN (3, 4, 5))
                     OR (OLD."Status" = 4 AND NEW."Status" IN (3, 5))) THEN
                    RAISE EXCEPTION 'Invoice % cannot transition from status % to %.', OLD."Id", OLD."Status", NEW."Status"
                        USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                END IF;

                IF OLD."LastStatusTransitionAtUtc" IS NOT NULL
                   AND NEW."LastStatusTransitionAtUtc" < OLD."LastStatusTransitionAtUtc" THEN
                    RAISE EXCEPTION 'Invoice % state change instant cannot regress.', OLD."Id"
                        USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                END IF;

                IF NEW."Status" = 2 THEN
                    SELECT count(*), coalesce(sum("Subtotal"), 0), coalesce(sum("Discount"), 0),
                           coalesce(sum("TaxAmount"), 0), coalesce(sum("Total"), 0)
                      INTO line_count, line_subtotal, line_discount, line_tax, line_total
                      FROM financial_documents."InvoiceLines"
                     WHERE "InvoiceId" = NEW."Id" AND NOT "IsDeleted";
                    IF line_count = 0
                       OR (line_subtotal, line_discount, line_tax, line_total)
                          IS DISTINCT FROM (NEW."Subtotal", NEW."TotalDiscount", NEW."TaxAmount", NEW."GrandTotal") THEN
                        RAISE EXCEPTION 'Invoice % totals do not match its committed lines.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                    END IF;
                END IF;

                IF NEW."Status" = 3 THEN
                    SELECT "TenantId", "CurrencyId", "Amount", "PaymentStatus", "PaymentIntent", "CompletedAtUtc"
                      INTO payment_row
                      FROM payments."PaymentTransactions"
                     WHERE "Id" = NEW."SettlementPaymentTransactionId";
                    IF NOT FOUND
                       OR payment_row."PaymentStatus" <> 3
                       OR payment_row."PaymentIntent" <> 2
                       OR payment_row."CompletedAtUtc" IS NULL
                       OR payment_row."TenantId" <> NEW."TenantId"
                       OR payment_row."CurrencyId" <> NEW."CurrencyId"
                       OR payment_row."Amount" <> NEW."GrandTotal" * power(10::numeric, NEW."CurrencyMinorUnitExponent")
                       OR NEW."PaidAtUtc" IS DISTINCT FROM payment_row."CompletedAtUtc" THEN
                        RAISE EXCEPTION 'Invoice % can only be settled by its verified source payment.', OLD."Id"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Invoices';
                    END IF;
                END IF;

                RETURN NEW;
            END;
            $$;

            CREATE OR REPLACE FUNCTION financial_documents.enforce_receipt_integrity() RETURNS trigger
            LANGUAGE plpgsql AS $$
            DECLARE
                payment_row record;
            BEGIN
                IF TG_OP <> 'INSERT' THEN
                    RAISE EXCEPTION 'Receipt % is immutable after issuance.', OLD."Id"
                        USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Receipts';
                END IF;

                SELECT "TenantId", "CurrencyId", "Amount", "PaymentStatus", "CompletedAtUtc"
                  INTO payment_row
                  FROM payments."PaymentTransactions"
                 WHERE "Id" = NEW."PaymentTransactionId";
                IF NOT FOUND
                   OR payment_row."PaymentStatus" <> 3
                   OR payment_row."CompletedAtUtc" IS DISTINCT FROM NEW."VerifiedPaymentAtUtc"
                   OR payment_row."TenantId" <> NEW."TenantId"
                   OR payment_row."CurrencyId" <> NEW."CurrencyId"
                   OR payment_row."Amount" <> NEW."AmountReceived" * power(10::numeric, NEW."CurrencyMinorUnitExponent") THEN
                    RAISE EXCEPTION 'Receipt % is not backed by its verified payment.', NEW."Id"
                        USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Receipts';
                END IF;

                RETURN NEW;
            END;
            $$;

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
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionPurchases_ExpectedAmount",
                schema: "payments",
                table: "SubscriptionPurchases");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionPlanPrices_Price",
                schema: "payments",
                table: "SubscriptionPlanPrices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionPeriods_Price",
                schema: "payments",
                table: "SubscriptionPeriods");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionAllocations_NominalPrice",
                schema: "payments",
                table: "SubscriptionAllocations");

            migrationBuilder.AlterColumn<decimal>(
                name: "Amount",
                schema: "payments",
                table: "WalletTransactions",
                type: "numeric(28,9)",
                precision: 28,
                scale: 9,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)",
                oldPrecision: 18,
                oldScale: 2);

            migrationBuilder.AlterColumn<decimal>(
                name: "Balance",
                schema: "payments",
                table: "Wallets",
                type: "numeric(28,9)",
                precision: 28,
                scale: 9,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)",
                oldPrecision: 18,
                oldScale: 2);

            migrationBuilder.AlterColumn<decimal>(
                name: "ExpectedPrice",
                schema: "payments",
                table: "SubscriptionRenewals",
                type: "numeric(28,9)",
                precision: 28,
                scale: 9,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,0)",
                oldPrecision: 18);

            migrationBuilder.AlterColumn<decimal>(
                name: "ExpectedAmount",
                schema: "payments",
                table: "SubscriptionPurchases",
                type: "numeric(28,9)",
                precision: 28,
                scale: 9,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,0)",
                oldPrecision: 18);

            migrationBuilder.AlterColumn<decimal>(
                name: "Price",
                schema: "payments",
                table: "SubscriptionPlanPrices",
                type: "numeric(28,9)",
                precision: 28,
                scale: 9,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,0)",
                oldPrecision: 18);

            migrationBuilder.AlterColumn<decimal>(
                name: "Price",
                schema: "payments",
                table: "SubscriptionPeriods",
                type: "numeric(28,9)",
                precision: 28,
                scale: 9,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,0)",
                oldPrecision: 18);

            migrationBuilder.AlterColumn<decimal>(
                name: "NominalPrice",
                schema: "payments",
                table: "SubscriptionAllocations",
                type: "numeric(28,9)",
                precision: 28,
                scale: 9,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,0)",
                oldPrecision: 18);

            migrationBuilder.AlterColumn<decimal>(
                name: "Amount",
                schema: "payments",
                table: "SubscriptionActivations",
                type: "numeric(28,9)",
                precision: 28,
                scale: 9,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)",
                oldPrecision: 18,
                oldScale: 2);

            migrationBuilder.AlterColumn<decimal>(
                name: "AmountPaid",
                schema: "payments",
                table: "PaymentTransactions",
                type: "numeric(28,9)",
                precision: 28,
                scale: 9,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)",
                oldPrecision: 18,
                oldScale: 2,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "Amount",
                schema: "payments",
                table: "PaymentTransactions",
                type: "numeric(28,9)",
                precision: 28,
                scale: 9,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)",
                oldPrecision: 18,
                oldScale: 2);

            migrationBuilder.Sql(CreateWorkTablesSql);
            migrationBuilder.Sql(ValidateLegacyAmountsSql);
            migrationBuilder.Sql(ConvertLegacyAmountsSql);
            migrationBuilder.Sql(DropWorkTablesSql);
            migrationBuilder.Sql(CurrentDocumentIntegrityFunctionsSql);

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionPurchases_ExpectedAmount",
                schema: "payments",
                table: "SubscriptionPurchases",
                sql: "\"ExpectedAmount\" > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionPlanPrices_Price",
                schema: "payments",
                table: "SubscriptionPlanPrices",
                sql: "\"Price\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionPeriods_Price",
                schema: "payments",
                table: "SubscriptionPeriods",
                sql: "\"Price\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionAllocations_NominalPrice",
                schema: "payments",
                table: "SubscriptionAllocations",
                sql: "\"NominalPrice\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionPurchases_ExpectedAmount",
                schema: "payments",
                table: "SubscriptionPurchases");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionPlanPrices_Price",
                schema: "payments",
                table: "SubscriptionPlanPrices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionPeriods_Price",
                schema: "payments",
                table: "SubscriptionPeriods");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionAllocations_NominalPrice",
                schema: "payments",
                table: "SubscriptionAllocations");

            migrationBuilder.Sql(LegacyDocumentIntegrityFunctionsSql);
            migrationBuilder.Sql(CreateWorkTablesSql);
            migrationBuilder.Sql(ValidateRollbackSql);
            migrationBuilder.Sql(RevertAmountsSql);
            migrationBuilder.Sql(DropWorkTablesSql);

            migrationBuilder.AlterColumn<decimal>(
                name: "Amount",
                schema: "payments",
                table: "WalletTransactions",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(28,9)",
                oldPrecision: 28,
                oldScale: 9);

            migrationBuilder.AlterColumn<decimal>(
                name: "Balance",
                schema: "payments",
                table: "Wallets",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(28,9)",
                oldPrecision: 28,
                oldScale: 9);

            migrationBuilder.AlterColumn<decimal>(
                name: "ExpectedPrice",
                schema: "payments",
                table: "SubscriptionRenewals",
                type: "numeric(18,0)",
                precision: 18,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(28,9)",
                oldPrecision: 28,
                oldScale: 9);

            migrationBuilder.AlterColumn<decimal>(
                name: "ExpectedAmount",
                schema: "payments",
                table: "SubscriptionPurchases",
                type: "numeric(18,0)",
                precision: 18,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(28,9)",
                oldPrecision: 28,
                oldScale: 9);

            migrationBuilder.AlterColumn<decimal>(
                name: "Price",
                schema: "payments",
                table: "SubscriptionPlanPrices",
                type: "numeric(18,0)",
                precision: 18,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(28,9)",
                oldPrecision: 28,
                oldScale: 9);

            migrationBuilder.AlterColumn<decimal>(
                name: "Price",
                schema: "payments",
                table: "SubscriptionPeriods",
                type: "numeric(18,0)",
                precision: 18,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(28,9)",
                oldPrecision: 28,
                oldScale: 9);

            migrationBuilder.AlterColumn<decimal>(
                name: "NominalPrice",
                schema: "payments",
                table: "SubscriptionAllocations",
                type: "numeric(18,0)",
                precision: 18,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(28,9)",
                oldPrecision: 28,
                oldScale: 9);

            migrationBuilder.AlterColumn<decimal>(
                name: "Amount",
                schema: "payments",
                table: "SubscriptionActivations",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(28,9)",
                oldPrecision: 28,
                oldScale: 9);

            migrationBuilder.AlterColumn<decimal>(
                name: "AmountPaid",
                schema: "payments",
                table: "PaymentTransactions",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(28,9)",
                oldPrecision: 28,
                oldScale: 9,
                oldNullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "Amount",
                schema: "payments",
                table: "PaymentTransactions",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(28,9)",
                oldPrecision: 28,
                oldScale: 9);

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionPurchases_ExpectedAmount",
                schema: "payments",
                table: "SubscriptionPurchases",
                sql: "\"ExpectedAmount\" > 0 AND \"ExpectedAmount\" = trunc(\"ExpectedAmount\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionPlanPrices_Price",
                schema: "payments",
                table: "SubscriptionPlanPrices",
                sql: "\"Price\" >= 0 AND \"Price\" = trunc(\"Price\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionPeriods_Price",
                schema: "payments",
                table: "SubscriptionPeriods",
                sql: "\"Price\" >= 0 AND \"Price\" = trunc(\"Price\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionAllocations_NominalPrice",
                schema: "payments",
                table: "SubscriptionAllocations",
                sql: "\"NominalPrice\" >= 0 AND \"NominalPrice\" = trunc(\"NominalPrice\")");
        }
    }
}
