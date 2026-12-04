namespace AutoServe.Services.Auth;

public sealed record NavItem(
    string Label,
    string Href,
    string RequiredPermission,
    string Section,
    string Description);

public static class NavigationCatalog
{
    public static readonly NavItem[] Items =
    {
        new("Check-in", "/check-in", Permissions.CheckInView,
            "Operations", "Find the customer and vehicle for a new repair order."),
        new("Customers", "/customers", Permissions.CustomersView,
            "Operations", "Customer records and vehicle check-in."),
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
        new("Billing", "/billing", Permissions.BillingView,
            "Billing", "Invoices, payments, and point of sale."),
        new("Approvals", "/approvals", Permissions.ApprovalsView,
            "Administration", "Pending purchase orders and stock adjustments waiting for a decision."),
        new("Users", "/admin/users", Permissions.UsersView,
            "Administration", "Create and manage user accounts."),
        new("Roles", "/admin/roles", Permissions.RolesView,
            "Administration", "Roles and permission assignments.")
    };
}
