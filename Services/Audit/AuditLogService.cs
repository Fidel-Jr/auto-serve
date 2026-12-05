using AutoServe.Data;
using AutoServe.Services.Auth;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Audit;

public sealed record AuditBranchOption(int Id, string Name, string BranchCode);

public sealed record AuditLogFilter(
    int? BranchId,
    string? TableName,
    string? Search,
    DateTime? FromDate,
    DateTime? ToDate,
    int Page = 1,
    int PageSize = 20,
    string? Action = null);

public sealed record AuditLogRow(
    int Id,
    DateTime CreatedAt,
    string BranchName,
    string BranchCode,
    string UserName,
    string Username,
    string Action,
    string TableName,
    string RecordLabel,
    string Description,
    string? OldValues,
    string? NewValues);

public sealed record AuditLogPage(
    IReadOnlyList<AuditLogRow> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record AuditLogContext(
    IReadOnlyList<AuditBranchOption> Branches,
    IReadOnlyList<string> Tables,
    IReadOnlyList<string> Actions,
    bool CanSelectBranch);

public interface IAuditLogService
{
    Task<AuditLogContext> GetContextAsync(CancellationToken cancellationToken = default);

    Task<AuditLogPage> GetPageAsync(
        AuditLogFilter filter,
        CancellationToken cancellationToken = default);
}

public sealed class AuditLogService : IAuditLogService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;

    public AuditLogService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
    }

    public async Task<AuditLogContext> GetContextAsync(CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.AuditLogView);

        var canViewAll = _currentUser.HasPermission(Permissions.BranchesViewAll);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var branches = canViewAll
            ? await dbContext.Branches
                .AsNoTracking()
                .Where(b => !b.IsDeleted)
                .OrderBy(b => b.Name)
                .Select(b => new AuditBranchOption(b.Id, b.Name, b.BranchCode))
                .ToListAsync(cancellationToken)
            : await dbContext.Branches
                .AsNoTracking()
                .Where(b => !b.IsDeleted && b.Id == _currentUser.BranchId)
                .Select(b => new AuditBranchOption(b.Id, b.Name, b.BranchCode))
                .ToListAsync(cancellationToken);

        var logScope = dbContext.AuditLogs.AsNoTracking();
        if (!canViewAll && _currentUser.BranchId is int branchId)
        {
            logScope = logScope.Where(a => a.BranchId == branchId);
        }

        var tables = await logScope
            .Select(a => a.TableName)
            .Distinct()
            .OrderBy(t => t)
            .ToListAsync(cancellationToken);

        var actions = await logScope
            .Select(a => a.Action)
            .Distinct()
            .OrderBy(a => a)
            .ToListAsync(cancellationToken);

        return new AuditLogContext(branches, tables, actions, canViewAll);
    }

    public async Task<AuditLogPage> GetPageAsync(
        AuditLogFilter filter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        _currentUser.EnsurePermission(Permissions.AuditLogView);

        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var canViewAll = _currentUser.HasPermission(Permissions.BranchesViewAll);
        int? scopedBranchId = canViewAll
            ? (filter.BranchId is > 0 ? filter.BranchId : null)
            : _currentUser.BranchId;

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.AuditLogs
            .AsNoTracking()
            .Include(a => a.Branch)
            .Include(a => a.User)
            .AsQueryable();

        if (scopedBranchId is int branchId)
        {
            query = query.Where(a => a.BranchId == branchId);
        }

        if (!string.IsNullOrWhiteSpace(filter.TableName))
        {
            query = query.Where(a => a.TableName == filter.TableName);
        }

        if (!string.IsNullOrWhiteSpace(filter.Action))
        {
            query = query.Where(a => a.Action == filter.Action);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";
            query = query.Where(a =>
                EF.Functions.Like(a.Action, pattern) ||
                EF.Functions.Like(a.RecordLabel, pattern) ||
                EF.Functions.Like(a.Description, pattern) ||
                (a.User != null && (
                    EF.Functions.Like(a.User.FullName, pattern) ||
                    EF.Functions.Like(a.User.Username, pattern))));
        }

        if (filter.FromDate is DateTime fromDate)
        {
            var start = DateTime.SpecifyKind(fromDate.Date, DateTimeKind.Local).ToUniversalTime();
            query = query.Where(a => a.CreatedAt >= start);
        }

        if (filter.ToDate is DateTime toDate)
        {
            var end = DateTime.SpecifyKind(toDate.Date.AddDays(1), DateTimeKind.Local).ToUniversalTime();
            query = query.Where(a => a.CreatedAt < end);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var logs = await query
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = logs.Select(a => new AuditLogRow(
            a.Id,
            a.CreatedAt,
            a.Branch?.Name ?? "—",
            a.Branch?.BranchCode ?? "—",
            a.User?.FullName ?? "System",
            a.User?.Username ?? "system",
            a.Action,
            a.TableName,
            a.RecordLabel,
            a.Description,
            a.OldValues,
            a.NewValues)).ToList();

        return new AuditLogPage(items, totalCount, page, pageSize);
    }
}
