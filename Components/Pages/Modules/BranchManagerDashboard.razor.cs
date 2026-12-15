using AutoServe.Services.Dashboard;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AutoServe.Components.Pages.Modules;

public partial class BranchManagerDashboard : IAsyncDisposable
{
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private BranchManagerDashboardModel? dashboard;
    private DashboardDateRange selectedRange = DashboardDateRange.Today;
    private bool isLoading = true;
    private bool chartsDirty;
    private string? errorMessage;

    private string RangeLabel => selectedRange switch
    {
        DashboardDateRange.ThisWeek => "This week",
        DashboardDateRange.ThisMonth => "This month",
        _ => "Today"
    };

    protected override async Task OnInitializedAsync() => await LoadAsync();

    private async Task SelectRangeAsync(DashboardDateRange range)
    {
        if (selectedRange == range) return;
        selectedRange = range;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            dashboard = await Controller.GetBranchDashboardAsync(selectedRange);
            chartsDirty = true;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
        }
        finally
        {
            isLoading = false;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (chartsDirty && dashboard is not null)
        {
            chartsDirty = false;
            await RenderChartsAsync(dashboard);
        }
    }

    private async Task RenderChartsAsync(BranchManagerDashboardModel data)
    {
        await JS.InvokeVoidAsync(
            "autoServeCharts.renderBar",
            "bmdBilledCollectedChart",
            data.Trend.Select(p => p.Label).ToArray(),
            new object[]
            {
                new
                {
                    label = "Billed (₱)",
                    data = data.Trend.Select(p => p.Billed).ToArray(),
                    backgroundColor = "#0d2b45"
                },
                new
                {
                    label = "Collected (₱)",
                    data = data.Trend.Select(p => p.Collected).ToArray(),
                    backgroundColor = "#16a34a"
                }
            },
            false);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await JS.InvokeVoidAsync("autoServeCharts.destroyAll");
        }
        catch
        {
            // Ignore JSDisconnectedException on dispose
        }
    }

    private static string WaitingSummary(BranchManagerTotals totals)
    {
        if (totals.PendingApprovalsCount == 0)
        {
            return "Inbox clear";
        }

        return totals.OldestPendingDays switch
        {
            null or 0 => "Oldest waiting today",
            1 => "Oldest waiting 1 day",
            var d => $"Oldest waiting {d} days"
        };
    }

    private static string RelativeAge(DateTime utcTime)
    {
        var days = (int)Math.Max(0, (DateTime.UtcNow - utcTime).TotalDays);
        return days switch
        {
            0 => "today",
            1 => "1 day ago",
            _ => $"{days} days ago"
        };
    }

    private static string LocalDateTime(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.ToString("MMM d, h:mm tt");
    }

    private static string Peso(decimal value) => $"\u20B1{value:N2}";
}
