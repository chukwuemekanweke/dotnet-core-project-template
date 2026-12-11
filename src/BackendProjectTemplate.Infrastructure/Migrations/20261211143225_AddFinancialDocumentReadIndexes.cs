using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BackendProjectTemplate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddFinancialDocumentReadIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Receipts_IssuedAtUtc_Id",
                schema: "financial_documents",
                table: "Receipts",
                columns: new[] { "IssuedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Receipts_TenantId_BillingAccountId_IssuedAtUtc",
                schema: "financial_documents",
                table: "Receipts",
                columns: new[] { "TenantId", "BillingAccountId", "IssuedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_IssuedAtUtc_Id",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "IssuedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_BillingAccountId_IssuedAtUtc",
                schema: "financial_documents",
                table: "Invoices",
                columns: new[] { "TenantId", "BillingAccountId", "IssuedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Receipts_IssuedAtUtc_Id",
                schema: "financial_documents",
                table: "Receipts");

            migrationBuilder.DropIndex(
                name: "IX_Receipts_TenantId_BillingAccountId_IssuedAtUtc",
                schema: "financial_documents",
                table: "Receipts");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_IssuedAtUtc_Id",
                schema: "financial_documents",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_TenantId_BillingAccountId_IssuedAtUtc",
                schema: "financial_documents",
                table: "Invoices");
        }
    }
}
