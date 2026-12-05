using System.Security.Claims;
using AutoServe.Data;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.Billing;
using AutoServe.Services.Documents;
using AutoServe.Services.RepairOrders;

namespace AutoServe.Tests.Testing;

internal sealed class FakeCurrentUser : ICurrentUser
{
    private readonly HashSet<string> _deniedPermissions;

    public FakeCurrentUser(params string[] deniedPermissions)
    {
        _deniedPermissions = deniedPermissions.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public ClaimsPrincipal Principal { get; } = new(new ClaimsIdentity());

    public bool IsAuthenticated => true;

    public int? UserId { get; init; }

    public int? BranchId { get; init; }

    public string? RoleName { get; init; }

    public bool HasPermission(string permission) => !_deniedPermissions.Contains(permission);

    public void EnsurePermission(string permission)
    {
        if (!HasPermission(permission))
        {
            throw new UnauthorizedAccessException($"Permission denied: {permission}");
        }
    }
}

internal sealed class FakeDocumentNumberService : IDocumentNumberService
{
    private readonly Queue<string> _numbers = new();
    private int _fallbackNumber;

    public FakeDocumentNumberService(params string[] numbers)
    {
        foreach (var number in numbers)
        {
            _numbers.Enqueue(number);
        }
    }

    public Task<string> PeekNextAsync(
        string documentType,
        CancellationToken cancellationToken = default) =>
        Task.FromResult($"NEXT-{documentType}");

    public Task<string> NextAsync(
        AppDbContext dbContext,
        string documentType,
        int branchId,
        CancellationToken cancellationToken = default)
    {
        if (_numbers.Count > 0)
        {
            return Task.FromResult(_numbers.Dequeue());
        }

        var prefix = documentType.Length >= 3 ? documentType[..3].ToUpperInvariant() : "DOC";
        return Task.FromResult($"{prefix}-{Interlocked.Increment(ref _fallbackNumber):D4}");
    }

    public Task<T> ExecuteWithRetryAsync<T>(
        Func<Task<T>> operation,
        CancellationToken cancellationToken = default) =>
        operation();
}

internal sealed class FakeRepairOrderService : IRepairOrderService
{
    public Func<int, CancellationToken, Task<RepairOrderJobCard?>>? JobCardHandler { get; init; }

    public Task<CheckInRepairOrderContext?> GetCheckInContextAsync(
        int customerId,
        int vehicleId,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task<RepairOrder> CreateAsync(
        CreateRepairOrderRequest request,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task<RepairOrderJobCard?> GetJobCardAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default) =>
        JobCardHandler?.Invoke(repairOrderId, cancellationToken)
        ?? Task.FromResult<RepairOrderJobCard?>(null);

    public Task<RepairOrderListContext> GetListContextAsync(
        int? branchId = null,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task<RepairOrderPage> GetPageAsync(
        RepairOrderListFilter filter,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task<JobCardEncodingContext?> GetJobCardEncodingAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task EncodeJobCardAsync(
        EncodeJobCardRequest request,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task UpdateAsync(
        UpdateRepairOrderRequest request,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task CancelAsync(
        CancelRepairOrderRequest request,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task StartWorkAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task MarkAwaitingPartsAsync(
        MarkAwaitingPartsRequest request,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task<RepairOrderCompletionContext> GetCompletionContextAsync(
        int repairOrderId,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    public Task CompleteAsync(
        CompleteRepairOrderRequest request,
        CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();
}

internal sealed class FakeStatusWorkflowService : IStatusWorkflowService
{
    public List<ChangeRepairOrderStatusRequest> Calls { get; } = new();

    public IReadOnlyList<StatusTransition> GetTransitionsFrom(RepairOrderStatus status) =>
        Array.Empty<StatusTransition>();

    public Task<RepairOrder> ChangeStatusAsync(
        ChangeRepairOrderStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        Calls.Add(request);
        return Task.FromResult(new RepairOrder());
    }

    public Task<RepairOrder> ChangeStatusAsync(
        AppDbContext dbContext,
        ChangeRepairOrderStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        Calls.Add(request);
        return Task.FromResult(new RepairOrder());
    }
}

internal sealed class FakeRefundVoidService : IRefundVoidService
{
    public List<(int InvoiceId, string Reason)> VoidRequests { get; } = new();
    public List<(int InvoiceId, decimal Amount, string Reason)> RefundRequests { get; } = new();
    public List<(int RefundVoidId, string? Remarks)> Approvals { get; } = new();
    public List<(int RefundVoidId, string? Remarks)> Rejections { get; } = new();

    public Task<int> RequestVoidAsync(int invoiceId, string reason, CancellationToken cancellationToken = default)
    {
        VoidRequests.Add((invoiceId, reason));
        return Task.FromResult(0);
    }

    public Task<int> RequestRefundAsync(int invoiceId, decimal amount, string reason, CancellationToken cancellationToken = default)
    {
        RefundRequests.Add((invoiceId, amount, reason));
        return Task.FromResult(0);
    }

    public Task ApproveAsync(int refundVoidId, string? remarks, CancellationToken cancellationToken = default)
    {
        Approvals.Add((refundVoidId, remarks));
        return Task.CompletedTask;
    }

    public Task RejectAsync(int refundVoidId, string? remarks, CancellationToken cancellationToken = default)
    {
        Rejections.Add((refundVoidId, remarks));
        return Task.CompletedTask;
    }

    public Task<RefundVoidDecisionView?> GetDecisionViewAsync(int refundVoidId, int? viewerId, CancellationToken cancellationToken = default) =>
        Task.FromResult<RefundVoidDecisionView?>(null);

    public Task<IReadOnlyList<RefundVoidRequestView>> GetPendingAsync(int? branchId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RefundVoidRequestView>>(Array.Empty<RefundVoidRequestView>());

    public Task<bool> CanRequestVoidAsync(int invoiceId, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public Task<bool> CanRequestRefundAsync(int invoiceId, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);

    public Task<decimal> GetMaxRefundAmountAsync(int invoiceId, CancellationToken cancellationToken = default) =>
        Task.FromResult(0m);
}
