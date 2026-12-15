using AutoServe.Services.Parts;

namespace AutoServe.Components.Pages.Modules;

public partial class PartsToIssue
{
    private const int HistoryPageSize = 20;

    private PartsIssueTab activeTab = PartsIssueTab.All;
    private bool showHistory;
    private PartsIssueQueueContext? queue;
    private PartsIssuedHistoryPage? historyPage;
    private PartsIssueQueueRow? selectedRow;
    private PartsIssueQueueRow? linkTargetRow;
    private IReadOnlyList<PartListRow> linkCatalogParts = Array.Empty<PartListRow>();
    private int? linkSelectedPartId;
    private bool isLinking;
    private string search = string.Empty;
    private DateTime? historyFromDate;
    private DateTime? historyToDate;
    private int historyPageNumber = 1;
    private int issueQuantity;
    private int selectedTechnicianId;
    private bool isLoading = true;
    private bool isIssuing;
    private string? errorMessage;
    private string? successMessage;

    private int HistoryStart => historyPage is null || historyPage.TotalCount == 0
        ? 0
        : ((historyPageNumber - 1) * HistoryPageSize) + 1;
    private int HistoryEnd => historyPage is null
        ? 0
        : Math.Min(historyPageNumber * HistoryPageSize, historyPage.TotalCount);
    private int HistoryTotalPages => historyPage is null || historyPage.TotalCount == 0
        ? 1
        : (int)Math.Ceiling(historyPage.TotalCount / (double)HistoryPageSize);

    private string BranchLabel => queue is null
        ? "this branch"
        : $"{queue.BranchName} ({queue.BranchCode})";

    private int IssueMax => selectedRow is null
        ? 0
        : Math.Min(selectedRow.QuantityRemaining, selectedRow.BranchStock);

    private bool CanConfirmIssue =>
        selectedRow is not null &&
        selectedTechnicianId > 0 &&
        issueQuantity > 0 &&
        issueQuantity <= IssueMax;

    protected override async Task OnInitializedAsync() => await LoadAsync();

    private int TabCount(PartsIssueTab tab) =>
        queue?.TabCounts.TryGetValue(tab, out var count) == true ? count : 0;

    private async Task SelectTabAsync(PartsIssueTab tab)
    {
        if (!showHistory && activeTab == tab)
        {
            return;
        }

        showHistory = false;
        activeTab = tab;
        successMessage = null;
        await LoadAsync();
    }

    private async Task SelectHistoryTabAsync()
    {
        if (showHistory)
        {
            return;
        }

        showHistory = true;
        historyPageNumber = 1;
        successMessage = null;
        await LoadAsync();
    }

    private async Task ResetAndLoadAsync()
    {
        historyPageNumber = 1;
        successMessage = null;
        await LoadAsync();
    }

    private async Task ChangeHistoryPageAsync(int delta)
    {
        var target = historyPageNumber + delta;
        if (target < 1 || target > HistoryTotalPages)
        {
            return;
        }

        historyPageNumber = target;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            if (showHistory)
            {
                historyPage = await Controller.GetIssuedHistoryAsync(new PartsIssuedHistoryFilter(
                    search,
                    historyFromDate,
                    historyToDate,
                    historyPageNumber,
                    HistoryPageSize));
            }
            else
            {
                queue = await Controller.GetIssueQueueAsync(new PartsIssueQueueFilter(search, activeTab));
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = showHistory
                ? "Issued parts history could not be loaded. Please try again."
                : "Approved parts could not be loaded. Please try again.";
        }
        finally
        {
            isLoading = false;
        }
    }

    private void OpenIssue(PartsIssueQueueRow row)
    {
        if (!row.CanIssue)
        {
            return;
        }

        selectedRow = row;
        issueQuantity = Math.Min(row.QuantityRemaining, row.BranchStock);

        var defaultTechnicianId = row.DefaultTechnicianId is int id &&
            queue?.Technicians.Any(technician => technician.Id == id) == true
                ? id
                : queue?.Technicians.FirstOrDefault()?.Id ?? 0;

        selectedTechnicianId = defaultTechnicianId;
        errorMessage = null;
        successMessage = null;
    }

