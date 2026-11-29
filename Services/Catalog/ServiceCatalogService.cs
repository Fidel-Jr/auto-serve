using System.Data;
using AutoServe.Data;
using AutoServe.Entities.Service;
using AutoServe.Services.Auth;
using AutoServe.Services.Documents;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Catalog;

public sealed record ServiceListFilter(
    string? Search,
    int? CategoryId,
    ServiceStatus? Status,
    int Page,
    int PageSize);

public sealed record ServiceCatalogStats(int Total, int Active, int Categories);

public sealed record ServiceListRow(Service Service, string CategoryName);

public sealed record ServicePage(
    IReadOnlyList<ServiceListRow> Items,
    int TotalCount,
    int Page,
    int PageSize);

public interface IServiceCatalogService
{
    Task<string> PeekNextServiceCodeAsync(CancellationToken cancellationToken = default);

    Task<ServiceCatalogStats> GetStatsAsync(CancellationToken cancellationToken = default);

    Task<ServicePage> GetPageAsync(
        ServiceListFilter filter,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ServiceCategory>> GetCategoriesAsync(
        CancellationToken cancellationToken = default);

    Task<Service?> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<Service> CreateAsync(
        Service service,
        int branchId,
        CancellationToken cancellationToken = default);

    Task<Service> UpdateAsync(
        int id,
        Service service,
        CancellationToken cancellationToken = default);

    Task<ServiceCategory> CreateCategoryAsync(
        string name,
        CancellationToken cancellationToken = default);

    Task<ServiceCategory> RenameCategoryAsync(
        int id,
        string name,
        CancellationToken cancellationToken = default);
}

public sealed class ServiceCatalogService : IServiceCatalogService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly IDocumentNumberService _documentNumbers;
    private readonly ICurrentUser _currentUser;

    public ServiceCatalogService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        IDocumentNumberService documentNumbers,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _documentNumbers = documentNumbers;
        _currentUser = currentUser;
    }

    public Task<string> PeekNextServiceCodeAsync(CancellationToken cancellationToken = default) =>
        _documentNumbers.PeekNextAsync(DocumentTypes.Service, cancellationToken);

    public async Task<ServiceCatalogStats> GetStatsAsync(
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var services = dbContext.Services.AsNoTracking();

        var total = await services.CountAsync(cancellationToken);
        var active = await services.CountAsync(
            s => s.Status == ServiceStatus.Active, cancellationToken);
        var categories = await dbContext.ServiceCategories
            .AsNoTracking()
            .CountAsync(cancellationToken);

        return new ServiceCatalogStats(total, active, categories);
    }

    public async Task<ServicePage> GetPageAsync(
        ServiceListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.Services
            .AsNoTracking()
            .Include(s => s.Category)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";

            query = query.Where(s =>
                EF.Functions.Like(s.Name, pattern) ||
                EF.Functions.Like(s.ServiceCode, pattern));
        }

        if (filter.CategoryId is > 0)
        {
            query = query.Where(s => s.CategoryId == filter.CategoryId);
        }

        if (filter.Status is not null)
        {
            query = query.Where(s => s.Status == filter.Status);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var services = await query
            .OrderBy(s => s.ServiceCode)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = services
            .Select(service => new ServiceListRow(
                service,
                service.Category?.Name ?? "Uncategorized"))
            .ToList();

        return new ServicePage(items, totalCount, page, pageSize);
    }

    public async Task<IReadOnlyList<ServiceCategory>> GetCategoriesAsync(
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.ServiceCategories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<Service?> GetAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.Services
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
    }

    public Task<Service> CreateAsync(
        Service service,
        int branchId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(service);

        _currentUser.EnsurePermission(Permissions.ServicesCreate);

        if (branchId <= 0)
        {
            throw new InvalidOperationException("The current user has no branch assigned.");
        }

        return _documentNumbers.ExecuteWithRetryAsync(
            () => CreateOnceAsync(service, branchId, cancellationToken),
            cancellationToken);
    }

    private async Task<Service> CreateOnceAsync(
        Service service,
        int branchId,
        CancellationToken cancellationToken)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var now = DateTime.UtcNow;

        var entity = new Service
        {
            ServiceCode = await _documentNumbers.NextAsync(
                dbContext, DocumentTypes.Service, branchId, cancellationToken),
            CategoryId = service.CategoryId,
            Name = service.Name?.Trim() ?? string.Empty,
            Description = service.Description?.Trim() ?? string.Empty,
            StandardHours = service.StandardHours,
            LaborRate = service.LaborRate,
            Status = service.Status,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.Services.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return entity;
    }

    public async Task<Service> UpdateAsync(
        int id,
        Service service,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(service);

        _currentUser.EnsurePermission(Permissions.ServicesEdit);

        if (id <= 0)
        {
            throw new InvalidOperationException("A valid service is required.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var entity = await dbContext.Services
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("The service no longer exists.");

        entity.CategoryId = service.CategoryId;
        entity.Name = service.Name?.Trim() ?? string.Empty;
        entity.Description = service.Description?.Trim() ?? string.Empty;
        entity.StandardHours = service.StandardHours;
        entity.LaborRate = service.LaborRate;
        entity.Status = service.Status;
        entity.UpdatedAt = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);

        return entity;
    }

    public async Task<ServiceCategory> CreateCategoryAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        var trimmed = NormalizeCategoryName(name);

        _currentUser.EnsurePermission(Permissions.ServicesCreate);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        if (await dbContext.ServiceCategories
                .AsNoTracking()
                .AnyAsync(c => c.Name == trimmed, cancellationToken))
        {
            throw new InvalidOperationException($"A category named \"{trimmed}\" already exists.");
        }

        var now = DateTime.UtcNow;

        var entity = new ServiceCategory
        {
            Name = trimmed,
            Description = string.Empty,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.ServiceCategories.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        return entity;
    }

    public async Task<ServiceCategory> RenameCategoryAsync(
        int id,
        string name,
        CancellationToken cancellationToken = default)
    {
        var trimmed = NormalizeCategoryName(name);

        _currentUser.EnsurePermission(Permissions.ServicesEdit);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var entity = await dbContext.ServiceCategories
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("The category no longer exists.");

        if (await dbContext.ServiceCategories
                .AsNoTracking()
                .AnyAsync(c => c.Id != id && c.Name == trimmed, cancellationToken))
        {
            throw new InvalidOperationException($"A category named \"{trimmed}\" already exists.");
        }

        entity.Name = trimmed;
        entity.UpdatedAt = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);

        return entity;
    }

    private static string NormalizeCategoryName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;

        return trimmed.Length switch
        {
            0 => throw new InvalidOperationException("Enter a category name."),
            > 100 => throw new InvalidOperationException(
                "Category names cannot be longer than 100 characters."),
            _ => trimmed
        };
    }
}
