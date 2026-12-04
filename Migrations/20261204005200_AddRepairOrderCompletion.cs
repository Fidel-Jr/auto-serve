using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoServe.Migrations
{
    /// <inheritdoc />
    public partial class AddRepairOrderCompletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CompletionNote",
                table: "RepairOrders",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "QuantityUsed",
                table: "RepairOrderParts",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CompletionNote",
                table: "RepairOrders");

            migrationBuilder.DropColumn(
                name: "QuantityUsed",
                table: "RepairOrderParts");
        }
    }
}
