namespace AutoServe.Services.Auth;

public static class DefaultRolePermissions
{
    public static readonly IReadOnlyDictionary<string, string[]> ByRole =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            [RoleNames.Administrator] = new[]
            {
                Permissions.DashboardView,
                Permissions.CustomersView,
                Permissions.CompanyAccountsView,
                Permissions.VehiclesView,
                Permissions.TechnicianProfilesView,
                Permissions.ServicesView, Permissions.ServicesCreate, Permissions.ServicesEdit,
                Permissions.PartCategoriesView, Permissions.PartCategoriesCreate, Permissions.PartCategoriesEdit,
                Permissions.SuppliersView, Permissions.SuppliersCreate, Permissions.SuppliersEdit,
                Permissions.PartsView, Permissions.PartsCreate, Permissions.PartsEdit,
                Permissions.PartsPurchaseOrdersView,
                Permissions.RepairOrdersView, Permissions.RepairOrdersViewCosts,
                Permissions.EstimatesView, Permissions.EstimatesViewCosts,
                Permissions.BillingView,
                Permissions.PosView,
                Permissions.OversightView,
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
                Permissions.CashDeskView,
                Permissions.CustomersView, Permissions.CustomersCreate, Permissions.CustomersEdit,
                Permissions.CustomersEnableAccount,
                Permissions.CompanyAccountsView, Permissions.CompanyAccountsManage,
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
                Permissions.PosView, Permissions.PosSale,
                Permissions.ApprovalsView,
                Permissions.ApprovalsApproveDiscount, Permissions.ApprovalsApproveVoid, Permissions.ApprovalsApproveRefund,
                Permissions.ApprovalsApproveStockAdjustment, Permissions.ApprovalsApprovePurchaseOrder,
                Permissions.BranchesView,
                Permissions.UsersView, Permissions.UsersCreate, Permissions.UsersEdit,
                Permissions.UsersDeactivate, Permissions.UsersResetPassword,
                Permissions.ReportsView, Permissions.ReportsExport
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
                Permissions.EstimatesSend, Permissions.EstimatesApprove, Permissions.EstimatesViewCosts,
                Permissions.BillingView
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
                Permissions.CashDeskView,
                Permissions.CompanyAccountsView,
                Permissions.RepairOrdersView,
                Permissions.BillingView, Permissions.BillingInvoice, Permissions.BillingPayment,
                Permissions.BillingDiscount, Permissions.BillingRequestVoid, Permissions.BillingRequestRefund,
                Permissions.PosSale, Permissions.PosView
            }
        };

        /// <summary>
        /// Permissions the Administrator role used to hold before the oversight-only
        /// refactor. The initializer soft-deletes these links so existing databases
        /// also stop letting Owner/Admin approve or perform daily transactions.
        /// </summary>
        public static readonly string[] RemovedFromAdministrator =
        {
            Permissions.ApprovalsView,
            Permissions.ApprovalsApproveVoid,
            Permissions.ApprovalsApproveRefund,
            Permissions.ApprovalsApproveDiscount,
            Permissions.ApprovalsApproveStockAdjustment,
            Permissions.ApprovalsApprovePurchaseOrder,
            Permissions.CustomersEdit,
            Permissions.CustomersEnableAccount,
            Permissions.VehiclesEdit,
            Permissions.TechnicianProfilesCreate,
            Permissions.TechnicianProfilesEdit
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
