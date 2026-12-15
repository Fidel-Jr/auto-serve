using AutoServe.Services.Reports;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace AutoServe.Components.Pages.Modules;

public partial class Analytics : IAsyncDisposable
{
    [Inject] private IAnalyticsService AnalyticsService { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private SalesReportContext? _context;
    private AnalyticsResult? _result;
    private int? _selectedBranchId;
    private DateTime _fromDate = DateTime.Today.AddDays(-13);
    private DateTime _toDate = DateTime.Today;
    private int _activePreset = 14;
    private bool _isLoading = true;
    private bool _chartsDirty;
    private string? _error;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _context = await AnalyticsService.GetContextAsync();
            await LoadAnalyticsAsync();
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_chartsDirty && _result is not null)
        {
            _chartsDirty = false;
            await RenderChartsAsync(_result);
        }
    }

    private async Task ApplyPresetAsync(int days)
    {
        _activePreset = days;
        _toDate = DateTime.Today;
        _fromDate = DateTime.Today.AddDays(-(days - 1));
        await LoadAnalyticsAsync();
    }

    private async Task LoadAnalyticsAsync()
    {
        _isLoading = true;
        _error = null;
        try
        {
            _result = await AnalyticsService.GetAnalyticsAsync(
                new AnalyticsFilter(_selectedBranchId, _fromDate, _toDate));
            _chartsDirty = true;
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task RenderChartsAsync(AnalyticsResult data)
    {
        var trendLabels = data.DailyRepairOrderRevenue.Select(p => p.Label).ToArray();
        var trendDatasets = new object[]
        {
            new
            {
                label = "Repair Orders (₱)",
                data = data.DailyRepairOrderRevenue.Select(p => p.Value).ToArray(),
                borderColor = "#2563eb",
                backgroundColor = "rgba(37, 99, 235, 0.15)",
                tension = 0.3,
                fill = true
            },
            new
            {
                label = "POS Sales (₱)",
                data = data.DailyPosRevenue.Select(p => p.Value).ToArray(),
                borderColor = "#16a34a",
                backgroundColor = "rgba(22, 163, 74, 0.15)",
                tension = 0.3,
                fill = true
            }
        };
        await JS.InvokeVoidAsync("autoServeCharts.renderLine", "revenueTrendChart", trendLabels, trendDatasets);

        await JS.InvokeVoidAsync(
            "autoServeCharts.renderDoughnut",
            "revenueMixChart",
            new[] { "Repair Orders", "POS Sales" },
            new[] { data.RepairOrderRevenue, data.PosRevenue },
            new[] { "#2563eb", "#16a34a" });

        await JS.InvokeVoidAsync(
            "autoServeCharts.renderBar",
            "roStatusChart",
            data.RepairOrdersByStatus.Select(s => s.Label).ToArray(),
            new object[]
            {
                new
                {
                    label = "Repair Orders",
                    data = data.RepairOrdersByStatus.Select(s => s.Count).ToArray(),
                    backgroundColor = "#0ea5e9"
                }
            },
            false);

        await JS.InvokeVoidAsync(
            "autoServeCharts.renderBar",
            "topServicesChart",
            data.TopServices.Select(s => s.Label).ToArray(),
            new object[]
            {
                new
                {
                    label = "Revenue (₱)",
                    data = data.TopServices.Select(s => s.Value).ToArray(),
                    backgroundColor = "#8b5cf6"
                }
            },
            true);

        await JS.InvokeVoidAsync(
            "autoServeCharts.renderBar",
            "topPartsChart",
            data.TopParts.Select(p => p.Label).ToArray(),
            new object[]
            {
                new
                {
                    label = "Revenue (₱)",
                    data = data.TopParts.Select(p => p.Value).ToArray(),
                    backgroundColor = "#f59e0b"
                }
            },
            true);

        if (data.BranchComparisons.Count > 1)
        {
            await JS.InvokeVoidAsync(
                "autoServeCharts.renderBar",
                "branchComparisonChart",
                data.BranchComparisons.Select(b => b.BranchName).ToArray(),
                new object[]
                {
                    new
                    {
                        label = "Repair Orders (₱)",
                        data = data.BranchComparisons.Select(b => b.RepairOrderRevenue).ToArray(),
                        backgroundColor = "#2563eb"
                    },
                    new
                    {
                        label = "POS Sales (₱)",
                        data = data.BranchComparisons.Select(b => b.PosRevenue).ToArray(),
                        backgroundColor = "#16a34a"
                    }
                },
                false);
        }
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
}
