using AutoServe.Data;
using AutoServe.Entities.Part;
using AutoServe.Services.Auth;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Parts;

public sealed record SupplierListFilter(
    string? Search,
    SupplierStatus? Status,
    int Page,
    int PageSize);

public sealed record SupplierStats(int Total, int Active, int Inactive);

public sealed record SupplierListRow(Supplier Supplier, int PartsSupplied);

public sealed record SupplierPage(
    IReadOnlyList<SupplierListRow> Items,
    int TotalCount,
    int Page,
    int PageSize);

public interface ISupplierService
{
    Task<SupplierStats> GetStatsAsync(CancellationToken cancellationToken = default);

    Task<SupplierPage> GetPageAsync(
        SupplierListFilter filter,
        CancellationToken cancellationToken = default);

    Task<Supplier?> GetAsync(int id, CancellationToken cancellationToken = default);

    Task<Supplier> CreateAsync(Supplier supplier, CancellationToken cancellationToken = default);

    Task<Supplier> UpdateAsync(
        int id,
        Supplier supplier,
        CancellationToken cancellationToken = default);
}

public sealed class SupplierService : ISupplierService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ICurrentUser _currentUser;

    public SupplierService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _currentUser = currentUser;
    }

    public async Task<SupplierStats> GetStatsAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var suppliers = dbContext.Suppliers.AsNoTracking();

        var total = await suppliers.CountAsync(cancellationToken);
        var active = await suppliers.CountAsync(
            s => s.Status == SupplierStatus.Active,
            cancellationToken);
        var inactive = await suppliers.CountAsync(
            s => s.Status == SupplierStatus.Inactive,
            cancellationToken);

        return new SupplierStats(total, active, inactive);
    }

    public async Task<SupplierPage> GetPageAsync(
        SupplierListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.Suppliers.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";

            query = query.Where(s =>
                EF.Functions.Like(s.Name, pattern) ||
                EF.Functions.Like(s.ContactPerson, pattern) ||
                EF.Functions.Like(s.ContactNumber, pattern));
        }

        if (filter.Status is not null)
        {
            query = query.Where(s => s.Status == filter.Status);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var suppliers = await query
            .OrderBy(s => s.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var supplierIds = suppliers.Select(s => s.Id).ToList();

        var partCounts = await dbContext.Parts
            .AsNoTracking()
            .Where(p => p.SupplierId != null && supplierIds.Contains(p.SupplierId.Value))
            .GroupBy(p => p.SupplierId!.Value)
            .Select(group => new { SupplierId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.SupplierId, row => row.Count, cancellationToken);

        var items = suppliers
            .Select(supplier => new SupplierListRow(
                supplier,
                partCounts.TryGetValue(supplier.Id, out var count) ? count : 0))
            .ToList();

        return new SupplierPage(items, totalCount, page, pageSize);
    }

    public async Task<Supplier?> GetAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.Suppliers
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
    }

    public async Task<Supplier> CreateAsync(
        Supplier supplier,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(supplier);

        _currentUser.EnsurePermission(Permissions.SuppliersCreate);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var name = NormalizeName(supplier.Name);
        var contactNumber = NormalizeContactNumber(supplier.ContactNumber);

        if (await dbContext.Suppliers.AnyAsync(s => s.Name == name, cancellationToken))
        {
            throw new InvalidOperationException($"A supplier named \"{name}\" already exists.");
        }

        var now = DateTime.UtcNow;

        var entity = new Supplier
        {
            Name = name,
            ContactPerson = NormalizeOptional(supplier.ContactPerson, 70, "Contact person"),
            ContactNumber = contactNumber,
            Email = NormalizeEmail(supplier.Email),
            Address = NormalizeOptional(supplier.Address, 255, "Address"),
            Status = supplier.Status,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.Suppliers.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        return entity;
    }

    public async Task<Supplier> UpdateAsync(
        int id,
        Supplier supplier,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(supplier);

        _currentUser.EnsurePermission(Permissions.SuppliersEdit);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var entity = await dbContext.Suppliers
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("The supplier no longer exists.");

        var name = NormalizeName(supplier.Name);
        var contactNumber = NormalizeContactNumber(supplier.ContactNumber);

        if (await dbContext.Suppliers.AnyAsync(
                s => s.Id != id && s.Name == name, cancellationToken))
        {
            throw new InvalidOperationException($"A supplier named \"{name}\" already exists.");
        }

        entity.Name = name;
        entity.ContactPerson = NormalizeOptional(supplier.ContactPerson, 70, "Contact person");
        entity.ContactNumber = contactNumber;
        entity.Email = NormalizeEmail(supplier.Email);
        entity.Address = NormalizeOptional(supplier.Address, 255, "Address");
        entity.Status = supplier.Status;
        entity.UpdatedAt = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);

        return entity;
    }

    private static string NormalizeName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;

        return trimmed.Length switch
        {
            0 => throw new InvalidOperationException("Enter the supplier name."),
            > 100 => throw new InvalidOperationException(
                "Supplier names cannot be longer than 100 characters."),
            _ => trimmed
        };
    }

    private static string NormalizeContactNumber(string? contactNumber)
    {
        var trimmed = contactNumber?.Trim() ?? string.Empty;

        return trimmed.Length switch
        {
            0 => throw new InvalidOperationException("Enter the contact number."),
            > 15 => throw new InvalidOperationException(
                "Contact numbers cannot be longer than 15 characters."),
            _ => trimmed
        };
    }

    private static string NormalizeOptional(string? value, int maxLength, string fieldName)
    {
        var trimmed = value?.Trim() ?? string.Empty;

        if (trimmed.Length > maxLength)
        {
            throw new InvalidOperationException(
                $"{fieldName} cannot be longer than {maxLength} characters.");
        }

        return trimmed;
    }

    private static string NormalizeEmail(string? email)
    {
        var trimmed = email?.Trim() ?? string.Empty;

        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        if (trimmed.Length > 70)
        {
            throw new InvalidOperationException("Email cannot be longer than 70 characters.");
        }

        if (!trimmed.Contains('@'))
        {
            throw new InvalidOperationException("Enter a valid email address or leave it blank.");
        }

        return trimmed;
    }
}
