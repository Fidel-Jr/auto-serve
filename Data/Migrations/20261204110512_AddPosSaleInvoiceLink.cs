using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoServe.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPosSaleInvoiceLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Invoices_RepairOrderId",
                table: "Invoices");

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountAmount",
                table: "PosTransactions",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AlterColumn<int>(
                name: "RepairOrderId",
                table: "Invoices",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AlterColumn<int>(
                name: "CustomerId",
                table: "Invoices",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<int>(
                name: "PosTransactionId",
                table: "Invoices",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_PosTransactionId",
                table: "Invoices",
                column: "PosTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_RepairOrderId",
                table: "Invoices",
                column: "RepairOrderId");

            migrationBuilder.AddForeignKey(
                name: "FK_Invoices_PosTransactions_PosTransactionId",
                table: "Invoices",
                column: "PosTransactionId",
                principalTable: "PosTransactions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Invoices_PosTransactions_PosTransactionId",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_PosTransactionId",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_RepairOrderId",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "DiscountAmount",
                table: "PosTransactions");

            migrationBuilder.DropColumn(
                name: "PosTransactionId",
                table: "Invoices");

            migrationBuilder.AlterColumn<int>(
                name: "RepairOrderId",
                table: "Invoices",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "CustomerId",
                table: "Invoices",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_RepairOrderId",
                table: "Invoices",
                column: "RepairOrderId",
                unique: true);
        }
    }
}
