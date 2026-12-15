using AutoServe.Services.Dashboard;
using AutoServe.Services.Oversight;
using AutoServe.Services.Reports;

namespace AutoServe.Controllers;

/// <summary>
/// Controller for the Dashboards, Sales Reports, and Oversight module.
/// </summary>
public sealed class DashboardsReportsController
{
    private readonly IAdminDashboardService _adminDashboardService;
    private readonly IBranchManagerDashboardService _branchManagerDashboardService;
    private readonly ISalesReportService _salesReportService;
    private readonly IOversightService _oversightService;

    public DashboardsReportsController(
        IAdminDashboardService adminDashboardService,
        IBranchManagerDashboardService branchManagerDashboardService,
        ISalesReportService salesReportService,
        IOversightService oversightService)
    {
        _adminDashboardService = adminDashboardService;
        _branchManagerDashboardService = branchManagerDashboardService;
        _salesReportService = salesReportService;
        _oversightService = oversightService;
    }

    // --- Dashboards ---
    public Task<CompanyDashboard> GetCompanyDashboardAsync(DashboardDateRange range) =>
        _adminDashboardService.GetCompanyAsync(range);

    public Task<BranchManagerDashboardModel> GetBranchDashboardAsync(DashboardDateRange range) =>
        _branchManagerDashboardService.GetBranchAsync(range);

    // --- Sales Reports ---
    public Task<SalesReportContext> GetSalesReportContextAsync() =>
        _salesReportService.GetContextAsync();

    public Task<SalesReportResult> GetSalesReportAsync(SalesReportFilter filter) =>
        _salesReportService.GetReportAsync(filter);

    public Task<byte[]> ExportSalesReportCsvAsync(SalesReportFilter filter) =>
        _salesReportService.ExportCsvAsync(filter);

    // --- Oversight ---
    public Task<IReadOnlyList<OversightBranchOption>> GetOversightBranchesAsync() =>
        _oversightService.GetBranchesAsync();

    public Task<OversightPage> GetOversightPageAsync(OversightFilter filter) =>
        _oversightService.GetPageAsync(filter);
}
