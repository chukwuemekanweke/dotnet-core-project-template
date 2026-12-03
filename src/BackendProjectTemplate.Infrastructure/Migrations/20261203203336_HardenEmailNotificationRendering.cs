using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BackendProjectTemplate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class HardenEmailNotificationRendering : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Preheader",
                schema: "notifications",
                table: "EmailNotificationTemplates",
                type: "character varying(250)",
                maxLength: 250,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "BrandKey",
                schema: "notifications",
                table: "EmailNotificationLogs",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FailureCategory",
                schema: "notifications",
                table: "EmailNotificationLogs",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SuppressedAtUtc",
                schema: "notifications",
                table: "EmailNotificationLogs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SuppressionReason",
                schema: "notifications",
                table: "EmailNotificationLogs",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TemplateVersion",
                schema: "notifications",
                table: "EmailNotificationLogs",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Preheader",
                schema: "notifications",
                table: "EmailNotificationTemplates");

            migrationBuilder.DropColumn(
                name: "BrandKey",
                schema: "notifications",
                table: "EmailNotificationLogs");

            migrationBuilder.DropColumn(
                name: "FailureCategory",
                schema: "notifications",
                table: "EmailNotificationLogs");

            migrationBuilder.DropColumn(
                name: "SuppressedAtUtc",
                schema: "notifications",
                table: "EmailNotificationLogs");

            migrationBuilder.DropColumn(
                name: "SuppressionReason",
                schema: "notifications",
                table: "EmailNotificationLogs");

            migrationBuilder.DropColumn(
                name: "TemplateVersion",
                schema: "notifications",
                table: "EmailNotificationLogs");
        }
    }
}
