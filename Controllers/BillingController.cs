using AutoServe.Services.Billing;
using AutoServe.Services.Customers;
using AutoServe.Services.Dashboard;

namespace AutoServe.Controllers;

/// <summary>
/// Controller for the Billing, Invoices, Payments, Cash Desk, and Company Accounts module.
/// </summary>
public sealed class BillingController
{
    private readonly IInvoiceService _invoiceService;
    private readonly IPaymentService _paymentService;
    private readonly IRefundVoidService _refundVoidService;
    private readonly ICashDeskService _cashDeskService;
    private readonly ICustomerService _customerService;

    public BillingController(
        IInvoiceService invoiceService,
        IPaymentService paymentService,
        IRefundVoidService refundVoidService,
        ICashDeskService cashDeskService,
        ICustomerService customerService)
    {
        _invoiceService = invoiceService;
        _paymentService = paymentService;
        _refundVoidService = refundVoidService;
        _cashDeskService = cashDeskService;
        _customerService = customerService;
    }

    // --- Invoices ---
    public Task<InvoiceListContext> GetInvoiceListContextAsync() =>
        _invoiceService.GetListContextAsync();

    public Task<InvoiceStats> GetInvoiceStatsAsync(int? branchId) =>
        _invoiceService.GetStatsAsync(branchId);

    public Task<IReadOnlyList<ReadyToInvoiceRow>> GetReadyToInvoiceAsync(int? branchId) =>
        _invoiceService.GetReadyToInvoiceAsync(branchId);

    public Task<InvoiceListPage> GetInvoicesPageAsync(InvoiceListFilter filter) =>
        _invoiceService.GetPageAsync(filter);

    public Task<InvoiceDetailView?> GetInvoiceDetailAsync(int id) =>
        _invoiceService.GetDetailAsync(id);

    public Task<int> CreateInvoiceFromRepairOrderAsync(int repairOrderId, bool overrideCreditLimit = false) =>
        _invoiceService.CreateFromRepairOrderAsync(repairOrderId, overrideCreditLimit);

    // --- Payments & Refunds/Voids ---
    public Task<RecordPaymentResult> RecordPaymentAsync(RecordPaymentRequest request) =>
        _paymentService.RecordAsync(request);

    public Task<ReceiptView?> GetPaymentReceiptAsync(int id) =>
        _paymentService.GetReceiptAsync(id);

    public Task RequestVoidAsync(int invoiceId, string reason) =>
        _refundVoidService.RequestVoidAsync(invoiceId, reason);

    public Task RequestRefundAsync(int paymentId, decimal amount, string reason) =>
        _refundVoidService.RequestRefundAsync(paymentId, amount, reason);

    // --- Cash Desk ---
    public Task<CashDeskDashboard> GetCashDeskAsync(DateOnly? fromDate = null, DateOnly? toDate = null) =>
        _cashDeskService.GetCashDeskAsync(fromDate, toDate);

    // --- Company Accounts ---
    public Task<IReadOnlyList<CustomerBranchOption>> GetBranchesAsync() =>
        _customerService.GetBranchesAsync();

    public Task<CompanyAccountPage> GetCompanyAccountsAsync(CompanyAccountFilter filter) =>
        _customerService.GetCompanyAccountsAsync(filter);

    public Task<AccountStatement?> GetAccountStatementAsync(int customerId) =>
        _customerService.GetAccountStatementAsync(customerId);
}
