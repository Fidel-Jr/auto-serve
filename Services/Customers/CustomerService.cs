using System.Data;
using AutoServe.Data;
using AutoServe.Entities.Customer;
using AutoServe.Entities.Vehicle;
using AutoServe.Services.Auth;
using AutoServe.Services.Documents;
using Microsoft.EntityFrameworkCore;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.Customers;

public sealed record CustomerListFilter(
    string? Search,
    CustomerType? CustomerType,
    PaymentTerms? PaymentTerm,
    CustomerStatus? Status,
    int Page,
    int PageSize);

public sealed record CustomerListStats(int Total, int Individuals, int Companies, int Inactive);

public sealed record CustomerListRow(Customer Customer, int VehicleCount, string? PrimaryContactName);

public sealed record CustomerPage(
    IReadOnlyList<CustomerListRow> Items,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record CustomerProfile(
    Customer Customer,
    IReadOnlyList<CustomerContacts> Contacts,
    IReadOnlyList<Vehicle> Vehicles);

public interface ICustomerService
{
    Task<string> PeekNextCustomerNumberAsync(CancellationToken cancellationToken = default);

    Task<CustomerListStats> GetStatsAsync(CancellationToken cancellationToken = default);

    Task<CustomerPage> GetPageAsync(
        CustomerListFilter filter,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Customer>> SearchAsync(
        string? search,
        int limit = 20,
        CancellationToken cancellationToken = default);

    Task<CustomerProfile?> GetDetailAsync(
        int id,
        CancellationToken cancellationToken = default);

    Task<Customer> CreateAsync(
        Customer customer,
        IReadOnlyList<CustomerContacts> contacts,
        int branchId,
        CancellationToken cancellationToken = default);

    Task<Customer> UpdateAsync(
        int id,
        Customer customer,
        IReadOnlyList<CustomerContacts> contacts,
        CancellationToken cancellationToken = default);
}

public sealed class CustomerService : ICustomerService
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly IDocumentNumberService _documentNumbers;
    private readonly ICurrentUser _currentUser;

    public CustomerService(
        IDbContextFactory<AppDbContext> dbContextFactory,
        IDocumentNumberService documentNumbers,
        ICurrentUser currentUser)
    {
        _dbContextFactory = dbContextFactory;
        _documentNumbers = documentNumbers;
        _currentUser = currentUser;
    }

    public Task<string> PeekNextCustomerNumberAsync(CancellationToken cancellationToken = default) =>
        _documentNumbers.PeekNextAsync(DocumentTypes.Customer, cancellationToken);

    public async Task<CustomerListStats> GetStatsAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var customers = dbContext.Customers.AsNoTracking();

        var total = await customers.CountAsync(cancellationToken);
        var individuals = await customers.CountAsync(
            c => c.CustomerType == CustomerType.Individual, cancellationToken);
        var companies = await customers.CountAsync(
            c => c.CustomerType == CustomerType.Company, cancellationToken);
        var inactive = await customers.CountAsync(
            c => c.Status == CustomerStatus.Inactive, cancellationToken);

        return new CustomerListStats(total, individuals, companies, inactive);
    }

    public async Task<CustomerPage> GetPageAsync(
        CustomerListFilter filter,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.Customers
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";

            query = query.Where(c =>
                EF.Functions.Like(c.Name, pattern) ||
                EF.Functions.Like(c.CustomerNo, pattern) ||
                EF.Functions.Like(c.ContactNumber, pattern));
        }

        if (filter.CustomerType is not null)
        {
            query = query.Where(c => c.CustomerType == filter.CustomerType);
        }

        if (filter.PaymentTerm is not null)
        {
            query = query.Where(c => c.PaymentTerm == filter.PaymentTerm);
        }

        if (filter.Status is not null)
        {
            query = query.Where(c => c.Status == filter.Status);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var customers = await query
            .OrderBy(c => c.CustomerNo)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var ids = customers.Select(c => c.Id).ToList();

        var vehicleCounts = ids.Count == 0
            ? new Dictionary<int, int>()
            : await dbContext.Vehicles
                .AsNoTracking()
                .Where(v => ids.Contains(v.CustomerId))
                .GroupBy(v => v.CustomerId)
                .Select(group => new { CustomerId = group.Key, Count = group.Count() })
                .ToDictionaryAsync(row => row.CustomerId, row => row.Count, cancellationToken);

        var contacts = ids.Count == 0
            ? new Dictionary<int, string>()
            : (await dbContext.CustomerContacts
                .AsNoTracking()
                .Where(c => ids.Contains(c.CustomerId))
                .OrderByDescending(c => c.IsPrimary)
                .ThenBy(c => c.Id)
                .Select(c => new { c.CustomerId, c.FullName })
                .ToListAsync(cancellationToken))
                .GroupBy(c => c.CustomerId)
                .ToDictionary(
                    group => group.Key,
                    group => group.First().FullName);

        var items = customers
            .Select(customer => new CustomerListRow(
                customer,
                vehicleCounts.TryGetValue(customer.Id, out var count) ? count : 0,
                contacts.TryGetValue(customer.Id, out var contact) ? contact : null))
            .ToList();

        return new CustomerPage(items, totalCount, page, pageSize);
    }

    public async Task<IReadOnlyList<Customer>> SearchAsync(
        string? search,
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        var take = Math.Clamp(limit, 1, 50);

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.Customers
            .AsNoTracking()
            .Where(c => c.Status == CustomerStatus.Active);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";

            query = query.Where(c =>
                EF.Functions.Like(c.Name, pattern) ||
                EF.Functions.Like(c.CustomerNo, pattern) ||
                EF.Functions.Like(c.ContactNumber, pattern));
        }

        return await query
            .OrderBy(c => c.Name)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<CustomerProfile?> GetDetailAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var customer = await dbContext.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        if (customer is null)
        {
            return null;
        }

        var contacts = await dbContext.CustomerContacts
            .AsNoTracking()
            .Where(c => c.CustomerId == id)
            .OrderByDescending(c => c.IsPrimary)
            .ThenBy(c => c.Id)
            .ToListAsync(cancellationToken);

        var vehicles = await dbContext.Vehicles
            .AsNoTracking()
            .Where(v => v.CustomerId == id)
            .OrderBy(v => v.VehicleNo)
            .ToListAsync(cancellationToken);

        return new CustomerProfile(customer, contacts, vehicles);
    }

    public async Task<Customer> UpdateAsync(
        int id,
        Customer customer,
        IReadOnlyList<CustomerContacts> contacts,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(customer);
        ArgumentNullException.ThrowIfNull(contacts);

        _currentUser.EnsurePermission(Permissions.CustomersEdit);

        if (id <= 0)
        {
            throw new InvalidOperationException("A valid customer is required.");
        }

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var entity = await dbContext.Customers
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("The customer no longer exists.");

        var now = DateTime.UtcNow;

        entity.CustomerType = customer.CustomerType;
        entity.Name = customer.Name?.Trim() ?? string.Empty;
        entity.ContactNumber = customer.ContactNumber?.Trim() ?? string.Empty;
        entity.Email = customer.Email?.Trim() ?? string.Empty;
        entity.Address = customer.Address?.Trim() ?? string.Empty;
        entity.PaymentTerm = customer.PaymentTerm;
        entity.Note = customer.Note?.Trim() ?? string.Empty;
        entity.Status = customer.Status;
        entity.UpdatedAt = now;

        var existingContacts = await dbContext.CustomerContacts
            .Where(c => c.CustomerId == id)
            .ToListAsync(cancellationToken);

        var keptIds = new HashSet<int>();

        foreach (var contact in contacts)
        {
            CustomerContacts target;

            if (contact.Id > 0 &&
                existingContacts.FirstOrDefault(c => c.Id == contact.Id) is { } existing)
            {
                target = existing;
                keptIds.Add(existing.Id);
            }
            else
            {
                target = new CustomerContacts
                {
                    CustomerId = id,
                    CreatedAt = now
                };

                dbContext.CustomerContacts.Add(target);
            }

            target.FullName = contact.FullName?.Trim() ?? string.Empty;
            target.Position = contact.Position?.Trim() ?? string.Empty;
            target.ContactNumber = contact.ContactNumber?.Trim() ?? string.Empty;
            target.Email = contact.Email?.Trim() ?? string.Empty;
            target.CanApproveRepairs = contact.CanApproveRepairs;
            target.IsPrimary = contact.IsPrimary;
            target.UpdatedAt = now;
        }

        foreach (var stale in existingContacts.Where(c => !keptIds.Contains(c.Id)))
        {
            stale.IsDeleted = true;
            stale.UpdatedAt = now;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return entity;
    }

    public Task<Customer> CreateAsync(
        Customer customer,
        IReadOnlyList<CustomerContacts> contacts,
        int branchId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(customer);
        ArgumentNullException.ThrowIfNull(contacts);

        _currentUser.EnsurePermission(Permissions.CustomersCreate);

        if (branchId <= 0)
        {
            throw new InvalidOperationException("The current user has no branch assigned.");
        }

        return _documentNumbers.ExecuteWithRetryAsync(
            () => CreateOnceAsync(customer, contacts, branchId, cancellationToken),
            cancellationToken);
    }

    private async Task<Customer> CreateOnceAsync(
        Customer customer,
        IReadOnlyList<CustomerContacts> contacts,
        int branchId,
        CancellationToken cancellationToken)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database
            .BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var now = DateTime.UtcNow;

        var entity = new Customer
        {
            CustomerType = customer.CustomerType,
            Name = customer.Name ?? string.Empty,
            ContactNumber = customer.ContactNumber ?? string.Empty,
            Email = customer.Email ?? string.Empty,
            Address = customer.Address ?? string.Empty,
            PaymentTerm = customer.PaymentTerm,
            Note = customer.Note ?? string.Empty,
            Status = customer.Status,
            CreatedAt = now,
            UpdatedAt = now,
            CustomerNo = await _documentNumbers.NextAsync(
                dbContext, DocumentTypes.Customer, branchId, cancellationToken)
        };

        dbContext.Customers.Add(entity);
        await dbContext.SaveChangesAsync(cancellationToken);

        if (contacts.Count > 0)
        {
            var contactEntities = contacts.Select(contact => new CustomerContacts
            {
                CustomerId = entity.Id,
                FullName = contact.FullName ?? string.Empty,
                Position = contact.Position ?? string.Empty,
                ContactNumber = contact.ContactNumber ?? string.Empty,
                Email = contact.Email ?? string.Empty,
                CanApproveRepairs = contact.CanApproveRepairs,
                IsPrimary = contact.IsPrimary,
                CreatedAt = now,
                UpdatedAt = now
            }).ToList();

            dbContext.CustomerContacts.AddRange(contactEntities);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return entity;
    }
}