    private void CloseIssue()
    {
        if (isIssuing)
        {
            return;
        }

        selectedRow = null;
    }

    private async Task IssueAsync()
    {
        if (selectedRow is null || isIssuing || !CanConfirmIssue)
        {
            return;
        }

        isIssuing = true;
        errorMessage = null;
        successMessage = null;

        try
        {
            await Controller.IssuePartAsync(new IssuePartRequest(
                selectedRow.RepairOrderPartId,
                issueQuantity,
                selectedTechnicianId,
                selectedRow.BranchStock));

            successMessage =
                $"Issued {issueQuantity} x {selectedRow.PartDescription} for {selectedRow.RoNumber}.";
            selectedRow = null;
            await LoadAsync();
        }
        catch (StockChangedException)
        {
            errorMessage = "Stock changed, refresh.";
            selectedRow = null;
            await LoadAsync();
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
        finally
        {
            isIssuing = false;
        }
    }

    private static string LocalDate(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.Date == DateTime.Today ? "Today" : local.ToString("MMM d, yyyy");
    }

    private static string LocalTime(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.ToString("h:mm tt");
    }

    private static string StockClass(PartsIssueStockLevel level) => level switch
    {
        PartsIssueStockLevel.InStock => "instock",
        PartsIssueStockLevel.LowStock => "lowstock",
        PartsIssueStockLevel.OutOfStock => "outofstock",
        _ => "notincatalog"
    };

    private string StockNote(PartsIssueQueueRow row) => row.StockLevel switch
    {
        PartsIssueStockLevel.NotInCatalog => "Link a catalog part first",
        PartsIssueStockLevel.OutOfStock => "None at " + (queue?.BranchName ?? "this branch"),
        PartsIssueStockLevel.LowStock => $"{row.BranchStock} on hand · reorder at {row.ReorderLevel}",
        _ => $"{row.BranchStock} on hand"
    };

    private async Task OpenLinkModalAsync(PartsIssueQueueRow row)
    {
        linkTargetRow = row;
        linkSelectedPartId = null;
        errorMessage = null;
        try
        {
            var page = await Controller.GetPartsPageAsync(
                new PartListFilter(0, null, null, null, null, 1, 200));
            linkCatalogParts = page.Items;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            linkCatalogParts = Array.Empty<PartListRow>();
        }
    }

    private void CloseLinkModal()
    {
        linkTargetRow = null;
        linkSelectedPartId = null;
    }

    private async Task ConfirmLinkPartAsync()
    {
        if (linkTargetRow is null || linkSelectedPartId is null || isLinking)
        {
            return;
        }

        isLinking = true;
        errorMessage = null;
        try
        {
            await Controller.LinkPartAsync(linkTargetRow.RepairOrderPartId, linkSelectedPartId.Value);
            successMessage = $"Linked {linkTargetRow.PartDescription} for {linkTargetRow.RoNumber}.";
            linkTargetRow = null;
            linkSelectedPartId = null;
            await LoadAsync();
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
        }
        finally
        {
            isLinking = false;
        }
    }

    private static string PartsCatalogHref(PartsIssueQueueRow row) =>
        "/parts?search=" + Uri.EscapeDataString(row.PartDescription);

    private static string PurchaseHref(PartsIssueQueueRow row)
    {
        var parts = new List<string>
        {
            $"repairOrderPartId={row.RepairOrderPartId}",
            $"repairOrderId={row.RepairOrderId}",
            $"quantity={row.QuantityRemaining}"
        };

        if (row.PartId is int partId)
        {
            parts.Add($"partId={partId}");
        }

        return "/purchase-orders/new?" + string.Join("&", parts);
    }
}
