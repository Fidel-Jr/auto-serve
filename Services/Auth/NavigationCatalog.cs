namespace AutoServe.Services.Auth;

public sealed record NavItem(
    string Label,
    string Href,
    string RequiredPermission,
    string Section,
    string Description);

public sealed record NavSection(
    string Title,
    IReadOnlyList<NavItem> Items);

public static class NavigationCatalog
{
    public static readonly NavItem[] Items =
    {
        new("Check-in", "/check-in", Permissions.CheckInView,
            "Operations", "Find the customer and vehicle for a new repair order."),
        new("Customers", "/customers", Permissions.CustomersView,
            "Operations", "Customer records and vehicle check-in."),
        new("Company Accounts", "/company-accounts", Permissions.CompanyAccountsView,
            "Operations", "Customers with active on-account billing and balances."),
        new("Vehicles", "/vehicles", Permissions.VehiclesView,
            "Operations", "Customer vehicles and service history."),
        new("Technicians", "/technicians", Permissions.TechnicianProfilesView,
            "Operations", "Technician profiles and assignment availability."),
        new("Service catalog", "/services", Permissions.ServicesView,
            "Operations", "Services, labor rates, and categories."),
        new("Repair Orders", "/repair-orders", Permissions.RepairOrdersView,
            "Operations", "Repair orders, assignments, and progress."),
        new("Estimates", "/estimates", Permissions.EstimatesView,
            "Operations", "Diagnostics, estimates, and approvals."),
        new("Dashboard", "/inventory", Permissions.PartsView,
            "Inventory", "Stock health, parts to issue, and low-stock parts."),
        new("Parts to issue", "/parts-to-issue", Permissions.PartsIssue,
            "Inventory", "Approved parts waiting to be handed to a technician."),
        new("Parts catalog", "/parts", Permissions.PartsView,
            "Inventory", "Parts, stock levels, and categories."),
        new("Stock movements", "/stock-movements", Permissions.PartsView,
            "Inventory", "Stock-in, returns, damages, adjustments, and pending approvals."),
        new("Part categories", "/part-categories", Permissions.PartCategoriesView,
            "Inventory", "Category records used to group the parts catalog."),
        new("Suppliers", "/suppliers", Permissions.SuppliersView,
            "Inventory", "Supplier records for parts and purchases."),
        new("Purchase orders", "/purchase-orders", Permissions.PartsPurchaseOrdersView,
            "Inventory", "Purchase requests, approvals, ordering, and receiving."),
        new("Low stock", "/low-stock", Permissions.PartsView,
            "Inventory", "Parts at or below their reorder level."),
        new("Invoices", "/invoices", Permissions.BillingView,
            "Billing", "Invoices created from completed repair orders."),
        new("POS Sales", "/pos/sale", Permissions.PosSale,
            "Operations", "Ring up over-the-counter parts sales."),
        new("POS Transactions", "/pos/transactions", Permissions.PosView,
            "Operations", "Point-of-sale transactions and receipts."),
        new("Approvals", "/approvals", Permissions.ApprovalsView,
            "Administration", "Branch requests waiting for a Branch Manager decision."),
        new("Oversight", "/oversight", Permissions.OversightView,
            "Administration", "Read-only exceptions across every branch, including self-approved requests."),
        new("Sales report", "/reports/sales", Permissions.ReportsView,
            "Operations", "Sales and receivables report for your branch."),
        new("Users", "/admin/users", Permissions.UsersView,
            "Administration", "Create and manage user accounts."),
        new("Roles", "/admin/roles", Permissions.RolesView,
            "Administration", "Roles and permission assignments.")
    };

    public static readonly NavSection[] AdminSections =
    {
        new("Overview", new NavItem[]
        {
            new("Dashboard", "/", Permissions.DashboardView,
                "Overview", "Company-wide activity with a card for each branch."),
            new("Oversight", "/oversight", Permissions.OversightView,
                "Overview", "Read-only exceptions across every branch, including self-approved requests."),
            new("Sales report", "/reports/sales", Permissions.ReportsView,
                "Overview", "Company-wide sales by branch."),
            new("Analytics", "/analytics", Permissions.ReportsView,
                "Overview", "Revenue trends, pipeline, and top services/parts.")
        }),
        new("Branch activity", new NavItem[]
        {
            new("Repair orders", "/repair-orders", Permissions.RepairOrdersView,
                "Branch activity", "Repair orders across every branch."),
            new("Estimates", "/estimates", Permissions.EstimatesView,
                "Branch activity", "Diagnostics and estimates across every branch."),
            new("Invoices", "/invoices", Permissions.BillingView,
                "Branch activity", "Invoices created from completed repair orders."),
            new("POS transactions", "/pos/transactions", Permissions.PosView,
                "Branch activity", "Point-of-sale transactions and receipts."),
            new("Company accounts", "/company-accounts", Permissions.CompanyAccountsView,
                "Branch activity", "Customer on-account balances and statements."),
            new("Check-in", "/check-in", Permissions.CheckInView,
                "Operations", "Find the customer and vehicle for a new repair order."),
            new("Customers", "/customers", Permissions.CustomersView,
                "Branch activity", "Customer records shared across branches."),
            new("Vehicles", "/vehicles", Permissions.VehiclesView,
                "Branch activity", "Customer vehicles and service history.")
        }),
        new("Stock", new NavItem[]
        {
            new("Stock movements", "/stock-movements", Permissions.PartsView,
                "Stock", "Stock by branch, movements, and pending approvals."),
            new("Low stock", "/low-stock", Permissions.PartsView,
                "Stock", "Parts at or below their reorder level."),
            new("Purchase orders", "/purchase-orders", Permissions.PartsPurchaseOrdersView,
                "Stock", "Purchase requests, approvals, ordering, and receiving.")
        }),
        new("Setup", new NavItem[]
        {
            new("Branches", "/branches", Permissions.BranchesView,
                "Setup", "Branches and each branch's stock adjustment threshold."),
            new("Users and roles", "/admin/users", Permissions.UsersView,
                "Setup", "Branch Managers, user accounts, and role permissions."),
            new("Services", "/services", Permissions.ServicesView,
                "Setup", "Service catalog and labor rates."),
            new("Parts", "/parts", Permissions.PartsView,
                "Setup", "Parts catalog and prices."),
            new("Suppliers", "/suppliers", Permissions.SuppliersView,
                "Setup", "Supplier records for parts and purchases.")
        }),
        new("System", new NavItem[]
        {
            new("Audit log", "/audit-log", Permissions.AuditLogView,
                "System", "System activity and approval history."),
            new("Sync & backup", "/sync", Permissions.AuditLogView,
                "System", "Database synchronization and downloadable backups.")
        })
    };

