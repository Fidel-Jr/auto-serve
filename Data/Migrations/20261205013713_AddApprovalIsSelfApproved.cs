using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoServe.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddApprovalIsSelfApproved : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsSelfApproved",
                table: "ApprovalRequests",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsSelfApproved",
                table: "ApprovalRequests");
        }
    }
}
