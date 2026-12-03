using AutoServe.Data;
using AutoServe.Services.Auth;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Parts;

public sealed record PurchaseRequestPreviewPart(
    int Id,
    string PartNo,
    string Name,
    string Description,
    string Brand,
    string Unit,
    string CategoryName,
    string? PreferredSupplierName,
    int BranchStock,
    int ReorderLevel);

public sealed record PurchaseRequestPreviewLine(
    int RepairOrderPartId,
    int RepairOrderId,
    string RoNumber,
    string CustomerName,
    string VehiclePlate,
    int QuantityNeeded,
    int QuantityIssued,
    int QuantityRemaining);

public sealed record PurchaseRequestPreview(
    string BranchName,
    string BranchCode,
    PurchaseRequestPreviewPart Part,
    PurchaseRequestPreviewLine? Line,
    int SuggestedQuantity);

public interface IPurchaseRequestPreviewService
{
    Task<PurchaseRequestPreview?> GetAsync(
        int partId,
        int? repairOrderPartId = null,
        int? neededQuantity = null,
        CancellationToken cancellationToken = default);
}

public sealed class PurchaseRequestPreviewService : IPurchaseRequestPreviewService
{
    private static readonly string[] RequesterRoles =
    {
        RoleNames.InventoryStaff,
        RoleNames.BranchManager
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;

    public PurchaseRequestPreviewService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
    }

    public async Task<PurchaseRequestPreview?> GetAsync(
        int partId,
        int? repairOrderPartId = null,
        int? neededQuantity = null,
        CancellationToken cancellationToken = default)
    {
        EnsureRequester();

        if (partId <= 0)
        {
            return null;
        }

        var branchId = RequireBranchId();

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branch = await dbContext.Branches
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == branchId, cancellationToken)
            ?? throw new InvalidOperationException("Your branch could not be found.");

        var part = await dbContext.Parts
            .AsNoTracking()
            .Include(candidate => candidate.Category)
            .Include(candidate => candidate.Supplier)
            .FirstOrDefaultAsync(
                candidate => candidate.Id == partId && !candidate.IsDeleted,
                cancellationToken);

        if (part is null)
        {
            return null;
        }

        var stock = await dbContext.PartStocks
            .AsNoTracking()
            .FirstOrDefaultAsync(
                candidate => candidate.PartId == partId &&
                    candidate.BranchId == branchId &&
                    !candidate.IsDeleted,
                cancellationToken);

        var branchStock = stock?.QuantityOnHand ?? 0;
        var line = repairOrderPartId is > 0
            ? await GetLineAsync(dbContext, repairOrderPartId.Value, partId, branchId, cancellationToken)
            : null;

        var needed = line?.QuantityNeeded ?? (neededQuantity is > 0 ? neededQuantity.Value : 0);
        var issued = line?.QuantityIssued ?? 0;
        var suggested = Math.Max(1, needed - issued - branchStock);

        return new PurchaseRequestPreview(
            branch.Name,
            branch.BranchCode,
            new PurchaseRequestPreviewPart(
                part.Id,
                part.PartNo,
                part.Name,
                part.Description,
                part.Brand,
                part.Unit,
                part.Category?.Name ?? "Uncategorized",
                part.Supplier?.Name,
                branchStock,
                stock?.ReorderLevel ?? 0),
            line,
            suggested);
    }

    private static async Task<PurchaseRequestPreviewLine?> GetLineAsync(
        AppDbContext dbContext,
        int repairOrderPartId,
        int partId,
        int branchId,
        CancellationToken cancellationToken)
    {
        var line = await dbContext.RepairOrderParts
            .AsNoTracking()
            .Include(candidate => candidate.RepairOrder)!
                .ThenInclude(order => order!.Customer)
            .Include(candidate => candidate.RepairOrder)!
                .ThenInclude(order => order!.Vehicle)
            .FirstOrDefaultAsync(
                candidate =>
                    candidate.Id == repairOrderPartId &&
                    candidate.PartId == partId &&
                    !candidate.IsDeleted &&
                    candidate.RepairOrder != null &&
                    !candidate.RepairOrder.IsDeleted &&
                    candidate.RepairOrder.BranchId == branchId,
                cancellationToken);

        if (line is null || line.RepairOrder is not { } order)
        {
            return null;
        }

        var remaining = Math.Max(0, line.Quantity - line.QuantityIssued);

        return new PurchaseRequestPreviewLine(
            line.Id,
            order.Id,
            order.RoNumber,
            order.Customer?.Name ?? "Unknown customer",
            order.Vehicle?.PlateNumber ?? "Unknown vehicle",
            line.Quantity,
            line.QuantityIssued,
            remaining);
    }

    private int RequireBranchId() =>
        _currentUser.BranchId
        ?? throw new InvalidOperationException("The current user has no branch assigned.");

    private void EnsureRequester()
    {
        var roleName = _currentUser.RoleName;

        if (string.IsNullOrWhiteSpace(roleName) ||
            !RequesterRoles.Contains(roleName, StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "Only Inventory Staff or a Branch Manager can create purchase requests.");
        }

        _currentUser.EnsurePermission(Permissions.PartsRequestPurchaseOrder);
    }
}
