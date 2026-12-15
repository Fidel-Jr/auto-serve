using AutoServe.Services.Reports;
using Microsoft.JSInterop;

namespace AutoServe.Components.Pages.Modules;

public partial class SalesReport
{
    private const int PageSize = 15;

    private enum DatePreset
    {
        Custom,
        Today,
        ThisWeek,
        ThisMonth,
        Last30Days
    }

    private SalesReportContext? context;
    private SalesReportResult? report;
    private DatePreset activePreset = DatePreset.Last30Days;
    private string branchFilter = string.Empty;
    private DateTime? fromDate = DateTime.Today.AddDays(-29);
    private DateTime? toDate = DateTime.Today;
    private SalesReportSourceFilter sourceFilter = SalesReportSourceFilter.All;
    private string statusFilter = string.Empty;
    private int page = 1;
    private bool isLoading = true;
    private bool isExporting;
    private string? errorMessage;

    private int? SelectedBranchId => int.TryParse(branchFilter, out var id) ? id : null;
    private int? SelectedStatus => int.TryParse(statusFilter, out var s) ? s : null;
    private int StartItem => report is null || report.TotalTransactions == 0 ? 0 : ((page - 1) * PageSize) + 1;
    private int EndItem => report is null ? 0 : Math.Min(page * PageSize, report.TotalTransactions);
    private int TotalPages => report is null || report.TotalTransactions == 0
        ? 1
        : (int)Math.Ceiling(report.TotalTransactions / (double)PageSize);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            context = await Controller.GetSalesReportContextAsync();
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }

        await LoadAsync();
    }

    private async Task ApplyPresetAsync(DatePreset preset)
    {
        activePreset = preset;
        var today = DateTime.Today;

        (fromDate, toDate) = preset switch
        {
            DatePreset.Today => (today, today),
            DatePreset.ThisWeek => (today.AddDays(-(((int)today.DayOfWeek + 6) % 7)), today),
            DatePreset.ThisMonth => (new DateTime(today.Year, today.Month, 1), today),
            _ => (today.AddDays(-29), today)
        };

        await ResetAndLoadAsync();
    }

    private async Task OnCustomDateAsync()
    {
        activePreset = DatePreset.Custom;
        await ResetAndLoadAsync();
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

    private async Task LoadAsync()
    {
        isLoading = true;
        errorMessage = null;

        try
        {
            report = await Controller.GetSalesReportAsync(BuildFilter());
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

    private async Task ExportCsvAsync()
    {
        if (isExporting)
        {
            return;
        }

        isExporting = true;
        errorMessage = null;

        try
        {
            var bytes = await Controller.ExportSalesReportCsvAsync(BuildFilter());
            var base64 = Convert.ToBase64String(bytes);
            var fileName = $"autoserve-sales-{DateTime.Now:yyyyMMdd-HHmm}.csv";
            await JS.InvokeVoidAsync("autoServeDownloadFile", fileName, "text/csv;charset=utf-8", base64);
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
        }
        finally
        {
            isExporting = false;
        }
    }

    private SalesReportFilter BuildFilter() => new(
        SelectedBranchId,
        fromDate,
        toDate,
        page,
        PageSize,
        sourceFilter,
        SelectedStatus);

    private static string Peso(decimal value) => $"\u20B1{value:N2}";
}
