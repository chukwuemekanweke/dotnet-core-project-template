using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BackendProjectTemplate.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCursorPaginationIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Users_CreatedAtUtc_Id",
                schema: "authentication",
                table: "Users",
                columns: new[] { "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Stakeholders_CreatedAtUtc_Id",
                schema: "stakeholders",
                table: "Stakeholders",
                columns: new[] { "CreatedAtUtc", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_CreatedAtUtc_Id",
                schema: "authentication",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Stakeholders_CreatedAtUtc_Id",
                schema: "stakeholders",
                table: "Stakeholders");
        }
    }
}
