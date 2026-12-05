using AutoServe.Entities.PointOfSale;

namespace AutoServe.Services.PointOfSale;

public static class PosPolicy
{
    public const decimal VatRate = 12m;
    public const decimal DiscountApprovalPercent = 10m;
    public const int PostedStatus = 1;
}

public sealed record PosSaleLineInput(int PartId, int Quantity, decimal? UnitPrice);

public sealed record CreatePosSaleRequest(
    IReadOnlyList<PosSaleLineInput> Lines,
    int? CustomerId,
    int PaymentMethod,
    decimal? AmountTendered,
    string? ReferenceNumber,
    decimal DiscountAmount,
    int? ApprovalRequestId,
    bool OverrideCreditLimit = false);

public sealed record PosSaleItemView(
    int PartId,
    string PartNo,
    string Name,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    int StockMovementId);

public sealed record PosSaleResult(
    int Id,
    string PosNumber,
    int? InvoiceId,
    string? InvoiceNo,
    int PaymentId,
    string PaymentNo,
    string ReceiptUrl,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal VatRate,
    decimal VatAmount,
    decimal TotalAmount,
    int PaymentMethod,
    decimal AmountTendered,
    decimal ChangeAmount,
    IReadOnlyList<PosSaleItemView> Items);

public sealed record PosAccountCustomerOption(
    int Id,
    string CustomerNo,
    string Name,
    decimal? CreditLimit,
    int PaymentTermsDays,
    decimal CurrentBalance);

public sealed record PosSaleContext(
    string BranchName,
    string BranchCode,
    IReadOnlyList<PosAccountCustomerOption>? AccountCustomers = null);

public sealed record PosBranchOption(int Id, string Name, string BranchCode);

public sealed record PosTransactionContext(
    string BranchName,
    string BranchCode,
    bool CanSelectBranch,
    bool CanCreateSale,
    IReadOnlyList<PosBranchOption> Branches);

public sealed record PosPartRow(
    int Id,
    string PartNo,
    string Name,
    string Brand,
    string Unit,
    decimal SellingPrice,
    int QuantityOnHand,
    int ReorderLevel);

public sealed record PosTransactionListFilter(
    int? BranchId,
    string? Search,
    int Page,
    int PageSize,
    int? Status = null,
    int? PaymentMethod = null);

public sealed record PosTransactionRow(
    int Id,
    string PosNumber,
    DateTime CreatedAt,
    string? CustomerName,
    string CashierName,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal VatAmount,
    decimal TotalAmount,
    int PaymentMethod,
    string PaymentMethodText,
    int Status,
    string StatusText,
    int ItemCount,
    string ItemSummary,
    string BranchName = "",
    string BranchCode = "");

public sealed record PosTransactionSummary(
    decimal SalesToday,
    int SalesTodayCount,
    decimal CashToday,
    decimal ElectronicToday,
    int TransactionCount);

public sealed record PosTransactionPage(
    IReadOnlyList<PosTransactionRow> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record PosTransactionItemView(
    int PartId,
    string PartNo,
    string Name,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    int StockMovementId,
    DateTime CreatedAt);

public sealed record PosTransactionDetailView(
    int Id,
    string PosNumber,
    DateTime CreatedAt,
    int? CustomerId,
    string? CustomerName,
    string CashierName,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal VatAmount,
    decimal TotalAmount,
    int PaymentMethod,
    string PaymentMethodText,
    decimal AmountTendered,
    decimal ChangeAmount,
    string? ReferenceNumber,
    int? PaymentId,
    string? PaymentNo,
    int? InvoiceId,
    string? InvoiceNo,
    int Status,
    string StatusText,
    decimal AmountPaid,
    IReadOnlyList<PosTransactionItemView> Items,
    string BranchName = "",
    string BranchCode = "");

public interface IPosService
{
    Task<PosSaleContext> GetSaleContextAsync(CancellationToken cancellationToken = default);

    Task<PosTransactionContext> GetTransactionContextAsync(
        int? branchId = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PosPartRow>> SearchPartsAsync(
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<int?> RequestDiscountApprovalAsync(
        decimal discountAmount,
        string reason,
        CancellationToken cancellationToken = default);

    Task<PosSaleResult> CompleteSaleAsync(
        CreatePosSaleRequest request,
        CancellationToken cancellationToken = default);

    Task<PosTransactionPage> GetTransactionsAsync(
        PosTransactionListFilter filter,
        CancellationToken cancellationToken = default);

    Task<PosTransactionSummary> GetTransactionSummaryAsync(
        int? branchId = null,
        CancellationToken cancellationToken = default);

    Task<PosTransactionDetailView?> GetTransactionAsync(
        int id,
        CancellationToken cancellationToken = default);
}
