using AutoServe.Services.Billing;
using AutoServe.Services.PointOfSale;

namespace AutoServe.Controllers;

/// <summary>
/// Controller for the Point of Sale (POS) module.
/// </summary>
public sealed class PosController
{
    private readonly IPosService _posService;
    private readonly IRefundVoidService _refundVoidService;

    public PosController(IPosService posService, IRefundVoidService refundVoidService)
    {
        _posService = posService;
        _refundVoidService = refundVoidService;
    }

    public Task<PosSaleContext> GetSaleContextAsync() =>
        _posService.GetSaleContextAsync();

    public Task<IReadOnlyList<PosPartRow>> SearchPartsAsync(string? search, int page, int pageSize) =>
        _posService.SearchPartsAsync(search, page, pageSize);

    public Task<int?> RequestDiscountApprovalAsync(decimal discountAmount, string reason) =>
        _posService.RequestDiscountApprovalAsync(discountAmount, reason);

    public Task<PosSaleResult> CompleteSaleAsync(CreatePosSaleRequest request) =>
        _posService.CompleteSaleAsync(request);

    public Task<PosTransactionDetailView?> GetTransactionAsync(int id) =>
        _posService.GetTransactionAsync(id);

    public Task<PosTransactionContext> GetTransactionContextAsync(int? branchId = null) =>
        _posService.GetTransactionContextAsync(branchId);

    public Task<PosTransactionSummary> GetTransactionSummaryAsync(int? branchId = null) =>
        _posService.GetTransactionSummaryAsync(branchId);

    public Task<PosTransactionPage> GetTransactionsAsync(PosTransactionListFilter filter) =>
        _posService.GetTransactionsAsync(filter);

    public Task RequestRefundAsync(int paymentId, decimal amount, string reason) =>
        _refundVoidService.RequestRefundAsync(paymentId, amount, reason);
}
