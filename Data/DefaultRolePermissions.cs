namespace AutoServe.Services.Auth;

public static class DefaultRolePermissions
{
    public static readonly IReadOnlyDictionary<string, string[]> ByRole =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [RoleNames.Administrator] = new[]
            {
                Permissions.DashboardView,
                Permissions.CustomersView, Permissions.CustomersEdit,
                Permissions.VehiclesView, Permissions.VehiclesEdit,
                Permissions.TechnicianProfilesView, Permissions.TechnicianProfilesCreate, Permissions.TechnicianProfilesEdit,
                Permissions.ServicesView, Permissions.ServicesCreate, Permissions.ServicesEdit,
                Permissions.PartCategoriesView, Permissions.PartCategoriesCreate, Permissions.PartCategoriesEdit,
                Permissions.SuppliersView, Permissions.SuppliersCreate, Permissions.SuppliersEdit,
                Permissions.PartsView, Permissions.PartsCreate, Permissions.PartsEdit,
                Permissions.PartsPurchaseOrdersView,
                Permissions.RepairOrdersView, Permissions.RepairOrdersViewCosts,
                Permissions.EstimatesView, Permissions.EstimatesViewCosts,
                Permissions.BillingView,
                Permissions.ApprovalsView, Permissions.ApprovalsApproveVoid, Permissions.ApprovalsApproveRefund,
                Permissions.ApprovalsApproveStockAdjustment, Permissions.ApprovalsApprovePurchaseOrder,
                Permissions.BranchesView, Permissions.BranchesCreate, Permissions.BranchesEdit, Permissions.BranchesViewAll,
                Permissions.UsersView, Permissions.UsersCreate, Permissions.UsersEdit,
                Permissions.UsersDeactivate, Permissions.UsersResetPassword,
                Permissions.RolesView, Permissions.RolesCreate, Permissions.RolesEdit,
                Permissions.ReportsView, Permissions.ReportsExport,
                Permissions.AuditLogView
            },

            [RoleNames.BranchManager] = new[]
            {
                Permissions.DashboardView,
                Permissions.CustomersView, Permissions.CustomersCreate, Permissions.CustomersEdit,
                Permissions.VehiclesView, Permissions.VehiclesCreate, Permissions.VehiclesEdit,
                Permissions.TechnicianProfilesView, Permissions.TechnicianProfilesCreate, Permissions.TechnicianProfilesEdit,
                Permissions.ServicesView, Permissions.ServicesCreate, Permissions.ServicesEdit,
                Permissions.PartsView, Permissions.PartsCreate, Permissions.PartsEdit,
                Permissions.PartsIssue, Permissions.PartsReceiveStock, Permissions.PartsAdjustStock,
                Permissions.PartsRequestStockAdjustment, Permissions.PartsRequestPurchaseOrder,
                Permissions.PartsPurchaseOrdersView, Permissions.PartsMarkPurchaseOrderOrdered,
                Permissions.RepairOrdersView, Permissions.RepairOrdersCreate, Permissions.RepairOrdersAssign,
                Permissions.RepairOrdersComplete, Permissions.RepairOrdersRecordWork, Permissions.RepairOrdersViewCosts,
                Permissions.EstimatesView, Permissions.EstimatesDraft, Permissions.EstimatesPrice,
                Permissions.EstimatesSend, Permissions.EstimatesApprove, Permissions.EstimatesViewCosts,
                Permissions.BillingView, Permissions.BillingInvoice, Permissions.BillingPayment,
                Permissions.BillingDiscount, Permissions.BillingRequestVoid, Permissions.BillingRequestRefund,
                Permissions.ApprovalsApproveDiscount,
                Permissions.BranchesView,
                Permissions.UsersView, Permissions.UsersCreate, Permissions.UsersEdit,
                Permissions.UsersDeactivate, Permissions.UsersResetPassword
            },

            [RoleNames.ServiceAdvisor] = new[]
            {
                Permissions.DashboardView,
                Permissions.CheckInView, Permissions.CheckInCreate,
                Permissions.CustomersView, Permissions.CustomersCreate, Permissions.CustomersEdit,
                Permissions.VehiclesView, Permissions.VehiclesCreate, Permissions.VehiclesEdit,
                Permissions.RepairOrdersView, Permissions.RepairOrdersCreate, Permissions.RepairOrdersAssign,
                Permissions.RepairOrdersComplete, Permissions.RepairOrdersRecordWork, Permissions.RepairOrdersViewCosts,
                Permissions.EstimatesView, Permissions.EstimatesDraft, Permissions.EstimatesPrice,
                Permissions.EstimatesSend, Permissions.EstimatesApprove, Permissions.EstimatesViewCosts
            },

            [RoleNames.InventoryStaff] = new[]
            {
                Permissions.DashboardView,
                Permissions.SuppliersView, Permissions.SuppliersCreate, Permissions.SuppliersEdit,
                Permissions.PartsView, Permissions.PartsIssue, Permissions.PartsReceiveStock,
                Permissions.PartsAdjustStock, Permissions.PartsRequestStockAdjustment,
                Permissions.PartsRequestPurchaseOrder, Permissions.PartsPurchaseOrdersView,
                Permissions.PartsMarkPurchaseOrderOrdered
            },

            [RoleNames.Cashier] = new[]
            {
                Permissions.DashboardView,
                Permissions.RepairOrdersView,
                Permissions.BillingView, Permissions.BillingInvoice, Permissions.BillingPayment,
                Permissions.BillingDiscount, Permissions.BillingRequestVoid, Permissions.BillingRequestRefund
            }
        };

    public static readonly IReadOnlyDictionary<string, string[]> RequiresOwnerApproval =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [RoleNames.InventoryStaff] = new[]
            {
                Permissions.PartsAdjustStock,
                Permissions.PartsRequestStockAdjustment,
                Permissions.PartsRequestPurchaseOrder
            },
            [RoleNames.Cashier] = new[]
            {
                Permissions.BillingDiscount,
                Permissions.BillingRequestVoid,
                Permissions.BillingRequestRefund
            }
        };
}
