using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoServe.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentTenderAndChange : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AmountTendered",
                table: "Payments",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ChangeGiven",
                table: "Payments",
                type: "decimal(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AmountTendered",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "ChangeGiven",
                table: "Payments");
        }
    }
}
