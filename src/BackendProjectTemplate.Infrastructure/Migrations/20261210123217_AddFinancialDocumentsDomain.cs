using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BackendProjectTemplate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddFinancialDocumentsDomain : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "financial_documents");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_SubscriptionPurchases_TenantId_Id",
                schema: "payments",
                table: "SubscriptionPurchases",
                columns: new[] { "TenantId", "Id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_PaymentTransactions_TenantId_Id",
                schema: "payments",
                table: "PaymentTransactions",
                columns: new[] { "TenantId", "Id" });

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
                    LastAllocatedValue = table.Column<long>(type: "bigint", nullable: false)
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
                    PaymentTransactionId = table.Column<Guid>(type: "uuid", nullable: true),
                    SettlementPaymentTransactionId = table.Column<Guid>(type: "uuid", nullable: true),
                    WalletTransactionId = table.Column<Guid>(type: "uuid", nullable: true),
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
                    SubtotalMinorUnits = table.Column<long>(type: "bigint", nullable: false),
                    TotalDiscountMinorUnits = table.Column<long>(type: "bigint", nullable: false),
                    TaxMinorUnits = table.Column<long>(type: "bigint", nullable: false),
                    GrandTotalMinorUnits = table.Column<long>(type: "bigint", nullable: false),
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
                    table.UniqueConstraint("AK_Invoices_TenantId_BillingAccountId_Id", x => new { x.TenantId, x.BillingAccountId, x.Id });
                    table.UniqueConstraint("AK_Invoices_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Invoices_Amounts", "\"SubtotalMinorUnits\" >= 0 AND \"TotalDiscountMinorUnits\" >= 0 AND \"TaxMinorUnits\" >= 0 AND \"GrandTotalMinorUnits\" >= 0");
                    table.CheckConstraint("CK_Invoices_Numbering", "(\"Status\" = 1 AND \"PublicNumber\" IS NULL AND \"NumberSequence\" IS NULL AND \"NumberSeries\" IS NULL) OR (\"Status\" <> 1 AND \"PublicNumber\" IS NOT NULL AND \"NumberSequence\" IS NOT NULL AND \"NumberSeries\" IS NOT NULL) OR (\"Status\" = 5)");
                    table.CheckConstraint("CK_Invoices_Settlement", "(\"Status\" = 3 AND \"SettlementPaymentTransactionId\" IS NOT NULL AND \"PaidAtUtc\" IS NOT NULL) OR (\"Status\" <> 3 AND \"SettlementPaymentTransactionId\" IS NULL AND \"PaidAtUtc\" IS NULL)");
                    table.CheckConstraint("CK_Invoices_Source", "(\"SourceType\" = 1 AND \"SubscriptionPurchaseId\" IS NOT NULL AND \"PaymentTransactionId\" IS NULL AND \"WalletTransactionId\" IS NULL AND \"ExternalSourceId\" IS NULL) OR (\"SourceType\" = 2 AND \"SubscriptionPurchaseId\" IS NULL AND \"PaymentTransactionId\" IS NOT NULL AND \"WalletTransactionId\" IS NULL AND \"ExternalSourceId\" IS NULL) OR (\"SourceType\" = 3 AND \"SubscriptionPurchaseId\" IS NULL AND \"PaymentTransactionId\" IS NOT NULL AND \"WalletTransactionId\" IS NOT NULL AND \"ExternalSourceId\" IS NULL) OR (\"SourceType\" = 4 AND \"SubscriptionPurchaseId\" IS NULL AND \"PaymentTransactionId\" IS NULL AND \"WalletTransactionId\" IS NULL AND \"ExternalSourceId\" IS NOT NULL)");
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
                        name: "FK_Invoices_PaymentTransactions_TenantId_PaymentTransactionId",
                        columns: x => new { x.TenantId, x.PaymentTransactionId },
                        principalSchema: "payments",
                        principalTable: "PaymentTransactions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Invoices_PaymentTransactions_TenantId_SettlementPaymentTran~",
                        columns: x => new { x.TenantId, x.SettlementPaymentTransactionId },
                        principalSchema: "payments",
                        principalTable: "PaymentTransactions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Invoices_SubscriptionPurchases_TenantId_SubscriptionPurchas~",
                        columns: x => new { x.TenantId, x.SubscriptionPurchaseId },
                        principalSchema: "payments",
                        principalTable: "SubscriptionPurchases",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Invoices_WalletTransactions_WalletTransactionId",
                        column: x => x.WalletTransactionId,
                        principalSchema: "payments",
                        principalTable: "WalletTransactions",
                        principalColumn: "Id",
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
                    UnitAmountMinorUnits = table.Column<long>(type: "bigint", nullable: false),
                    DiscountMinorUnits = table.Column<long>(type: "bigint", nullable: false),
                    TaxPolicyType = table.Column<int>(type: "integer", nullable: false),
                    TaxCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    TaxRateBasisPoints = table.Column<int>(type: "integer", nullable: false),
                    SubtotalMinorUnits = table.Column<long>(type: "bigint", nullable: false),
                    TaxMinorUnits = table.Column<long>(type: "bigint", nullable: false),
                    TotalMinorUnits = table.Column<long>(type: "bigint", nullable: false),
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
                    table.CheckConstraint("CK_InvoiceLines_Amounts", "\"UnitAmountMinorUnits\" > 0 AND \"DiscountMinorUnits\" >= 0 AND \"SubtotalMinorUnits\" >= \"DiscountMinorUnits\" AND \"TaxMinorUnits\" >= 0 AND \"TotalMinorUnits\" >= 0");
                    table.CheckConstraint("CK_InvoiceLines_Quantity", "\"Quantity\" > 0");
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
                    AmountReceivedMinorUnits = table.Column<long>(type: "bigint", nullable: false),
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
                    SourceIdentity = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    IssuancePurpose = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    PaymentTransactionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RelatedInvoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    DocumentVersion = table.Column<int>(type: "integer", nullable: false),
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
                    table.UniqueConstraint("AK_Receipts_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Receipts_Amount", "\"AmountReceivedMinorUnits\" > 0");
                    table.CheckConstraint("CK_Receipts_Source", "\"SourceType\" = 2 AND \"PaymentTransactionId\" IS NOT NULL");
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
                        name: "FK_Receipts_Invoices_TenantId_BillingAccountId_RelatedInvoiceId",
                        columns: x => new { x.TenantId, x.BillingAccountId, x.RelatedInvoiceId },
                        principalSchema: "financial_documents",
                        principalTable: "Invoices",
                        principalColumns: new[] { "TenantId", "BillingAccountId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Receipts_PaymentTransactions_TenantId_PaymentTransactionId",
                        columns: x => new { x.TenantId, x.PaymentTransactionId },
                        principalSchema: "payments",
                        principalTable: "PaymentTransactions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReceiptLines",
                schema: "financial_documents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReceiptId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    AmountMinorUnits = table.Column<long>(type: "bigint", nullable: false),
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
                    table.PrimaryKey("PK_ReceiptLines", x => x.Id);
                    table.CheckConstraint("CK_ReceiptLines_Amount", "\"AmountMinorUnits\" > 0");
                    table.ForeignKey(
                        name: "FK_ReceiptLines_Receipts_ReceiptId",
                        column: x => x.ReceiptId,
                        principalSchema: "financial_documents",
                        principalTable: "Receipts",
                        principalColumn: "Id",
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
                name: "IX_Invoices_TenantId_PaymentTransactionId",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "PaymentTransactionId" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_SettlementPaymentTransactionId",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "SettlementPaymentTransactionId" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_SubscriptionPurchaseId",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "SubscriptionPurchaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_WalletTransactionId",
                schema: "financial_documents",
                table: "Invoices",
                column: "WalletTransactionId");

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
                name: "IX_ReceiptLines_ReceiptId_Sequence",
                schema: "financial_documents",
                table: "ReceiptLines",
                columns: new[] { "ReceiptId", "Sequence" },
                unique: true);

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
                name: "IX_Receipts_TenantId_BillingAccountId_RelatedInvoiceId",
                schema: "financial_documents",
                table: "Receipts",
                columns: new[] { "TenantId", "BillingAccountId", "RelatedInvoiceId" });

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_TenantId_NumberSeries_NumberSequence",
                schema: "financial_documents",
                table: "Receipts",
                columns: new[] { "TenantId", "NumberSeries", "NumberSequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_TenantId_PaymentTransactionId",
                schema: "financial_documents",
                table: "Receipts",
                columns: new[] { "TenantId", "PaymentTransactionId" });

            migrationBuilder.CreateIndex(
                name: "UX_Receipts_Tenant_PublicNumber",
                schema: "financial_documents",
                table: "Receipts",
                columns: new[] { "TenantId", "PublicNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Receipts_Tenant_Source_Purpose",
                schema: "financial_documents",
                table: "Receipts",
                columns: new[] { "TenantId", "SourceType", "SourceIdentity", "IssuancePurpose" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DocumentNumberSequences",
                schema: "financial_documents");

            migrationBuilder.DropTable(
                name: "InvoiceLines",
                schema: "financial_documents");

            migrationBuilder.DropTable(
                name: "ReceiptLines",
                schema: "financial_documents");

            migrationBuilder.DropTable(
                name: "Receipts",
                schema: "financial_documents");

            migrationBuilder.DropTable(
                name: "Invoices",
                schema: "financial_documents");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_SubscriptionPurchases_TenantId_Id",
                schema: "payments",
                table: "SubscriptionPurchases");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_PaymentTransactions_TenantId_Id",
                schema: "payments",
                table: "PaymentTransactions");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_BillingAccounts_TenantId_Id_OwnerType",
                schema: "payments",
                table: "BillingAccounts");
        }
    }
}
