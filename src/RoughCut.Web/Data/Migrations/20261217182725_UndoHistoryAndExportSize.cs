using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoughCut.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class UndoHistoryAndExportSize : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "PlanRevisions",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Edit");

            migrationBuilder.AddColumn<int>(
                name: "Height",
                table: "Exports",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Kind",
                table: "PlanRevisions");

            migrationBuilder.DropColumn(
                name: "Height",
                table: "Exports");
        }
    }
}
