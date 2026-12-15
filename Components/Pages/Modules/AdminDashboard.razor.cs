using AutoServe.Services.Dashboard;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AutoServe.Components.Pages.Modules;

public partial class AdminDashboard : IAsyncDisposable
{
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private CompanyDashboard? dashboard;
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
        if (selectedRange == range)
        {
            return;
        }

        selectedRange = range;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            dashboard = await Controller.GetCompanyDashboardAsync(selectedRange);
            chartsDirty = true;
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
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

    private async Task RenderChartsAsync(CompanyDashboard data)
    {
        await JS.InvokeVoidAsync(
            "autoServeCharts.renderBar",
            "admBilledCollectedChart",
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

    private static string WaitingSummary(CompanyTotals totals)
    {
        if (totals.WaitingForManagers == 0)
        {
            return "None waiting";
        }

        return totals.OldestWaitingDays switch
        {
            null or 0 => $"{totals.WaitingForManagers} waiting, oldest today",
            1 => $"{totals.WaitingForManagers} waiting, oldest 1 day",
            var d => $"{totals.WaitingForManagers} waiting, oldest {d} days"
        };
    }

    private static string Peso(decimal value) => $"\u20B1{value:N2}";

    private static string LocalDateTime(DateTime value)
    {
        var local = value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value;
        return local.ToString("MMM d, h:mm tt");
    }
}
