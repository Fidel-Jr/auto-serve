using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AutoServe.Migrations
{
    /// <inheritdoc />
    public partial class SeedTask10Permissions : Migration
    {
        private static readonly (string Code, string Action)[] TaskPermissions =
        {
            ("Parts.Issue", "Issue"),
            ("Parts.View", "View"),
            ("Parts.ReceiveStock", "ReceiveStock"),
            ("Parts.AdjustStock", "AdjustStock"),
            ("Parts.RequestStockAdjustment", "RequestStockAdjustment"),
            ("Parts.RequestPurchaseOrder", "RequestPurchaseOrder"),
            ("Parts.PurchaseOrdersView", "PurchaseOrdersView"),
            ("Parts.MarkPurchaseOrderOrdered", "MarkPurchaseOrderOrdered"),
            ("Approvals.View", "View"),
            ("Approvals.ApproveStockAdjustment", "ApproveStockAdjustment"),
            ("Approvals.ApprovePurchaseOrder", "ApprovePurchaseOrder"),
            ("Approvals.ApproveDiscount", "ApproveDiscount"),
            ("Approvals.ApproveVoid", "ApproveVoid"),
            ("Approvals.ApproveRefund", "ApproveRefund"),
            ("RepairOrders.RecordWork", "RecordWork"),
            ("RepairOrders.Complete", "Complete")
        };

        private static readonly (string RoleName, string Description)[] TaskRoles =
        {
            ("Administrator", "Setup, approval, and review access across branches."),
            ("Branch Manager", "Runs a branch, including inventory and repair order operations."),
            ("Service Advisor", "Front desk, repair order creation, estimates, and customer contact."),
            ("Inventory Staff", "Manages parts, stock movements, suppliers, and purchase requests."),
            ("Cashier", "Generates invoices, records payments, and handles POS transactions.")
        };

        private static readonly (string Code, string RoleName)[] TaskRolePermissions =
        {
            ("Parts.Issue", "Inventory Staff"),
            ("Parts.Issue", "Branch Manager"),
            ("Parts.View", "Inventory Staff"),
            ("Parts.View", "Branch Manager"),
            ("Parts.View", "Administrator"),
            ("Parts.ReceiveStock", "Inventory Staff"),
            ("Parts.ReceiveStock", "Branch Manager"),
            ("Parts.AdjustStock", "Inventory Staff"),
            ("Parts.AdjustStock", "Branch Manager"),
            ("Parts.RequestStockAdjustment", "Inventory Staff"),
            ("Parts.RequestStockAdjustment", "Branch Manager"),
            ("Approvals.ApproveStockAdjustment", "Administrator"),
            ("Parts.RequestPurchaseOrder", "Inventory Staff"),
            ("Parts.RequestPurchaseOrder", "Branch Manager"),
            ("Parts.PurchaseOrdersView", "Inventory Staff"),
            ("Parts.PurchaseOrdersView", "Branch Manager"),
            ("Parts.PurchaseOrdersView", "Administrator"),
            ("Approvals.View", "Administrator"),
            ("Approvals.ApprovePurchaseOrder", "Administrator"),
            ("Approvals.ApproveDiscount", "Administrator"),
            ("Approvals.ApproveDiscount", "Branch Manager"),
            ("Approvals.ApproveVoid", "Administrator"),
            ("Approvals.ApproveRefund", "Administrator"),
            ("Parts.MarkPurchaseOrderOrdered", "Inventory Staff"),
            ("Parts.MarkPurchaseOrderOrdered", "Branch Manager"),
            ("RepairOrders.RecordWork", "Service Advisor"),
            ("RepairOrders.RecordWork", "Branch Manager"),
            ("RepairOrders.Complete", "Service Advisor"),
            ("RepairOrders.Complete", "Branch Manager")
        };

        private static readonly (string Code, string RoleName)[] RevokedTaskRolePermissions =
        {
            ("Approvals.View", "Branch Manager"),
            ("Approvals.ApproveStockAdjustment", "Branch Manager"),
            ("Approvals.ApprovePurchaseOrder", "Branch Manager"),
            ("Approvals.ApproveVoid", "Branch Manager"),
            ("Approvals.ApproveRefund", "Branch Manager")
        };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var (name, description) in TaskRoles)
            {
                migrationBuilder.Sql(
                    $"UPDATE Roles SET IsDeleted = 0, UpdatedAt = CURRENT_TIMESTAMP " +
                    $"WHERE Name = '{Escape(name)}' AND IsDeleted = 1;");

                migrationBuilder.Sql(
                    "INSERT INTO Roles (Name, Description, IsSystem, CreatedAt, UpdatedAt, IsDeleted) " +
                    "SELECT " +
                    $"'{Escape(name)}', '{Escape(description)}', 1, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP, 0 " +
                    "WHERE NOT EXISTS (SELECT 1 FROM Roles " +
                    $"WHERE Name = '{Escape(name)}');");
            }

            foreach (var (code, action) in TaskPermissions)
            {
                migrationBuilder.Sql(
                    $"UPDATE Permissions SET IsDeleted = 0, UpdatedAt = CURRENT_TIMESTAMP " +
                    $"WHERE Code = '{Escape(code)}' AND IsDeleted = 1;");

                migrationBuilder.Sql(
                    "INSERT INTO Permissions (Code, Action, Description, CreatedAt, UpdatedAt, IsDeleted) " +
                    "SELECT " +
                    $"'{Escape(code)}', '{Escape(action)}', '{Escape(code)}', " +
                    "CURRENT_TIMESTAMP, CURRENT_TIMESTAMP, 0 " +
                    "WHERE NOT EXISTS (SELECT 1 FROM Permissions " +
                    $"WHERE Code = '{Escape(code)}');");
            }

            foreach (var (code, roleName) in RevokedTaskRolePermissions)
            {
                migrationBuilder.Sql(
                    "DELETE FROM RolePermissions " +
                    "WHERE RoleId IN (SELECT Id FROM Roles " +
                    $"WHERE Name = '{Escape(roleName)}') " +
                    "AND PermissionId IN (SELECT Id FROM Permissions " +
                    $"WHERE Code = '{Escape(code)}');");
            }

            foreach (var (code, roleName) in TaskRolePermissions)
            {
                migrationBuilder.Sql(
                    "UPDATE RolePermissions SET IsDeleted = 0, UpdatedAt = CURRENT_TIMESTAMP " +
                    "WHERE IsDeleted = 1 " +
                    "AND RoleId IN (SELECT Id FROM Roles " +
                    $"WHERE Name = '{Escape(roleName)}') " +
                    "AND PermissionId IN (SELECT Id FROM Permissions " +
                    $"WHERE Code = '{Escape(code)}');");

                migrationBuilder.Sql(
                    "INSERT INTO RolePermissions " +
                    "(RoleId, PermissionId, RequiresOwnerApproval, CreatedAt, UpdatedAt, IsDeleted) " +
                    "SELECT r.Id, p.Id, 0, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP, 0 " +
                    "FROM Roles r CROSS JOIN Permissions p " +
                    $"WHERE r.Name = '{Escape(roleName)}' " +
                    $"AND p.Code = '{Escape(code)}' " +
                    "AND NOT EXISTS (SELECT 1 FROM RolePermissions rp " +
                    "WHERE rp.RoleId = r.Id AND rp.PermissionId = p.Id);");
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "DELETE FROM RolePermissions WHERE PermissionId IN " +
                "(SELECT Id FROM Permissions WHERE Code = 'Parts.MarkPurchaseOrderOrdered');");

            migrationBuilder.Sql(
                "DELETE FROM Permissions WHERE Code = 'Parts.MarkPurchaseOrderOrdered';");
        }

        private static string Escape(string value) => value.Replace("'", "''");
    }
}
