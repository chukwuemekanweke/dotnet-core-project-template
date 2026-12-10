using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BackendProjectTemplate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddFinancialDocumentsDomain : Migration
    {
        private const string IntegrityFunctionsSql = """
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

            CREATE OR REPLACE FUNCTION financial_documents.enforce_invoice_line_integrity() RETURNS trigger
            LANGUAGE plpgsql AS $$
            DECLARE
                parent_status integer;
            BEGIN
                IF TG_OP IN ('UPDATE', 'DELETE') THEN
                    SELECT "Status" INTO parent_status
                      FROM financial_documents."Invoices" WHERE "Id" = OLD."InvoiceId" FOR SHARE;
                    IF FOUND AND parent_status <> 1 THEN
                        RAISE EXCEPTION 'Lines on issued invoice % are immutable.', OLD."InvoiceId"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_InvoiceLines';
                    END IF;
                END IF;

                IF TG_OP IN ('INSERT', 'UPDATE') THEN
                    SELECT "Status" INTO parent_status
                      FROM financial_documents."Invoices" WHERE "Id" = NEW."InvoiceId" FOR SHARE;
                    IF FOUND AND parent_status <> 1 THEN
                        RAISE EXCEPTION 'Lines on issued invoice % are immutable.', NEW."InvoiceId"
                            USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_InvoiceLines';
                    END IF;
                END IF;

                RETURN COALESCE(NEW, OLD);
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

            CREATE OR REPLACE FUNCTION financial_documents.reject_truncate() RETURNS trigger
            LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'Financial document table % cannot be truncated.', TG_TABLE_NAME
                    USING ERRCODE = 'integrity_constraint_violation', CONSTRAINT = 'TR_FinancialDocuments_Truncate';
            END;
            $$;
            """;

        private const string IntegrityTriggersSql = """
            CREATE TRIGGER "TR_FinancialDocuments_Invoices"
                BEFORE INSERT OR UPDATE OR DELETE ON financial_documents."Invoices"
                FOR EACH ROW EXECUTE FUNCTION financial_documents.enforce_invoice_integrity();
            CREATE TRIGGER "TR_FinancialDocuments_InvoiceLines"
                BEFORE INSERT OR UPDATE OR DELETE ON financial_documents."InvoiceLines"
                FOR EACH ROW EXECUTE FUNCTION financial_documents.enforce_invoice_line_integrity();
            CREATE TRIGGER "TR_FinancialDocuments_Receipts"
                BEFORE INSERT OR UPDATE OR DELETE ON financial_documents."Receipts"
                FOR EACH ROW EXECUTE FUNCTION financial_documents.enforce_receipt_integrity();
            CREATE TRIGGER "TR_FinancialDocuments_Invoices_Truncate"
                BEFORE TRUNCATE ON financial_documents."Invoices"
                FOR EACH STATEMENT EXECUTE FUNCTION financial_documents.reject_truncate();
            CREATE TRIGGER "TR_FinancialDocuments_InvoiceLines_Truncate"
                BEFORE TRUNCATE ON financial_documents."InvoiceLines"
                FOR EACH STATEMENT EXECUTE FUNCTION financial_documents.reject_truncate();
            CREATE TRIGGER "TR_FinancialDocuments_Receipts_Truncate"
                BEFORE TRUNCATE ON financial_documents."Receipts"
                FOR EACH STATEMENT EXECUTE FUNCTION financial_documents.reject_truncate();
            """;

        private const string DropIntegritySql = """
            DROP TRIGGER IF EXISTS "TR_FinancialDocuments_Invoices" ON financial_documents."Invoices";
            DROP TRIGGER IF EXISTS "TR_FinancialDocuments_InvoiceLines" ON financial_documents."InvoiceLines";
            DROP TRIGGER IF EXISTS "TR_FinancialDocuments_Receipts" ON financial_documents."Receipts";
            DROP TRIGGER IF EXISTS "TR_FinancialDocuments_Invoices_Truncate" ON financial_documents."Invoices";
            DROP TRIGGER IF EXISTS "TR_FinancialDocuments_InvoiceLines_Truncate" ON financial_documents."InvoiceLines";
            DROP TRIGGER IF EXISTS "TR_FinancialDocuments_Receipts_Truncate" ON financial_documents."Receipts";
            DROP FUNCTION IF EXISTS financial_documents.enforce_invoice_integrity();
            DROP FUNCTION IF EXISTS financial_documents.enforce_invoice_line_integrity();
            DROP FUNCTION IF EXISTS financial_documents.enforce_receipt_integrity();
            DROP FUNCTION IF EXISTS financial_documents.reject_truncate();
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "financial_documents");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_SubscriptionPurchases_InvoiceSource",
                schema: "payments",
                table: "SubscriptionPurchases",
                columns: new[] { "TenantId", "BillingAccountId", "Id", "ExpectedCurrencyId", "PaymentTransactionId" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_PaymentTransactions_TenantId_Id_CurrencyId",
                schema: "payments",
                table: "PaymentTransactions",
                columns: new[] { "TenantId", "Id", "CurrencyId" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_BillingAccounts_TenantId_Id_OwnerType",
                schema: "payments",
                table: "BillingAccounts",
                columns: new[] { "TenantId", "Id", "OwnerType" });

            migrationBuilder.CreateTable(
                name: "DocumentNumberSequences",
                schema: "financial_documents",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentType = table.Column<int>(type: "integer", nullable: false),
                    Series = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    LastAllocatedValue = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentNumberSequences", x => new { x.TenantId, x.DocumentType, x.Series });
                    table.CheckConstraint("CK_DocumentNumberSequences_LastAllocatedValue", "\"LastAllocatedValue\" > 0");
                });

            migrationBuilder.CreateTable(
                name: "Invoices",
                schema: "financial_documents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    BillingAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    BillingAccountOwnerType = table.Column<int>(type: "integer", nullable: false),
                    PublicNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    NumberSeries = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    NumberSequence = table.Column<long>(type: "bigint", nullable: true),
                    DocumentVersion = table.Column<int>(type: "integer", nullable: false),
                    MonetaryRepresentationVersion = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    SourceType = table.Column<int>(type: "integer", nullable: false),
                    SubscriptionPurchaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourcePaymentTransactionId = table.Column<Guid>(type: "uuid", nullable: true),
                    SettlementPaymentTransactionId = table.Column<Guid>(type: "uuid", nullable: true),
                    ExternalSourceId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    IssuerName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    IssuerAddressLine1 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerAddressLine2 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerCity = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerRegion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerPostalCode = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerCountryCode = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    IssuerEmail = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerPhone = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerTaxIdentifier = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IssuerOwnerId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecipientName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RecipientAddressLine1 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientAddressLine2 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientCity = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientRegion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientPostalCode = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientCountryCode = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    RecipientEmail = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientPhone = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientTaxIdentifier = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientOwnerId = table.Column<Guid>(type: "uuid", nullable: true),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    CurrencyCode = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    CurrencyMinorUnitExponent = table.Column<byte>(type: "smallint", nullable: false),
                    Subtotal = table.Column<decimal>(type: "numeric(28,9)", precision: 28, scale: 9, nullable: false),
                    TotalDiscount = table.Column<decimal>(type: "numeric(28,9)", precision: 28, scale: 9, nullable: false),
                    TaxAmount = table.Column<decimal>(type: "numeric(28,9)", precision: 28, scale: 9, nullable: false),
                    GrandTotal = table.Column<decimal>(type: "numeric(28,9)", precision: 28, scale: 9, nullable: false),
                    IssuedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DueAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PaidAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VoidedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastStatusTransitionAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VoidReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    VoidedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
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
                    table.PrimaryKey("PK_Invoices", x => x.Id);
                    table.UniqueConstraint("AK_Invoices_TenantId_BillingAccountId_Id_CurrencyId", x => new { x.TenantId, x.BillingAccountId, x.Id, x.CurrencyId });
                    table.CheckConstraint("CK_Invoices_Amounts", "\"Subtotal\" >= 0 AND \"TotalDiscount\" >= 0 AND \"TaxAmount\" >= 0 AND \"GrandTotal\" >= 0\nAND \"TotalDiscount\" <= \"Subtotal\"\nAND \"GrandTotal\" = \"Subtotal\" - \"TotalDiscount\" + \"TaxAmount\"");
                    table.CheckConstraint("CK_Invoices_Currency", "\"CurrencyMinorUnitExponent\" BETWEEN 0 AND 4\nAND \"CurrencyCode\" ~ '^[A-Z][A-Z][A-Z]$'\nAND \"Subtotal\" = round(\"Subtotal\", \"CurrencyMinorUnitExponent\")\nAND \"TotalDiscount\" = round(\"TotalDiscount\", \"CurrencyMinorUnitExponent\")\nAND \"TaxAmount\" = round(\"TaxAmount\", \"CurrencyMinorUnitExponent\")\nAND \"GrandTotal\" = round(\"GrandTotal\", \"CurrencyMinorUnitExponent\")");
                    table.CheckConstraint("CK_Invoices_Numbering", "(\"Status\" = 1 AND \"PublicNumber\" IS NULL AND \"NumberSequence\" IS NULL AND \"NumberSeries\" IS NULL)\nOR (\"Status\" IN (2, 3, 4)\n    AND \"PublicNumber\" IS NOT NULL AND \"NumberSequence\" IS NOT NULL AND \"NumberSeries\" IS NOT NULL)\nOR (\"Status\" = 5\n    AND ((\"PublicNumber\" IS NULL AND \"NumberSequence\" IS NULL AND \"NumberSeries\" IS NULL AND \"IssuedAtUtc\" IS NULL)\n        OR (\"PublicNumber\" IS NOT NULL AND \"NumberSequence\" IS NOT NULL AND \"NumberSeries\" IS NOT NULL AND \"IssuedAtUtc\" IS NOT NULL)))");
                    table.CheckConstraint("CK_Invoices_Parties", "\"IssuedAtUtc\" IS NULL\nOR (\"IssuerName\" IS NOT NULL AND \"IssuerCountryCode\" IS NOT NULL\n    AND \"RecipientName\" IS NOT NULL AND \"RecipientCountryCode\" IS NOT NULL)");
                    table.CheckConstraint("CK_Invoices_Settlement", "(\"Status\" = 3\n    AND \"SettlementPaymentTransactionId\" IS NOT NULL AND \"PaidAtUtc\" IS NOT NULL\n    AND \"SourceType\" = 1\n    AND \"SettlementPaymentTransactionId\" = \"SourcePaymentTransactionId\")\nOR (\"Status\" <> 3\n    AND \"SettlementPaymentTransactionId\" IS NULL AND \"PaidAtUtc\" IS NULL)");
                    table.CheckConstraint("CK_Invoices_Source", "(\"SourceType\" = 1\n    AND \"SubscriptionPurchaseId\" IS NOT NULL AND \"SourcePaymentTransactionId\" IS NOT NULL\n    AND \"ExternalSourceId\" IS NULL)\nOR (\"SourceType\" = 4\n    AND \"SubscriptionPurchaseId\" IS NULL AND \"SourcePaymentTransactionId\" IS NULL\n    AND \"ExternalSourceId\" IS NOT NULL AND char_length(btrim(\"ExternalSourceId\")) > 0)");
                    table.CheckConstraint("CK_Invoices_Timestamps", "(\"DueAtUtc\" IS NULL OR (\"IssuedAtUtc\" IS NOT NULL AND \"DueAtUtc\" >= \"IssuedAtUtc\"))\nAND (\"Status\" <> 1 OR (\"IssuedAtUtc\" IS NULL AND \"LastStatusTransitionAtUtc\" IS NULL))\nAND (\"Status\" NOT IN (2, 3, 4)\n    OR (\"IssuedAtUtc\" IS NOT NULL AND \"LastStatusTransitionAtUtc\" >= \"IssuedAtUtc\"))\nAND (\"Status\" <> 4 OR (\"DueAtUtc\" IS NOT NULL AND \"LastStatusTransitionAtUtc\" > \"DueAtUtc\"))\nAND (\"Status\" <> 3 OR \"PaidAtUtc\" <= \"LastStatusTransitionAtUtc\")\nAND ((\"Status\" = 5) = (\"VoidedAtUtc\" IS NOT NULL AND \"VoidReason\" IS NOT NULL AND \"VoidedBy\" IS NOT NULL))\nAND (\"Status\" <> 5 OR \"LastStatusTransitionAtUtc\" = \"VoidedAtUtc\")");
                    table.ForeignKey(
                        name: "FK_Invoices_BillingAccounts_TenantId_BillingAccountId_BillingA~",
                        columns: x => new { x.TenantId, x.BillingAccountId, x.BillingAccountOwnerType },
                        principalSchema: "payments",
                        principalTable: "BillingAccounts",
                        principalColumns: new[] { "TenantId", "Id", "OwnerType" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Invoices_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalSchema: "payments",
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Invoices_PaymentTransactions_SettlementPayment",
                        columns: x => new { x.TenantId, x.SettlementPaymentTransactionId, x.CurrencyId },
                        principalSchema: "payments",
                        principalTable: "PaymentTransactions",
                        principalColumns: new[] { "TenantId", "Id", "CurrencyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Invoices_PaymentTransactions_SourcePayment",
                        columns: x => new { x.TenantId, x.SourcePaymentTransactionId, x.CurrencyId },
                        principalSchema: "payments",
                        principalTable: "PaymentTransactions",
                        principalColumns: new[] { "TenantId", "Id", "CurrencyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Invoices_SubscriptionPurchases_Source",
                        columns: x => new { x.TenantId, x.BillingAccountId, x.SubscriptionPurchaseId, x.CurrencyId, x.SourcePaymentTransactionId },
                        principalSchema: "payments",
                        principalTable: "SubscriptionPurchases",
                        principalColumns: new[] { "TenantId", "BillingAccountId", "Id", "ExpectedCurrencyId", "PaymentTransactionId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InvoiceLines",
                schema: "financial_documents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    UnitAmount = table.Column<decimal>(type: "numeric(28,9)", precision: 28, scale: 9, nullable: false),
                    Discount = table.Column<decimal>(type: "numeric(28,9)", precision: 28, scale: 9, nullable: false),
                    TaxPolicyType = table.Column<int>(type: "integer", nullable: false),
                    TaxCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    TaxPercentageRate = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: false),
                    Subtotal = table.Column<decimal>(type: "numeric(28,9)", precision: 28, scale: 9, nullable: false),
                    TaxAmount = table.Column<decimal>(type: "numeric(28,9)", precision: 28, scale: 9, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(28,9)", precision: 28, scale: 9, nullable: false),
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
                    table.PrimaryKey("PK_InvoiceLines", x => x.Id);
                    table.CheckConstraint("CK_InvoiceLines_Amounts", "\"UnitAmount\" >= 0 AND \"Discount\" >= 0 AND \"Subtotal\" >= \"Discount\" AND \"TaxAmount\" >= 0 AND \"Total\" >= 0 AND \"Total\" = \"Subtotal\" - \"Discount\" + \"TaxAmount\"");
                    table.CheckConstraint("CK_InvoiceLines_Quantity", "\"Quantity\" > 0");
                    table.CheckConstraint("CK_InvoiceLines_Tax", "(\"TaxPolicyType\" = 1 AND \"TaxPercentageRate\" = 0) OR (\"TaxPolicyType\" = 2 AND \"TaxPercentageRate\" > 0 AND \"TaxPercentageRate\" <= 100)");
                    table.ForeignKey(
                        name: "FK_InvoiceLines_Invoices_InvoiceId",
                        column: x => x.InvoiceId,
                        principalSchema: "financial_documents",
                        principalTable: "Invoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Receipts",
                schema: "financial_documents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    BillingAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    BillingAccountOwnerType = table.Column<int>(type: "integer", nullable: false),
                    PublicNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    NumberSeries = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NumberSequence = table.Column<long>(type: "bigint", nullable: false),
                    IssuedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    VerifiedPaymentAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    CurrencyCode = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    CurrencyMinorUnitExponent = table.Column<byte>(type: "smallint", nullable: false),
                    AmountReceived = table.Column<decimal>(type: "numeric(28,9)", precision: 28, scale: 9, nullable: false),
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
                    RecipientName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RecipientAddressLine1 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientAddressLine2 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientCity = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientRegion = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientPostalCode = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientCountryCode = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    RecipientEmail = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientPhone = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientTaxIdentifier = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    RecipientOwnerId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceType = table.Column<int>(type: "integer", nullable: false),
                    IssuancePurpose = table.Column<int>(type: "integer", nullable: false),
                    PaymentTransactionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RelatedInvoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    DocumentVersion = table.Column<int>(type: "integer", nullable: false),
                    MonetaryRepresentationVersion = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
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
                    table.PrimaryKey("PK_Receipts", x => x.Id);
                    table.CheckConstraint("CK_Receipts_Amount", "\"AmountReceived\" > 0 AND \"AmountReceived\" = round(\"AmountReceived\", \"CurrencyMinorUnitExponent\")");
                    table.CheckConstraint("CK_Receipts_Currency", "\"CurrencyMinorUnitExponent\" BETWEEN 0 AND 4 AND \"CurrencyCode\" ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("CK_Receipts_IssuancePurpose", "\"IssuancePurpose\" IN (1)");
                    table.CheckConstraint("CK_Receipts_Source", "\"SourceType\" = 2");
                    table.CheckConstraint("CK_Receipts_Timestamps", "\"IssuedAtUtc\" >= \"VerifiedPaymentAtUtc\"");
                    table.ForeignKey(
                        name: "FK_Receipts_BillingAccounts_TenantId_BillingAccountId_BillingA~",
                        columns: x => new { x.TenantId, x.BillingAccountId, x.BillingAccountOwnerType },
                        principalSchema: "payments",
                        principalTable: "BillingAccounts",
                        principalColumns: new[] { "TenantId", "Id", "OwnerType" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Receipts_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalSchema: "payments",
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Receipts_Invoices_TenantId_BillingAccountId_RelatedInvoiceI~",
                        columns: x => new { x.TenantId, x.BillingAccountId, x.RelatedInvoiceId, x.CurrencyId },
                        principalSchema: "financial_documents",
                        principalTable: "Invoices",
                        principalColumns: new[] { "TenantId", "BillingAccountId", "Id", "CurrencyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Receipts_PaymentTransactions_TenantId_PaymentTransactionId_~",
                        columns: x => new { x.TenantId, x.PaymentTransactionId, x.CurrencyId },
                        principalSchema: "payments",
                        principalTable: "PaymentTransactions",
                        principalColumns: new[] { "TenantId", "Id", "CurrencyId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InvoiceLines_InvoiceId_Sequence",
                schema: "financial_documents",
                table: "InvoiceLines",
                columns: new[] { "InvoiceId", "Sequence" },
                unique: true,
                filter: "\"IsDeleted\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_CurrencyId",
                schema: "financial_documents",
                table: "Invoices",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_BillingAccountId_BillingAccountOwnerType",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "BillingAccountId", "BillingAccountOwnerType" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_BillingAccountId_CreatedAtUtc",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "BillingAccountId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_BillingAccountId_SubscriptionPurchaseId_C~",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "BillingAccountId", "SubscriptionPurchaseId", "CurrencyId", "SourcePaymentTransactionId" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_SettlementPaymentTransactionId_CurrencyId",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "SettlementPaymentTransactionId", "CurrencyId" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_SourcePaymentTransactionId_CurrencyId",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "SourcePaymentTransactionId", "CurrencyId" });

            migrationBuilder.CreateIndex(
                name: "UX_Invoices_Tenant_PublicNumber",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "PublicNumber" },
                unique: true,
                filter: "\"PublicNumber\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Invoices_Tenant_Series_Sequence",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "NumberSeries", "NumberSequence" },
                unique: true,
                filter: "\"NumberSequence\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Invoices_Tenant_SettlementPayment",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "SettlementPaymentTransactionId" },
                unique: true,
                filter: "\"SettlementPaymentTransactionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Invoices_Tenant_SubscriptionPurchase_NotVoid",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "SubscriptionPurchaseId" },
                unique: true,
                filter: "\"SubscriptionPurchaseId\" IS NOT NULL AND \"Status\" <> 5");

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_CurrencyId",
                schema: "financial_documents",
                table: "Receipts",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_TenantId_BillingAccountId_BillingAccountOwnerType",
                schema: "financial_documents",
                table: "Receipts",
                columns: new[] { "TenantId", "BillingAccountId", "BillingAccountOwnerType" });

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_TenantId_BillingAccountId_RelatedInvoiceId_Currenc~",
                schema: "financial_documents",
                table: "Receipts",
                columns: new[] { "TenantId", "BillingAccountId", "RelatedInvoiceId", "CurrencyId" });

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_TenantId_NumberSeries_NumberSequence",
                schema: "financial_documents",
                table: "Receipts",
                columns: new[] { "TenantId", "NumberSeries", "NumberSequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_TenantId_PaymentTransactionId_CurrencyId",
                schema: "financial_documents",
                table: "Receipts",
                columns: new[] { "TenantId", "PaymentTransactionId", "CurrencyId" });

            migrationBuilder.CreateIndex(
                name: "UX_Receipts_Tenant_OriginalPayment",
                schema: "financial_documents",
                table: "Receipts",
                columns: new[] { "TenantId", "PaymentTransactionId" },
                unique: true,
                filter: "\"IssuancePurpose\" = 1");

            migrationBuilder.CreateIndex(
                name: "UX_Receipts_Tenant_PublicNumber",
                schema: "financial_documents",
                table: "Receipts",
                columns: new[] { "TenantId", "PublicNumber" },
                unique: true);

            // Database-side integrity for writes that bypass the EF SaveChanges interceptors (ExecuteUpdate,
            // ExecuteDelete, raw SQL). Privileged maintenance (superuser, session_replication_role = replica,
            // disabling or dropping triggers) remains outside these safeguards by design.
            migrationBuilder.Sql(IntegrityFunctionsSql);
            migrationBuilder.Sql(IntegrityTriggersSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(DropIntegritySql);

            migrationBuilder.DropTable(
                name: "DocumentNumberSequences",
                schema: "financial_documents");

            migrationBuilder.DropTable(
                name: "InvoiceLines",
                schema: "financial_documents");

            migrationBuilder.DropTable(
                name: "Receipts",
                schema: "financial_documents");

            migrationBuilder.DropTable(
                name: "Invoices",
                schema: "financial_documents");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_SubscriptionPurchases_InvoiceSource",
                schema: "payments",
                table: "SubscriptionPurchases");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_PaymentTransactions_TenantId_Id_CurrencyId",
                schema: "payments",
                table: "PaymentTransactions");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_BillingAccounts_TenantId_Id_OwnerType",
                schema: "payments",
                table: "BillingAccounts");
        }
    }
}
