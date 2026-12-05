namespace AutoServe.Services.Auth;

public static class PermissionClaims
{
    public const string Type = "permission";
}

public static class Permissions
{
    // Check-in
    public const string CheckInView = "CheckIn.View";
    public const string CheckInCreate = "CheckIn.Create";

    // Customers
    public const string CustomersView = "Customers.View";
    public const string CustomersCreate = "Customers.Create";
    public const string CustomersEdit = "Customers.Edit";
    public const string CustomersEnableAccount = "Customers.EnableAccount";

    // Company accounts (on-account billing)
    public const string CompanyAccountsView = "CompanyAccounts.View";
    public const string CompanyAccountsManage = "CompanyAccounts.Manage";

    // Vehicles
    public const string VehiclesView = "Vehicles.View";
    public const string VehiclesCreate = "Vehicles.Create";
    public const string VehiclesEdit = "Vehicles.Edit";

    // Technician profiles (records, not login accounts)
    public const string TechnicianProfilesView = "TechnicianProfiles.View";
    public const string TechnicianProfilesCreate = "TechnicianProfiles.Create";
    public const string TechnicianProfilesEdit = "TechnicianProfiles.Edit";

    // Service catalog
    public const string ServicesView = "Services.View";
    public const string ServicesCreate = "Services.Create";
    public const string ServicesEdit = "Services.Edit";

    // Part categories
    public const string PartCategoriesView = "PartCategories.View";
    public const string PartCategoriesCreate = "PartCategories.Create";
    public const string PartCategoriesEdit = "PartCategories.Edit";

    // Suppliers
    public const string SuppliersView = "Suppliers.View";
    public const string SuppliersCreate = "Suppliers.Create";
    public const string SuppliersEdit = "Suppliers.Edit";

    // Parts catalog and stock
    public const string PartsView = "Parts.View";
    public const string PartsCreate = "Parts.Create";
    public const string PartsEdit = "Parts.Edit";
    public const string PartsIssue = "Parts.Issue";
    public const string PartsReceiveStock = "Parts.ReceiveStock";
    public const string PartsAdjustStock = "Parts.AdjustStock";
    public const string PartsRequestStockAdjustment = "Parts.RequestStockAdjustment";
    public const string PartsRequestPurchaseOrder = "Parts.RequestPurchaseOrder";
    public const string PartsPurchaseOrdersView = "Parts.PurchaseOrdersView";
    public const string PartsMarkPurchaseOrderOrdered = "Parts.MarkPurchaseOrderOrdered";

    // Repair orders
    public const string RepairOrdersView = "RepairOrders.View";
    public const string RepairOrdersCreate = "RepairOrders.Create";
    public const string RepairOrdersAssign = "RepairOrders.Assign";
    public const string RepairOrdersComplete = "RepairOrders.Complete";
    public const string RepairOrdersRecordWork = "RepairOrders.RecordWork";
    public const string RepairOrdersViewCosts = "RepairOrders.ViewCosts";

    // Estimates
    public const string EstimatesView = "Estimates.View";
    public const string EstimatesDraft = "Estimates.Draft";
    public const string EstimatesPrice = "Estimates.Price";
    public const string EstimatesSend = "Estimates.Send";
    public const string EstimatesApprove = "Estimates.Approve";
    public const string EstimatesViewCosts = "Estimates.ViewCosts";

    // Billing
    public const string BillingView = "Billing.View";
    public const string BillingInvoice = "Billing.Invoice";
    public const string BillingPayment = "Billing.Payment";
    public const string BillingDiscount = "Billing.Discount";
    public const string BillingRequestVoid = "Billing.RequestVoid";
    public const string BillingRequestRefund = "Billing.RequestRefund";

    // Approvals
    public const string ApprovalsView = "Approvals.View";
    public const string ApprovalsApproveVoid = "Approvals.ApproveVoid";
    public const string ApprovalsApproveRefund = "Approvals.ApproveRefund";
    public const string ApprovalsApproveDiscount = "Approvals.ApproveDiscount";
    public const string ApprovalsApproveStockAdjustment = "Approvals.ApproveStockAdjustment";
    public const string ApprovalsApprovePurchaseOrder = "Approvals.ApprovePurchaseOrder";

    // Point of sale
    public const string PosSale = "POS.Sale";
    public const string PosView = "POS.View";

    // Branches
    public const string BranchesView = "Branches.View";
    public const string BranchesCreate = "Branches.Create";
    public const string BranchesEdit = "Branches.Edit";
    public const string BranchesViewAll = "Branches.ViewAll";

    // User accounts
    public const string UsersView = "Users.View";
    public const string UsersCreate = "Users.Create";
    public const string UsersEdit = "Users.Edit";
    public const string UsersDeactivate = "Users.Deactivate";
    public const string UsersResetPassword = "Users.ResetPassword";

    // Roles
    public const string RolesView = "Roles.View";
    public const string RolesCreate = "Roles.Create";
    public const string RolesEdit = "Roles.Edit";

    // Owner/Admin oversight (read-only exception review across branches)
    public const string OversightView = "Oversight.View";

    // Reports, audit log, dashboard
    public const string ReportsView = "Reports.View";
    public const string ReportsExport = "Reports.Export";
    public const string AuditLogView = "AuditLog.View";
    public const string DashboardView = "Dashboard.View";
    public const string CashDeskView = "CashDesk.View";

    public static readonly IReadOnlyList<string> All = new[]
    {
        CheckInView, CheckInCreate,
        CustomersView, CustomersCreate, CustomersEdit, CustomersEnableAccount,
        CompanyAccountsView, CompanyAccountsManage,
        VehiclesView, VehiclesCreate, VehiclesEdit,
        TechnicianProfilesView, TechnicianProfilesCreate, TechnicianProfilesEdit,
        ServicesView, ServicesCreate, ServicesEdit,
        PartCategoriesView, PartCategoriesCreate, PartCategoriesEdit,
        SuppliersView, SuppliersCreate, SuppliersEdit,
        PartsView, PartsCreate, PartsEdit, PartsIssue, PartsReceiveStock,
        PartsAdjustStock, PartsRequestStockAdjustment, PartsRequestPurchaseOrder,
        PartsPurchaseOrdersView, PartsMarkPurchaseOrderOrdered,
        RepairOrdersView, RepairOrdersCreate, RepairOrdersAssign,
        RepairOrdersComplete, RepairOrdersRecordWork, RepairOrdersViewCosts,
        EstimatesView, EstimatesDraft, EstimatesPrice, EstimatesSend,
        EstimatesApprove, EstimatesViewCosts,
        BillingView, BillingInvoice, BillingPayment, BillingDiscount,
        BillingRequestVoid, BillingRequestRefund,
        ApprovalsView, ApprovalsApproveVoid, ApprovalsApproveRefund,
        ApprovalsApproveDiscount, ApprovalsApproveStockAdjustment,
        ApprovalsApprovePurchaseOrder,
        PosSale, PosView,
        BranchesView, BranchesCreate, BranchesEdit, BranchesViewAll,
        UsersView, UsersCreate, UsersEdit, UsersDeactivate, UsersResetPassword,
        RolesView, RolesCreate, RolesEdit,
        OversightView,
        ReportsView, ReportsExport, AuditLogView, DashboardView, CashDeskView
    };

    private static readonly HashSet<string> Known =
        new(All, StringComparer.Ordinal);

    public static bool IsKnown(string code) => Known.Contains(code);
}
