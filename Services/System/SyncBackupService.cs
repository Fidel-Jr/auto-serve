using System.Text.Json;
using System.Text.Json.Serialization;
using AutoServe.Data;
using AutoServe.Entities.System;
using AutoServe.Services.Auth;
using Dotmim.Sync;
using Dotmim.Sync.Enumerations;
using Dotmim.Sync.SqlServer;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Services.System;

public sealed record SyncStatusSummary(
    bool PrimaryConnected,
    string PrimaryDatabase,
    bool CloudConfigured,
    bool CloudConnected,
    string CloudServer,
    int TotalBranches,
    int TotalCustomers,
    int TotalRepairOrders,
    int TotalInvoices,
    int TotalParts,
    DateTime? LastSyncedAt,
    DateTime? LastBackupAt);

public sealed record SyncLogRow(
    int Id,
    DateTime SyncedAt,
    string Status,
    int RecordsSynced,
    string TargetServer,
    string? Notes);

public sealed record BackupLogRow(
    int Id,
    DateTime CreatedAt,
    string FileName,
    long FileSizeBytes,
    string Status,
    string? Notes);

public sealed record TableComparisonRow(
    string TableName,
    int LocalCount,
    int? CloudCount,
    string Status);

public interface ISyncBackupService
{
    Task<SyncStatusSummary> GetStatusAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SyncLogRow>> GetSyncHistoryAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<BackupLogRow>> GetBackupHistoryAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TableComparisonRow>> GetTableComparisonAsync(CancellationToken cancellationToken = default);
    Task<SyncLogRow> SyncNowAsync(CancellationToken cancellationToken = default);
    Task<SyncLogRow?> TryAutoSyncAsync(CancellationToken cancellationToken = default);
    Task<BackupLogRow> CreateBackupAsync(CancellationToken cancellationToken = default);
    Task<byte[]> ReadBackupFileAsync(string fileName, CancellationToken cancellationToken = default);
}

