using AutoServe.Entities.RepairOrder;
using AutoServe.Services.RepairOrders;

namespace AutoServe.Components.Pages.Modules;

public partial class Estimates
{
    private const int PageSize = 10;

    private static readonly (EstimateListTab Tab, string Label)[] Tabs =
    {
        (EstimateListTab.All, "All"),
        (EstimateListTab.Draft, "Draft"),
        (EstimateListTab.Sent, "Sent"),
        (EstimateListTab.Approved, "Approved"),
        (EstimateListTab.PartiallyApproved, "Partially approved"),
        (EstimateListTab.Declined, "Declined"),
        (EstimateListTab.Superseded, "Superseded")
    };

    private EstimateListContext? context;
    private EstimateQueuePage? result;
    private string search = string.Empty;
    private string branchFilter = string.Empty;
    private EstimateListTab currentTab = EstimateListTab.All;
    private int page = 1;
    private bool isLoading = true;
    private string? errorMessage;
    private int loadVersion;

    private int? SelectedBranchId => int.TryParse(branchFilter, out var id) ? id : null;

    private int ColumnCount => context?.CanSelectBranch == true ? 9 : 8;

    private int StartItem => result is null || result.TotalCount == 0
        ? 0
        : ((page - 1) * PageSize) + 1;

    private int EndItem => result is null
        ? 0
        : Math.Min(page * PageSize, result.TotalCount);

    private int TotalPages => result is null || result.TotalCount == 0
        ? 1
        : (int)Math.Ceiling(result.TotalCount / (double)PageSize);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            context = await Controller.GetEstimateListContextAsync();
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }

        await LoadAsync();
    }

    private async Task SelectTabAsync(EstimateListTab tab)
    {
        currentTab = tab;
        page = 1;
        await LoadAsync();
    }

    private async Task ResetAndLoadAsync()
    {
        page = 1;
        await LoadAsync();
    }

    private async Task ChangePageAsync(int delta)
    {
        var target = page + delta;

        if (target < 1 || target > TotalPages)
        {
            return;
        }

        page = target;
        await LoadAsync();
    }

    private async Task OnBranchChangedAsync()
    {
        try
        {
            context = await Controller.GetEstimateListContextAsync(SelectedBranchId);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }

        await ResetAndLoadAsync();
    }

    private async Task LoadAsync()
    {
        var version = ++loadVersion;

        isLoading = true;
        errorMessage = null;

        try
        {
            var loaded = await Controller.GetEstimateQueuePageAsync(
                new EstimateListFilter(search, currentTab, page, PageSize, SelectedBranchId));

            if (version != loadVersion)
            {
                return;
            }

            result = loaded;
        }
        catch (Exception exception)
        {
            if (version != loadVersion)
            {
                return;
            }

            System.Diagnostics.Debug.WriteLine(exception);
            errorMessage = "Estimates could not be loaded. Please try again.";
        }
        finally
        {
            if (version == loadVersion)
            {
                isLoading = false;
            }
        }
    }

    private int CountFor(EstimateListTab tab) =>
        context?.TabCounts.TryGetValue(tab, out var count) == true ? count : 0;

    private static bool CanRecordResponse(EstimateQueueRow row) =>
        !row.IsSuperseded &&
        (row.RoStatus == (int)RepairOrderStatus.EstimateSent ||
         row.RoStatus == (int)RepairOrderStatus.OnHold) &&
        (row.EstimateStatus == (int)EstimateStatus.Sent ||
         row.EstimateStatus == (int)EstimateStatus.NeedsTime);

    private static string Display(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "—" : value;

    private static string VehicleLine(EstimateQueueRow row) =>
        string.Join(" ", new[] { row.VehicleMake, row.VehicleModel }
            .Where(value => !string.IsNullOrWhiteSpace(value)));

    private static string? StatusNote(EstimateQueueRow row)
    {
        if (row.IsSuperseded)
        {
            return "Older version";
        }

        if (row.HasPendingDiscountApproval &&
            row.EstimateStatus == (int)EstimateStatus.Draft)
        {
            return "Waiting for Branch Manager";
        }

        if (row.EstimateStatus == (int)EstimateStatus.NeedsTime)
        {
            return row.FollowUpDate is { } followUp
                ? $"Needs time, follow up {followUp:MMM d}"
                : "Needs time";
        }

        if (row.EstimateStatus == (int)EstimateStatus.Sent && row.SentAt is { } sentAt)
        {
            var sent = sentAt.Kind == DateTimeKind.Utc
                ? sentAt
                : DateTime.SpecifyKind(sentAt, DateTimeKind.Utc);
            var days = (int)(DateTime.UtcNow - sent).TotalDays;

            if (days <= 0)
            {
                return "Awaiting customer answer";
            }

            return days == 1 ? "No answer for 1 day" : $"No answer for {days} days";
        }

        return null;
    }

    private static string EstimateStatusClass(int? status, bool isSuperseded)
    {
        if (isSuperseded)
        {
            return "estl-superseded";
        }

        return status switch
        {
            (int)EstimateStatus.Draft => "estl-draft",
            (int)EstimateStatus.Sent => "estl-sent",
            (int)EstimateStatus.Approved => "estl-approved",
            (int)EstimateStatus.Declined => "estl-declined",
            (int)EstimateStatus.Superseded => "estl-superseded",
            (int)EstimateStatus.PartiallyApproved => "estl-partial",
            (int)EstimateStatus.NeedsTime => "estl-needs-time",
            _ => "estl-none"
        };
    }

    private static string RelativeTime(DateTime updatedAt)
    {
        var local = updatedAt.Kind == DateTimeKind.Utc ? updatedAt.ToLocalTime() : updatedAt;
        var delta = DateTime.Now - local;

        if (delta < TimeSpan.Zero)
        {
            delta = TimeSpan.Zero;
        }

        if (delta.TotalMinutes < 1)
        {
            return "Just now";
        }

        if (delta.TotalMinutes < 60)
        {
            var minutes = (int)delta.TotalMinutes;
            return minutes == 1 ? "1 min ago" : $"{minutes} min ago";
        }

        if (delta.TotalHours < 24)
        {
            var hours = (int)delta.TotalHours;
            return hours == 1 ? "1 hr ago" : $"{hours} hrs ago";
        }

        if (delta.TotalDays < 2)
        {
            return "Yesterday";
        }

        return $"{(int)delta.TotalDays} days ago";
    }
}
