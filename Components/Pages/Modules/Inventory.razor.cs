using AutoServe.Services.Parts;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class Inventory
{
    private LowStockContext? context;
    private LowStockDashboard? dashboard;
    private PartsIssueQueueContext? issueQueue;
    private IReadOnlyList<PartsIssueQueueRow> issueRows = Array.Empty<PartsIssueQueueRow>();
    private PurchaseOrderStats? poStats;
    private IReadOnlyList<PurchaseOrderListRow> recentPos = Array.Empty<PurchaseOrderListRow>();
    private IReadOnlyList<StockMovementRow> recentMovements = Array.Empty<StockMovementRow>();
    private int pendingAdjustmentsCount;
    private bool canIssueParts;
    private bool canViewPurchaseOrders;
    private bool isLoading = true;
    private string? errorMessage;

    private string BranchLabel => context is null
        ? "Inventory"
        : context.CanSelectBranch
            ? "All branches"
            : $"{context.BranchName} ({context.BranchCode})";

    protected override async Task OnParametersSetAsync()
    {
        isLoading = true;
        errorMessage = null;
        canIssueParts = CurrentUser.HasPermission(Permissions.PartsIssue);
        canViewPurchaseOrders = CurrentUser.HasPermission(Permissions.PartsPurchaseOrdersView);

        try
        {
            context = await Controller.GetLowStockContextAsync();
            dashboard = await Controller.GetLowStockDashboardAsync();

            if (canIssueParts)
            {
                issueQueue = await Controller.GetIssueQueueAsync(new PartsIssueQueueFilter());
                issueRows = issueQueue.Items.Take(5).ToList();
            }

            if (canViewPurchaseOrders)
            {
                poStats = await Controller.GetPurchaseOrderStatsAsync(null);
                var poPage = await Controller.GetPurchaseOrderPageAsync(
                    new PurchaseOrderListFilter(null, null, null, 1, 5));
                recentPos = poPage.Items;
            }

            var movementsPage = await Controller.GetStockMovementsAsync(
                new StockMovementFilter(null, null, null, null, null, 1, 5));
            recentMovements = movementsPage.Items;

            var pendingPage = await Controller.GetPendingAdjustmentsAsync(
                new PendingStockAdjustmentFilter(null, null, 1, 1));
            pendingAdjustmentsCount = pendingPage.TotalCount;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = exception is UnauthorizedAccessException
                ? exception.Message
                : "The inventory dashboard could not be loaded. Please try again.";
            dashboard = null;
        }
        finally
        {
            isLoading = false;
        }
    }

    private static string OnOrderText(LowStockRow row) =>
        string.Join(
            " + ",
            row.OnOrderLines.Select(line => $"{line.PoNumber} ({line.StatusText.ToLowerInvariant()})"));

    private static string PoStatusClass(string statusText) => statusText switch
    {
        "Received" => "inv-status-ok",
        "Cancelled" or "Rejected" => "inv-status-out",
        _ => "inv-status-low"
    };

    private static string Peso(decimal value) => $"\u20B1{value:N2}";
}
