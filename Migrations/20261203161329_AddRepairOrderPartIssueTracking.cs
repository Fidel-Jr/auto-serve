using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoServe.Migrations
{
    /// <inheritdoc />
    public partial class AddRepairOrderPartIssueTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "IssuedToTechnicianId",
                table: "RepairOrderParts",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "QuantityIssued",
                table: "RepairOrderParts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_RepairOrderParts_IssuedToTechnicianId",
                table: "RepairOrderParts",
                column: "IssuedToTechnicianId");

            migrationBuilder.AddForeignKey(
                name: "FK_RepairOrderParts_Technicians_IssuedToTechnicianId",
                table: "RepairOrderParts",
                column: "IssuedToTechnicianId",
                principalTable: "Technicians",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RepairOrderParts_Technicians_IssuedToTechnicianId",
                table: "RepairOrderParts");

            migrationBuilder.DropIndex(
                name: "IX_RepairOrderParts_IssuedToTechnicianId",
                table: "RepairOrderParts");

            migrationBuilder.DropColumn(
                name: "IssuedToTechnicianId",
                table: "RepairOrderParts");

            migrationBuilder.DropColumn(
                name: "QuantityIssued",
                table: "RepairOrderParts");
        }
    }
}
