using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoServe.Migrations
{
    /// <inheritdoc />
    public partial class MovePartStockToBranch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PartStocks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PartId = table.Column<int>(type: "int", nullable: false),
                    BranchId = table.Column<int>(type: "int", nullable: false),
                    QuantityOnHand = table.Column<int>(type: "int", nullable: false),
                    ReorderLevel = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PartStocks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PartStocks_Branches_BranchId",
                        column: x => x.BranchId,
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PartStocks_Parts_PartId",
                        column: x => x.PartId,
                        principalTable: "Parts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PartStocks_BranchId",
                table: "PartStocks",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_PartStocks_PartId_BranchId",
                table: "PartStocks",
                columns: new[] { "PartId", "BranchId" },
                unique: true);

            migrationBuilder.Sql(@"
                INSERT INTO PartStocks
                    (PartId, BranchId, QuantityOnHand, ReorderLevel, CreatedAt, UpdatedAt, IsDeleted)
                SELECT p.Id, b.Id, p.QuantityOnHand, p.ReorderLevel,
                       SYSUTCDATETIME(), SYSUTCDATETIME(), 0
                FROM Parts p
                CROSS JOIN Branches b
                WHERE NOT EXISTS (
                    SELECT 1 FROM PartStocks s
                    WHERE s.PartId = p.Id AND s.BranchId = b.Id
                );");

            migrationBuilder.DropColumn(
                name: "QuantityOnHand",
                table: "Parts");

            migrationBuilder.DropColumn(
                name: "ReorderLevel",
                table: "Parts");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PartStocks");

            migrationBuilder.AddColumn<int>(
                name: "QuantityOnHand",
                table: "Parts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ReorderLevel",
                table: "Parts",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }
    }
}
