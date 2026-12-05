using System.Data;
using AutoServe.Data;
using AutoServe.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AutoServe.Services.Documents;

public static class DocumentTypes
{
    public const string Customer = "Customer";
    public const string Vehicle = "Vehicle";
    public const string Technician = "Technician";
    public const string Service = "Service";
    public const string Part = "Part";
    public const string Estimate = "Estimate";
    public const string RepairOrder = "RepairOrder";
    public const string PurchaseOrder = "PurchaseOrder";
    public const string Invoice = "Invoice";
    public const string Receipt = "Receipt";
    public const string PosTransaction = "PosTransaction";
}

public interface IDocumentNumberService
{
    Task<string> PeekNextAsync(string documentType, CancellationToken cancellationToken = default);

    Task<string> NextAsync(
        AppDbContext dbContext,
        string documentType,
        int branchId,
        CancellationToken cancellationToken = default);

    Task<T> ExecuteWithRetryAsync<T>(
        Func<Task<T>> operation,
        CancellationToken cancellationToken = default);
}

public sealed class DocumentNumberService : IDocumentNumberService
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(75);

    private static readonly IReadOnlyDictionary<string, (string Prefix, int Padding)> Formats =
        new Dictionary<string, (string Prefix, int Padding)>(StringComparer.OrdinalIgnoreCase)
        {
            [DocumentTypes.Customer] = ("CUST", 4),
            [DocumentTypes.Vehicle] = ("VEH", 4),
            [DocumentTypes.Technician] = ("TECH", 4),
            [DocumentTypes.Service] = ("SVC", 4),
            [DocumentTypes.Part] = ("PRT-", 4),
            [DocumentTypes.Estimate] = ("EST-", 4),
            [DocumentTypes.RepairOrder] = ("RO", 4),
            [DocumentTypes.PurchaseOrder] = ("PO", 4),
            [DocumentTypes.Invoice] = ("INV-", 4),
            [DocumentTypes.Receipt] = ("OR-", 4),
            [DocumentTypes.PosTransaction] = ("POS", 4)
        };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;

    public DocumentNumberService(IDbContextFactory<AppDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<string> PeekNextAsync(
        string documentType,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var sequence = await dbContext.DocumentSequences
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.DocumentType == documentType, cancellationToken);

        var format = ResolveFormat(documentType);
        var prefix = string.IsNullOrWhiteSpace(sequence?.Prefix) ? format.Prefix : sequence.Prefix;
        var padding = sequence?.Padding > 0 ? sequence.Padding : format.Padding;

        return Format(prefix, (sequence?.LastNumber ?? 0) + 1, padding);
    }

    public async Task<string> NextAsync(
        AppDbContext dbContext,
        string documentType,
        int branchId,
        CancellationToken cancellationToken = default)
    {
        if (branchId <= 0)
        {
            throw new InvalidOperationException("The current user has no branch assigned.");
        }

        var isBranchScoped = documentType is DocumentTypes.RepairOrder
            or DocumentTypes.PurchaseOrder
            or DocumentTypes.Invoice
            or DocumentTypes.Receipt
            or DocumentTypes.PosTransaction;

        var sequence = isBranchScoped
            ? await dbContext.DocumentSequences
                .FirstOrDefaultAsync(
                    d => d.DocumentType == documentType && d.BranchId == branchId,
                    cancellationToken)
            : await dbContext.DocumentSequences
                .FirstOrDefaultAsync(
                    d => d.DocumentType == documentType,
                    cancellationToken);

        if (sequence is null)
        {
            var format = ResolveFormat(documentType);
            var prefix = format.Prefix;

            if (isBranchScoped)
            {
                var branchCode = await dbContext.Branches
                    .AsNoTracking()
                    .Where(b => b.Id == branchId)
                    .Select(b => b.BranchCode)
                    .FirstOrDefaultAsync(cancellationToken);

                if (!string.IsNullOrWhiteSpace(branchCode))
                {
                    var code = branchCode.Trim().ToUpperInvariant();
                    if (code.Length > 6)
                    {
                        code = code[..6];
                    }

                    var basePrefix = prefix.TrimEnd('-');
                    prefix = $"{basePrefix}-{code}-";
                }
            }

            sequence = new DocumentSequence
            {
                BranchId = branchId,
                DocumentType = documentType,
                Prefix = prefix,
                LastNumber = 0,
                Padding = format.Padding
            };

            dbContext.DocumentSequences.Add(sequence);
        }

        sequence.LastNumber += 1;
        sequence.UpdatedAt = DateTime.UtcNow;

        return Format(sequence.Prefix, sequence.LastNumber, sequence.Padding);
    }

    public async Task<T> ExecuteWithRetryAsync<T>(
        Func<Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (Exception exception) when (attempt < MaxAttempts && IsRetryable(exception))
            {
                await Task.Delay(RetryDelay, cancellationToken);
            }
        }
    }

    private static bool IsRetryable(Exception exception) => exception switch
    {
        DbUpdateConcurrencyException => true,
        DbUpdateException updateException => updateException.InnerException is SqlException sqlException
            && IsRetryableSqlError(sqlException),
        SqlException sqlException => IsRetryableSqlError(sqlException),
        _ => false
    };

    private static bool IsRetryableSqlError(SqlException exception) =>
        exception.Number is 1205 or 2601 or 2627;

    private static (string Prefix, int Padding) ResolveFormat(string documentType) =>
        Formats.TryGetValue(documentType, out var format)
            ? format
            : throw new ArgumentOutOfRangeException(
                nameof(documentType), documentType, "No number format is configured for this document type.");

    private static string Format(string? prefix, int number, int padding) =>
        $"{prefix}{number.ToString().PadLeft(padding > 0 ? padding : 4, '0')}";
}
