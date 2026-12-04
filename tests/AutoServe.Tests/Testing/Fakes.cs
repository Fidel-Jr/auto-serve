using System.Security.Claims;
using AutoServe.Data;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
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
