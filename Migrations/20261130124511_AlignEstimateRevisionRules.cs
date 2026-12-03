using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoServe.Migrations
{
    /// <inheritdoc />
    public partial class AlignEstimateRevisionRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Estimates_RepairOrderId",
                table: "Estimates");

            migrationBuilder.AddColumn<string>(
                name: "DiscountReason",
                table: "Estimates",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FollowUpDate",
                table: "EstimateApprovals",
                type: "datetime2",
                nullable: true);

            migrationBuilder.Sql(@"
                INSERT INTO RepairOrderStatusHistory
                    (RepairOrderId, FromStatus, ToStatus, ChangedBy, Remarks, CreatedAt)
                SELECT
                    repairOrder.Id, 3, 3, repairOrder.CreatedBy,
                    'Renamed status Awaiting Estimate Approval to Estimate Sent.',
                    repairOrder.UpdatedAt
                FROM RepairOrders AS repairOrder
                WHERE repairOrder.Status = 3
                  AND NOT EXISTS (
                      SELECT 1
                      FROM RepairOrderStatusHistory AS history
                      WHERE history.RepairOrderId = repairOrder.Id
                        AND history.FromStatus = 3
                        AND history.ToStatus = 3
                        AND history.Remarks = 'Renamed status Awaiting Estimate Approval to Estimate Sent.'
                  );");

            migrationBuilder.CreateIndex(
                name: "IX_Estimates_RepairOrderId_VersionNo",
                table: "Estimates",
                columns: new[] { "RepairOrderId", "VersionNo" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                DELETE FROM RepairOrderStatusHistory
                WHERE FromStatus = 3
                  AND ToStatus = 3
                  AND Remarks = 'Renamed status Awaiting Estimate Approval to Estimate Sent.';");

            migrationBuilder.DropIndex(
                name: "IX_Estimates_RepairOrderId_VersionNo",
                table: "Estimates");

            migrationBuilder.DropColumn(
                name: "DiscountReason",
                table: "Estimates");

            migrationBuilder.DropColumn(
                name: "FollowUpDate",
                table: "EstimateApprovals");

            migrationBuilder.CreateIndex(
                name: "IX_Estimates_RepairOrderId",
                table: "Estimates",
                column: "RepairOrderId");
        }
    }
}
