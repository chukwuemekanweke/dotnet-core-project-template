using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BackendProjectTemplate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ImplementAsynchronousExports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "exports");

            migrationBuilder.CreateTable(
                name: "ExportRequests",
                schema: "exports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ExportType = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    RequestedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedByStakeholderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorTenantId = table.Column<Guid>(type: "uuid", nullable: true),
                    IdempotencyKey = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientEmail = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    ParametersJson = table.Column<string>(type: "jsonb", nullable: false),
                    ObjectKey = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    StorageProviderKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    FileName = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: true),
                    ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    FileSizeInBytes = table.Column<long>(type: "bigint", nullable: true),
                    RecordCount = table.Column<long>(type: "bigint", nullable: true),
                    RequestedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ProcessingStartedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FailedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RequestExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AttemptCount = table.Column<int>(type: "integer", nullable: false),
                    FailureCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ProcessingToken = table.Column<Guid>(type: "uuid", nullable: true),
                    ProcessingLeaseExpiresAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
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
                    table.PrimaryKey("PK_ExportRequests", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ExportStorageAttempts",
                schema: "exports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ExportRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProcessingToken = table.Column<Guid>(type: "uuid", nullable: false),
                    ObjectKey = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                    StorageProviderKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CleanupAfterUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UploadedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CommittedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CleanedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CleanupFailureCount = table.Column<int>(type: "integer", nullable: false),
                    LastCleanupFailureCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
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
                    table.PrimaryKey("PK_ExportStorageAttempts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExportRequests_RequestedByStakeholderId_RequestedAtUtc",
                schema: "exports",
                table: "ExportRequests",
                columns: new[] { "RequestedByStakeholderId", "RequestedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ExportRequests_Status_ExpiresAtUtc",
                schema: "exports",
                table: "ExportRequests",
                columns: new[] { "Status", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ExportRequests_Status_ProcessingLeaseExpiresAtUtc",
                schema: "exports",
                table: "ExportRequests",
                columns: new[] { "Status", "ProcessingLeaseExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ExportRequests_Status_RequestExpiresAtUtc",
                schema: "exports",
                table: "ExportRequests",
                columns: new[] { "Status", "RequestExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_ExportRequests_Requester_IdempotencyKey",
                schema: "exports",
                table: "ExportRequests",
                columns: new[] { "RequestedByStakeholderId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExportStorageAttempts_CommittedAtUtc_CleanedAtUtc_CleanupAf~",
                schema: "exports",
                table: "ExportStorageAttempts",
                columns: new[] { "CommittedAtUtc", "CleanedAtUtc", "CleanupAfterUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ExportStorageAttempts_ExportRequestId",
                schema: "exports",
                table: "ExportStorageAttempts",
                column: "ExportRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_ExportStorageAttempts_ProcessingToken",
                schema: "exports",
                table: "ExportStorageAttempts",
                column: "ProcessingToken",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExportRequests",
                schema: "exports");

            migrationBuilder.DropTable(
                name: "ExportStorageAttempts",
                schema: "exports");
        }
    }
}