public sealed class SyncBackupService : ISyncBackupService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly IConfiguration _configuration;
    private readonly ICurrentUser _currentUser;

    private static readonly string BackupFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AutoServe",
        "Backups");

    public SyncBackupService(
        IDbContextFactory<AppDbContext> dbFactory,
        IConfiguration configuration,
        ICurrentUser currentUser)
    {
        _dbFactory = dbFactory;
        _configuration = configuration;
        _currentUser = currentUser;
    }

    public async Task<SyncStatusSummary> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.AuditLogView);

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var primaryConnected = await db.Database.CanConnectAsync(cancellationToken);
        var primaryDb = db.Database.GetDbConnection().Database;

        var cloudConnStr = _configuration.GetConnectionString("CloudConnection");
        var cloudConfigured = !string.IsNullOrWhiteSpace(cloudConnStr);
        var cloudConnected = false;
        var cloudServer = "Not configured";

        if (cloudConfigured)
        {
            try
            {
                var builder = new SqlConnectionStringBuilder(cloudConnStr);
                cloudServer = string.IsNullOrWhiteSpace(builder.DataSource) ? "Configured" : builder.DataSource;
                await using var conn = new SqlConnection(cloudConnStr);
                await conn.OpenAsync(cancellationToken);
                cloudConnected = true;
            }
            catch
            {
                cloudConnected = false;
            }
        }

        var branches = await db.Branches.CountAsync(b => !b.IsDeleted, cancellationToken);
        var customers = await db.Customers.CountAsync(c => !c.IsDeleted, cancellationToken);
        var repairOrders = await db.RepairOrders.CountAsync(r => !r.IsDeleted, cancellationToken);
        var invoices = await db.Invoices.CountAsync(i => !i.IsDeleted, cancellationToken);
        var parts = await db.Parts.CountAsync(p => !p.IsDeleted, cancellationToken);

        var lastSync = await db.SyncLogs
            .AsNoTracking()
            .OrderByDescending(s => s.SyncedAt)
            .Select(s => (DateTime?)s.SyncedAt)
            .FirstOrDefaultAsync(cancellationToken);

        var lastBackup = await db.BackupLogs
            .AsNoTracking()
            .OrderByDescending(b => b.CreatedAt)
            .Select(b => (DateTime?)b.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        return new SyncStatusSummary(
            primaryConnected,
            primaryDb,
            cloudConfigured,
            cloudConnected,
            cloudServer,
            branches,
            customers,
            repairOrders,
            invoices,
            parts,
            lastSync,
            lastBackup);
    }

    public async Task<IReadOnlyList<SyncLogRow>> GetSyncHistoryAsync(CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.AuditLogView);

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.SyncLogs
            .AsNoTracking()
            .OrderByDescending(s => s.SyncedAt)
            .Take(20)
            .Select(s => new SyncLogRow(s.Id, s.SyncedAt, s.Status, s.RecordsSynced, s.TargetServer, s.Notes))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BackupLogRow>> GetBackupHistoryAsync(CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.AuditLogView);

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.BackupLogs
            .AsNoTracking()
            .OrderByDescending(b => b.CreatedAt)
            .Take(20)
            .Select(b => new BackupLogRow(b.Id, b.CreatedAt, b.FileName, b.FileSizeBytes, b.Status, b.Notes))
            .ToListAsync(cancellationToken);
    }

    private static readonly string[] SyncedTables =
    [
        "Roles", "Users", "Permissions", "RolePermissions",
        "Branches", "Customers", "CustomerContacts", "DocumentSequences",
        "Vehicles", "Technicians", "ServiceCategories", "Services",
        "Suppliers", "PartCategories", "Parts", "PartStocks", "StockMovements",
        "PurchaseOrders", "PurchaseOrderItems",
        "RepairOrders", "RepairOrderStatusHistory", "Diagnoses", "Estimates",
        "EstimateApprovals", "RepairOrderLabor", "RepairOrderParts",
        "ApprovalRequests", "AuditLogs",
        "Invoices", "InvoiceItems", "Payments", "RefundsVoids",
        "PosTransactions", "PosTransactionItems"
    ];

    public async Task<IReadOnlyList<TableComparisonRow>> GetTableComparisonAsync(CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.AuditLogView);

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var localConnStr = db.Database.GetConnectionString()
            ?? _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection is not configured.");

        var cloudConnStr = _configuration.GetConnectionString("CloudConnection");
        SqlConnection? cloudConn = null;
        if (!string.IsNullOrWhiteSpace(cloudConnStr))
        {
            try
            {
                cloudConn = new SqlConnection(cloudConnStr);
                await cloudConn.OpenAsync(cancellationToken);
            }
            catch
            {
                if (cloudConn is not null)
                {
                    await cloudConn.DisposeAsync();
                }
                cloudConn = null;
            }
        }

        await using var localConn = new SqlConnection(localConnStr);
        await localConn.OpenAsync(cancellationToken);

        var rows = new List<TableComparisonRow>(SyncedTables.Length);
        try
        {
            foreach (var table in SyncedTables)
            {
                var localCount = await GetTableCountAsync(localConn, table, cancellationToken);
                int? cloudCount = cloudConn is not null
                    ? await GetTableCountAsync(cloudConn, table, cancellationToken)
                    : null;

                var status = cloudCount switch
                {
                    null => "Cloud Offline",
                    _ when cloudCount.Value == localCount => "In Sync",
                    _ => "Out of Sync"
                };

                rows.Add(new TableComparisonRow(table, localCount, cloudCount, status));
            }
        }
        finally
        {
            if (cloudConn is not null)
            {
                await cloudConn.DisposeAsync();
            }
        }

        return rows;
    }

    private static async Task<int> GetTableCountAsync(SqlConnection conn, string tableName, CancellationToken cancellationToken)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM [{tableName}]";
        var result = await cmd.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(result);
    }

    public async Task<SyncLogRow> SyncNowAsync(CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.AuditLogView);
        return await ExecuteSyncAsync(_currentUser.UserId, cancellationToken);
    }

    public async Task<SyncLogRow?> TryAutoSyncAsync(CancellationToken cancellationToken = default)
    {
        var cloudConnStr = _configuration.GetConnectionString("CloudConnection");
        if (string.IsNullOrWhiteSpace(cloudConnStr))
        {
            return null;
        }

        return await ExecuteSyncAsync(triggeredByUserId: null, cancellationToken);
    }

    private async Task<SyncLogRow> ExecuteSyncAsync(int? triggeredByUserId, CancellationToken cancellationToken)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var localConnStr = db.Database.GetConnectionString()
            ?? _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection is not configured.");

        var cloudConnStr = _configuration.GetConnectionString("CloudConnection");
        var status = "Completed";
        var targetServer = db.Database.GetDbConnection().DataSource;
        var recordsSynced = 0;
        string notes;

        if (string.IsNullOrWhiteSpace(cloudConnStr))
        {
            status = "Failed";
            notes = "CloudConnection is not configured in appsettings.json.";
        }
        else
        {
            try
            {
                var builder = new SqlConnectionStringBuilder(cloudConnStr);
                targetServer = builder.DataSource;

                var serverProvider = new SqlSyncProvider(cloudConnStr);
                var clientProvider = new SqlSyncProvider(localConnStr);
                var options = new SyncOptions
                {
                    ConflictResolutionPolicy = ConflictResolutionPolicy.ServerWins,
                    DisableConstraintsOnApplyChanges = true
                };
                var setup = new SyncSetup(SyncedTables);
                var agent = new SyncAgent(clientProvider, serverProvider, options);

                var result = await agent.SynchronizeAsync("DefaultScope", setup, SyncType.Normal, parameters: null, progress: null, cancellationToken: cancellationToken);
                recordsSynced = result.TotalChangesAppliedOnClient + result.TotalChangesAppliedOnServer;
                notes = $"Two-way sync completed with {targetServer} (Pulled: {result.TotalChangesAppliedOnClient}, Pushed: {result.TotalChangesAppliedOnServer}).";
            }
            catch (Exception ex)
            {
                status = "Failed";
                notes = $"Sync failed: {ex.Message}";
            }
        }

        var log = new SyncLog
        {
            SyncedAt = DateTime.UtcNow,
            Status = status,
            RecordsSynced = recordsSynced,
            TargetServer = targetServer,
            Notes = notes,
            TriggeredByUserId = triggeredByUserId
        };

        db.SyncLogs.Add(log);
        await db.SaveChangesAsync(cancellationToken);

        return new SyncLogRow(log.Id, log.SyncedAt, log.Status, log.RecordsSynced, log.TargetServer, log.Notes);
    }

    public async Task<BackupLogRow> CreateBackupAsync(CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.AuditLogView);

        Directory.CreateDirectory(BackupFolder);
        var fileName = $"autoserve_backup_{DateTime.Now:yyyyMMdd_HHmmss}.json";
        var fullPath = Path.Combine(BackupFolder, fileName);

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);

        var snapshot = new
        {
            ExportedAtUtc = DateTime.UtcNow,
            Roles = await db.Roles.AsNoTracking().ToListAsync(cancellationToken),
            Users = await db.Users.AsNoTracking().ToListAsync(cancellationToken),
            Permissions = await db.Permissions.AsNoTracking().ToListAsync(cancellationToken),
            RolePermissions = await db.RolePermissions.AsNoTracking().ToListAsync(cancellationToken),
            Branches = await db.Branches.AsNoTracking().ToListAsync(cancellationToken),
            Customers = await db.Customers.AsNoTracking().ToListAsync(cancellationToken),
            CustomerContacts = await db.CustomerContacts.AsNoTracking().ToListAsync(cancellationToken),
            DocumentSequences = await db.DocumentSequences.AsNoTracking().ToListAsync(cancellationToken),
            Vehicles = await db.Vehicles.AsNoTracking().ToListAsync(cancellationToken),
            Technicians = await db.Technicians.AsNoTracking().ToListAsync(cancellationToken),
            ServiceCategories = await db.ServiceCategories.AsNoTracking().ToListAsync(cancellationToken),
            Services = await db.Services.AsNoTracking().ToListAsync(cancellationToken),
            Suppliers = await db.Suppliers.AsNoTracking().ToListAsync(cancellationToken),
            PartCategories = await db.PartCategories.AsNoTracking().ToListAsync(cancellationToken),
            Parts = await db.Parts.AsNoTracking().ToListAsync(cancellationToken),
            PartStocks = await db.PartStocks.AsNoTracking().ToListAsync(cancellationToken),
            StockMovements = await db.StockMovements.AsNoTracking().ToListAsync(cancellationToken),
            PurchaseOrders = await db.PurchaseOrders.AsNoTracking().ToListAsync(cancellationToken),
            PurchaseOrderItems = await db.PurchaseOrderItems.AsNoTracking().ToListAsync(cancellationToken),
            RepairOrders = await db.RepairOrders.AsNoTracking().ToListAsync(cancellationToken),
            RepairOrderStatusHistory = await db.RepairOrderStatusHistory.AsNoTracking().ToListAsync(cancellationToken),
            Diagnoses = await db.Diagnoses.AsNoTracking().ToListAsync(cancellationToken),
            Estimates = await db.Estimates.AsNoTracking().ToListAsync(cancellationToken),
            EstimateApprovals = await db.EstimateApprovals.AsNoTracking().ToListAsync(cancellationToken),
            RepairOrderLabor = await db.RepairOrderLabor.AsNoTracking().ToListAsync(cancellationToken),
            RepairOrderParts = await db.RepairOrderParts.AsNoTracking().ToListAsync(cancellationToken),
            ApprovalRequests = await db.ApprovalRequests.AsNoTracking().ToListAsync(cancellationToken),
            AuditLogs = await db.AuditLogs.AsNoTracking().ToListAsync(cancellationToken),
            Invoices = await db.Invoices.AsNoTracking().ToListAsync(cancellationToken),
            InvoiceItems = await db.InvoiceItems.AsNoTracking().ToListAsync(cancellationToken),
            Payments = await db.Payments.AsNoTracking().ToListAsync(cancellationToken),
            RefundsVoids = await db.RefundVoids.AsNoTracking().ToListAsync(cancellationToken),
            PosTransactions = await db.PosTransactions.AsNoTracking().ToListAsync(cancellationToken),
            PosTransactionItems = await db.PosTransactionItems.AsNoTracking().ToListAsync(cancellationToken)
        };

        var json = JsonSerializer.Serialize(snapshot, new JsonSerializerOptions
        {
            WriteIndented = true,
            ReferenceHandler = ReferenceHandler.IgnoreCycles
        });
        await File.WriteAllTextAsync(fullPath, json, cancellationToken);
        var fileInfo = new FileInfo(fullPath);

        var log = new BackupLog
        {
            CreatedAt = DateTime.UtcNow,
            FileName = fileName,
            FileSizeBytes = fileInfo.Length,
            Status = "Completed",
            Notes = $"Saved to {BackupFolder}",
            TriggeredByUserId = _currentUser.UserId
        };

        db.BackupLogs.Add(log);
        await db.SaveChangesAsync(cancellationToken);

        return new BackupLogRow(log.Id, log.CreatedAt, log.FileName, log.FileSizeBytes, log.Status, log.Notes);
    }

    public async Task<byte[]> ReadBackupFileAsync(string fileName, CancellationToken cancellationToken = default)
    {
        _currentUser.EnsurePermission(Permissions.AuditLogView);

        var safeName = Path.GetFileName(fileName);
        var fullPath = Path.Combine(BackupFolder, safeName);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("Backup file not found on disk.", safeName);
        }

        return await File.ReadAllBytesAsync(fullPath, cancellationToken);
    }
}
