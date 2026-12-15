using AutoServe.Data;
using AutoServe.Entities.Auth;
using AutoServe.Services.Approvals;
using AutoServe.Services.Audit;
using AutoServe.Services.Branches;
using AutoServe.Services.Oversight;
using AutoServe.Services.Reports;
using AutoServe.Services.System;
using AutoServe.Services.Billing;
using AutoServe.Services.Auth;
using AutoServe.Services.Auth.Authorization;
using AutoServe.Services.Catalog;
using AutoServe.Services.CheckIn;
using AutoServe.Services.Customers;
using AutoServe.Services.Dashboard;
using AutoServe.Services.Documents;
using AutoServe.Services.Parts;
using AutoServe.Services.PointOfSale;
using AutoServe.Services.RepairOrders;
using AutoServe.Services.Technicians;
using AutoServe.Services.Vehicles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AutoServe;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.Configuration.AddJsonFile(
            Path.Combine(AppContext.BaseDirectory, "appsettings.json"),
            optional: true,
            reloadOnChange: true);

        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            });

        var defaultConnection = builder.Configuration.GetConnectionString("DefaultConnection");
        var connectionString = !string.IsNullOrWhiteSpace(defaultConnection)
            ? defaultConnection
            : "Data Source=db78313.public.databaseasp.net;Persist Security Info=True;User ID=db78313;Password=3k_RP9q!8-Ea;Pooling=False;MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=True;Application Name=\"SQL Server Management Studio\";Connect Timeout=30;Command Timeout=0";

        builder.Services.AddDbContextFactory<AppDbContext>(options =>
            options
                .UseSqlServer(connectionString)
                .ConfigureWarnings(warnings =>
                    warnings.Ignore(RelationalEventId.PendingModelChangesWarning)));

        builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        builder.Services.AddSingleton<DatabaseInitializer>();

        builder.Services.AddScoped<IAuthService, AuthService>();
        builder.Services.AddScoped<ICheckInService, CheckInService>();
        builder.Services.AddScoped<ICustomerService, CustomerService>();
        builder.Services.AddScoped<AutoServe.Controllers.CustomersController>();
        builder.Services.AddScoped<AutoServe.Controllers.AuthController>();
        builder.Services.AddScoped<AutoServe.Controllers.VehiclesController>();
        builder.Services.AddScoped<AutoServe.Controllers.TechniciansController>();
        builder.Services.AddScoped<AutoServe.Controllers.ServicesController>();
        builder.Services.AddScoped<AutoServe.Controllers.PartsController>();
        builder.Services.AddScoped<AutoServe.Controllers.SuppliersPurchasingController>();
        builder.Services.AddScoped<AutoServe.Controllers.RepairOrdersController>();
        builder.Services.AddScoped<AutoServe.Controllers.BillingController>();
        builder.Services.AddScoped<AutoServe.Controllers.PosController>();
        builder.Services.AddScoped<AutoServe.Controllers.DashboardsReportsController>();
        builder.Services.AddScoped<AutoServe.Controllers.AdminController>();
        builder.Services.AddScoped<IDashboardService, DashboardService>();
        builder.Services.AddScoped<IAdminDashboardService, AdminDashboardService>();
        builder.Services.AddScoped<IBranchManagerDashboardService, BranchManagerDashboardService>();
        builder.Services.AddScoped<ICashDeskService, CashDeskService>();
        builder.Services.AddScoped<IServiceCatalogService, ServiceCatalogService>();
        builder.Services.AddScoped<IDocumentNumberService, DocumentNumberService>();
        builder.Services.AddScoped<IVehicleService, VehicleService>();
        builder.Services.AddScoped<ITechnicianService, TechnicianService>();
        builder.Services.AddScoped<IRepairOrderService, RepairOrderService>();
        builder.Services.AddScoped<IStatusWorkflowService, StatusWorkflowService>();
        builder.Services.AddScoped<IJobCardPdfService, JobCardPdfService>();
        builder.Services.AddScoped<IEstimateService, EstimateService>();
        builder.Services.AddScoped<IEstimatePdfService, EstimatePdfService>();
        builder.Services.AddScoped<IStockService, StockService>();
        builder.Services.AddScoped<IPartsCatalogService, PartsCatalogService>();
        builder.Services.AddScoped<IPartsIssueService, PartsIssueService>();
        builder.Services.AddScoped<IStockMovementsService, StockMovementsService>();
        builder.Services.AddScoped<IPurchaseRequestPreviewService, PurchaseRequestPreviewService>();
        builder.Services.AddScoped<IPurchaseOrderService, PurchaseOrderService>();
        builder.Services.AddScoped<ILowStockService, LowStockService>();
        builder.Services.AddScoped<IPosService, PosService>();
        builder.Services.AddScoped<IApprovalsService, ApprovalsService>();
        builder.Services.AddScoped<IOversightService, OversightService>();
        builder.Services.AddScoped<ISalesReportService, SalesReportService>();
        builder.Services.AddScoped<IAnalyticsService, AnalyticsService>();
        builder.Services.AddScoped<ISyncBackupService, SyncBackupService>();
        builder.Services.AddScoped<AutoServe.Services.Documents.IPdfExportService, AutoServe.Services.Documents.PdfExportService>();
        builder.Services.AddSingleton<AutoSyncBackgroundService>();
        builder.Services.AddScoped<IBranchService, BranchService>();
        builder.Services.AddScoped<IUserRoleAdminService, UserRoleAdminService>();
        builder.Services.AddScoped<IAuditLogService, AuditLogService>();
        builder.Services.AddScoped<IRefundVoidService, RefundVoidService>();
        builder.Services.AddScoped<IInvoiceService, InvoiceService>();
        builder.Services.AddScoped<IPaymentService, PaymentService>();
        builder.Services.AddScoped<ISupplierService, SupplierService>();
        builder.Services.AddScoped<AuthStateProvider>();
        builder.Services.AddScoped<AuthenticationStateProvider>(serviceProvider =>
            serviceProvider.GetRequiredService<AuthStateProvider>());
        builder.Services.AddScoped<ICurrentUser, CurrentUser>();
        builder.Services.AddScoped<IPermissionService, PermissionService>();
        builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
        builder.Services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
        builder.Services.AddAuthorizationCore();

        builder.Services.AddMauiBlazorWebView();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        var app = builder.Build();
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        app.Services.GetRequiredService<AutoSyncBackgroundService>().Start();

        return app;
    }

    
}