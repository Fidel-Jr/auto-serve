using AutoServe.Data;
using AutoServe.Entities.Technician;
using AutoServe.Services.Auth;
using AutoServe.Services.Documents;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Technicians;

public sealed record TechnicianListFilter(
    string? Search,
    TechnicianStatus? Status,
    int? BranchId,
    int Page,
    int PageSize);

public sealed record TechnicianListStats(int Total, int Available, int OnLeave, int Inactive);

public sealed record TechnicianPage(
    IReadOnlyList<Technician> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record BranchOption(int Id, string Label, string Name);

public interface ITechnicianService
{
    Task<string> PeekNextTechnicianNumberAsync(CancellationToken cancellationToken = default);

    Task<TechnicianListStats> GetStatsAsync(CancellationToken cancellationToken = default);

    Task<TechnicianPage> GetPageAsync(
        TechnicianListFilter filter,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BranchOption>> GetBranchOptionsAsync(
        CancellationToken cancellationToken = default);

    Task<Technician?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<Technician> CreateAsync(
        Technician technician,
        int branchId,
        CancellationToken cancellationToken = default);

    Task<Technician> UpdateAsync(
        int id,
        Technician technician,
        CancellationToken cancellationToken = default);
}

public sealed class TechnicianService : ITechnicianService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly IDocumentNumberService _documentNumbers;
    private readonly ICurrentUser _currentUser;

    public TechnicianService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        IDocumentNumberService documentNumbers,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _documentNumbers = documentNumbers;
        _currentUser = currentUser;
    }

    public Task<string> PeekNextTechnicianNumberAsync(CancellationToken cancellationToken = default) =>
        _documentNumbers.PeekNextAsync(DocumentTypes.Technician, cancellationToken);

    public async Task<TechnicianListStats> GetStatsAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var technicians = dbContext.Technicians.AsNoTracking();

        var total = await technicians.CountAsync(cancellationToken);
        var available = await technicians.CountAsync(
            t => t.Status == TechnicianStatus.Active, cancellationToken);
        var onLeave = await technicians.CountAsync(
            t => t.Status == TechnicianStatus.OnLeave, cancellationToken);
        var inactive = await technicians.CountAsync(
            t => t.Status == TechnicianStatus.Inactive, cancellationToken);

        return new TechnicianListStats(total, available, onLeave, inactive);
    }

    public async Task<TechnicianPage> GetPageAsync(
        TechnicianListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.Technicians
            .AsNoTracking()
            .Include(t => t.Branch)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";

            query = query.Where(t =>
                EF.Functions.Like(t.TechnicianNo, pattern) ||
                EF.Functions.Like(t.FirstName, pattern) ||
                EF.Functions.Like(t.LastName, pattern) ||
                EF.Functions.Like(t.ContactNumber, pattern) ||
                EF.Functions.Like(t.Specialization, pattern));
        }

        if (filter.Status is not null)
        {
            query = query.Where(t => t.Status == filter.Status);
        }

        if (filter.BranchId is > 0)
        {
            query = query.Where(t => t.BranchId == filter.BranchId);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(t => t.TechnicianNo)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new TechnicianPage(items, totalCount, page, pageSize);
    }

    public async Task<IReadOnlyList<BranchOption>> GetBranchOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.Branches
            .AsNoTracking()
            .OrderBy(b => b.Name)
            .Select(b => new BranchOption(
                b.Id,
                b.Name + " (" + b.BranchCode + ")",
                b.Name))
            .ToListAsync(cancellationToken);
    }

    public async Task<Technician?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.Technicians
            .AsNoTracking()
            .Include(t => t.Branch)
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
    }

    public async Task<Technician> CreateAsync(
        Technician technician,
        int branchId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(technician);

        _currentUser.EnsurePermission(Permissions.TechnicianProfilesCreate);

        if (branchId <= 0)
        {
            throw new InvalidOperationException("The current user has no branch assigned.");
        }

        try
        {
            return await _documentNumbers.ExecuteWithRetryAsync(
                () => CreateOnceAsync(technician, branchId, cancellationToken),
                cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            throw new InvalidOperationException(
                "This technician number is already taken. Please try again.", exception);
        }
    }

    private async Task<Technician> CreateOnceAsync(
        Technician technician,
        int branchId,
        CancellationToken cancellationToken)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var now = DateTime.UtcNow;

        var entity = new Technician
        {
            TechnicianNo = await _documentNumbers.NextAsync(
                dbContext, DocumentTypes.Technician, branchId, cancellationToken),
            BranchId = technician.BranchId > 0 ? technician.BranchId : branchId,
            FirstName = technician.FirstName?.Trim() ?? string.Empty,
            LastName = technician.LastName?.Trim() ?? string.Empty,
            ContactNumber = technician.ContactNumber?.Trim() ?? string.Empty,
            Specialization = technician.Specialization?.Trim() ?? string.Empty,
            DateHired = technician.DateHired,
            Status = technician.Status,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.Technicians.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        return entity;
    }

    public async Task<Technician> UpdateAsync(
        int id,
        Technician technician,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(technician);

        _currentUser.EnsurePermission(Permissions.TechnicianProfilesEdit);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var entity = await dbContext.Technicians
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("The technician no longer exists.");

        if (!string.Equals(_currentUser.RoleName, RoleNames.Administrator, StringComparison.OrdinalIgnoreCase) &&
            entity.BranchId != _currentUser.BranchId)
        {
            throw new UnauthorizedAccessException("You can only manage technicians in your own branch.");
        }

        entity.BranchId = technician.BranchId;
        entity.FirstName = technician.FirstName?.Trim() ?? string.Empty;
        entity.LastName = technician.LastName?.Trim() ?? string.Empty;
        entity.ContactNumber = technician.ContactNumber?.Trim() ?? string.Empty;
        entity.Specialization = technician.Specialization?.Trim() ?? string.Empty;
        entity.DateHired = technician.DateHired;
        entity.Status = technician.Status;
        entity.UpdatedAt = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);

        return entity;
    }

    private static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: 2601 or 2627 };
}