    public static readonly NavSection[] BranchManagerSections =
    {
        new("Overview", new NavItem[]
        {
            new("Dashboard", "/", Permissions.DashboardView,
                "Overview", "Branch activity, pending approvals, and daily totals."),
            new("Approvals", "/approvals", Permissions.ApprovalsView,
                "Overview", "Branch requests waiting for a Branch Manager decision."),
            new("Sales report", "/reports/sales", Permissions.ReportsView,
                "Overview", "Sales and receivables report for your branch."),
            new("Analytics", "/analytics", Permissions.ReportsView,
                "Overview", "Revenue trends, pipeline, and top services/parts.")
        }),
        new("Operations", new NavItem[]
        {
            new("Repair orders", "/repair-orders", Permissions.RepairOrdersView,
                "Operations", "Repair orders, assignments, and progress."),
            new("Estimates", "/estimates", Permissions.EstimatesView,
                "Operations", "Diagnostics, estimates, and approvals."),
            new("Check-in", "/check-in", Permissions.CheckInView,
                "Operations", "Find the customer and vehicle for a new repair order."),
            new("Customers", "/customers", Permissions.CustomersView,
                "Operations", "Customer records and vehicle check-in."),
            new("Vehicles", "/vehicles", Permissions.VehiclesView,
                "Operations", "Customer vehicles and service history."),
            new("Technicians", "/technicians", Permissions.TechnicianProfilesView,
                "Operations", "Technician profiles and assignment availability."),
            new("Service catalog", "/services", Permissions.ServicesView,
                "Operations", "Services, labor rates, and categories.")
        }),
        new("Billing & POS", new NavItem[]
        {
            new("Invoices", "/invoices", Permissions.BillingView,
                "Billing & POS", "Invoices created from completed repair orders."),
            new("Company accounts", "/company-accounts", Permissions.CompanyAccountsView,
                "Billing & POS", "Customers with active on-account billing and balances."),
            new("POS sales", "/pos/sale", Permissions.PosSale,
                "Billing & POS", "Ring up over-the-counter parts sales."),
            new("POS transactions", "/pos/transactions", Permissions.PosView,
                "Billing & POS", "Point-of-sale transactions and receipts.")
        }),
        new("Inventory", new NavItem[]
        {
            new("Inventory", "/inventory", Permissions.PartsView,
                "Inventory", "Stock health, parts to issue, and low-stock parts."),
            new("Parts to issue", "/parts-to-issue", Permissions.PartsIssue,
                "Inventory", "Approved parts waiting to be handed to a technician."),
            new("Parts catalog", "/parts", Permissions.PartsView,
                "Inventory", "Parts, stock levels, and categories."),
            new("Stock movements", "/stock-movements", Permissions.PartsView,
                "Inventory", "Stock-in, returns, damages, adjustments, and pending approvals."),
            new("Purchase orders", "/purchase-orders", Permissions.PartsPurchaseOrdersView,
                "Inventory", "Purchase requests, approvals, ordering, and receiving."),
            new("Low stock", "/low-stock", Permissions.PartsView,
                "Inventory", "Parts at or below their reorder level.")
        }),
        new("Branch setup", new NavItem[]
        {
            new("Users", "/admin/users", Permissions.UsersView,
                "Branch setup", "Create and manage branch user accounts.")
        })
    };

    public static readonly NavSection[] InventoryStaffSections =
    {
        new("Overview", new NavItem[]
        {
            new("Dashboard", "/inventory", Permissions.PartsView,
                "Overview", "Stock health, parts to issue, and low-stock parts."),
            new("Low stock", "/low-stock", Permissions.PartsView,
                "Overview", "Parts at or below their reorder level.")
        }),
        new("Stock & issuing", new NavItem[]
        {
            new("Parts to issue", "/parts-to-issue", Permissions.PartsIssue,
                "Stock & issuing", "Approved parts waiting to be handed to a technician."),
            new("Stock movements", "/stock-movements", Permissions.PartsView,
                "Stock & issuing", "Stock-in, returns, damages, adjustments, and pending approvals."),
            new("Purchase orders", "/purchase-orders", Permissions.PartsPurchaseOrdersView,
                "Stock & issuing", "Purchase requests, approvals, ordering, and receiving.")
        }),
        new("Catalog", new NavItem[]
        {
            new("Parts catalog", "/parts", Permissions.PartsView,
                "Catalog", "Parts, stock levels, and categories."),
            new("Part categories", "/part-categories", Permissions.PartCategoriesView,
                "Catalog", "Category records used to group the parts catalog."),
            new("Suppliers", "/suppliers", Permissions.SuppliersView,
                "Catalog", "Supplier records for parts and purchases.")
        })
    };
}
