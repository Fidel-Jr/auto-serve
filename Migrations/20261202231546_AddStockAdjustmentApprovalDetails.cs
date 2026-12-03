using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoServe.Migrations
{
    /// <inheritdoc />
    public partial class AddStockAdjustmentApprovalDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MovementType",
                table: "ApprovalRequests",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PartId",
                table: "ApprovalRequests",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "QuantityChange",
                table: "ApprovalRequests",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalRequests_PartId",
                table: "ApprovalRequests",
                column: "PartId");

            migrationBuilder.AddForeignKey(
                name: "FK_ApprovalRequests_Parts_PartId",
                table: "ApprovalRequests",
                column: "PartId",
                principalTable: "Parts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ApprovalRequests_Parts_PartId",
                table: "ApprovalRequests");

            migrationBuilder.DropIndex(
                name: "IX_ApprovalRequests_PartId",
                table: "ApprovalRequests");

            migrationBuilder.DropColumn(
                name: "MovementType",
                table: "ApprovalRequests");

            migrationBuilder.DropColumn(
                name: "PartId",
                table: "ApprovalRequests");

            migrationBuilder.DropColumn(
                name: "QuantityChange",
                table: "ApprovalRequests");
        }
    }
}
