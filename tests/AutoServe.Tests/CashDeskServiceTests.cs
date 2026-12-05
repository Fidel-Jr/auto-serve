using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Billing;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.Billing;
using AutoServe.Services.Dashboard;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using Microsoft.EntityFrameworkCore;

namespace AutoServe.Tests;

public sealed class CashDeskServiceTests
{
    [Fact]
    public async Task GetCashDesk_AggregatesBranchCollectionsAndBalances()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(
            db,
            repairOrderStatus: RepairOrderStatus.Completed);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var now = DateTime.UtcNow;

        // Pay now invoices (DueDate == null).
        var payNowUnpaid = await AddInvoiceAsync(
            db, seed, "INV-PN-1", today, null, InvoicePaymentStatus.Unpaid, 1000m, 0m, 1000m);
        var payNowPartial = await AddInvoiceAsync(
            db, seed, "INV-PN-2", today, null, InvoicePaymentStatus.PartiallyPaid, 500m, 200m, 300m);
        // Dated but due on the issue date is still "pay now", not overdue.
        var payNowDated = await AddInvoiceAsync(
            db, seed, "INV-PN-3", today, today, InvoicePaymentStatus.Unpaid, 250m, 0m, 250m);

        // On-account invoices (DueDate set).
        var overdueInvoice = await AddInvoiceAsync(
            db, seed, "INV-OA-1", today.AddDays(-20), today.AddDays(-5),
            InvoicePaymentStatus.Unpaid, 800m, 0m, 800m);
        var upcomingInvoice = await AddInvoiceAsync(
            db, seed, "INV-OA-2", today.AddDays(-8), today.AddDays(7),
            InvoicePaymentStatus.Unpaid, 400m, 0m, 400m);

        // Voided invoice must be excluded from every total.
        var voidedInvoice = await AddInvoiceAsync(
            db, seed, "INV-VOID", today, null, InvoicePaymentStatus.Voided, 0m, 0m, 0m);

        // Payments received today.
        await AddPaymentAsync(db, seed, "OR-1", payNowPartial.Id, 300m, PaymentMethod.Cash, now);
        await AddPaymentAsync(db, seed, "OR-2", payNowPartial.Id, 150m, PaymentMethod.GCash, now);
        await AddPaymentAsync(db, seed, "OR-3", payNowUnpaid.Id, 50m, PaymentMethod.Card, now);
        await AddPaymentAsync(db, seed, "OR-VOID", voidedInvoice.Id, 999m, PaymentMethod.Cash, now);
        await AddPaymentAsync(db, seed, "OR-OLD", payNowUnpaid.Id, 70m, PaymentMethod.Cash, now.AddDays(-1));

        // Pending requests from this cashier.
        await AddApprovalAsync(
            db, seed, ApprovalRequestTypes.VoidInvoice, ApprovalReferenceTypes.Invoice,
            payNowUnpaid.Id, seed.User.Id);
        await AddApprovalAsync(
            db, seed, ApprovalRequestTypes.POSDiscount, ApprovalReferenceTypes.PosTransaction,
            0, seed.User.Id);
        await db.SaveChangesAsync();

        var service = new CashDeskService(database.CreateFactory(), Seed.CurrentUser(seed, RoleNames.Cashier));

        var dashboard = await service.GetCashDeskAsync();

        Assert.Equal(seed.Branch.Name, dashboard.BranchName);
        Assert.Equal(500m, dashboard.Collected.Total);
        Assert.Equal(3, dashboard.Collected.Count);
        Assert.Equal(300m, dashboard.Collected.Cash);
        Assert.Equal(150m, dashboard.Collected.GCash);
        Assert.Equal(50m, dashboard.Collected.Card);

        Assert.Equal(1, dashboard.ReadyCount);
        Assert.Equal(seed.RepairOrder.RoNumber, dashboard.ReadyOrders[0].RoNumber);

        Assert.Equal(1550m, dashboard.WaitingBalance);
        Assert.Equal(3, dashboard.WaitingCount);
        Assert.Contains(dashboard.WaitingInvoices, row => row.InvoiceId == payNowDated.Id);

        Assert.Equal(800m, dashboard.OverdueBalance);
        Assert.Equal(1, dashboard.OverdueCount);

        // Dated-but-due-today also counts as a company follow-up (due within 14 days).
        Assert.Equal(3, dashboard.CompanyFollowUps.Count);
        Assert.Contains(dashboard.CompanyFollowUps, row => row.InvoiceId == overdueInvoice.Id && row.IsOverdue);
        Assert.Contains(dashboard.CompanyFollowUps, row => row.InvoiceId == upcomingInvoice.Id && !row.IsOverdue);
        Assert.Contains(dashboard.CompanyFollowUps, row => row.InvoiceId == payNowDated.Id && !row.IsOverdue);

        Assert.Equal(2, dashboard.MyRequests.Count);
        Assert.Contains(dashboard.MyRequests, row => row.Type == "Void invoice" && row.Reference == "INV-PN-1");
        Assert.Contains(dashboard.MyRequests, row => row.Type == "POS discount" && row.Status == "Waiting");

        Assert.Equal(3, dashboard.TodayPayments.Count);
        Assert.DoesNotContain(dashboard.TodayPayments, row => row.DocumentNo == "OR-VOID");
        Assert.DoesNotContain(dashboard.TodayPayments, row => row.DocumentNo == "OR-OLD");
    }

    [Fact]
    public async Task GetCashDesk_ScopesEverythingToTheCurrentBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db, repairOrderStatus: RepairOrderStatus.Completed);
        var otherBranch = await Seed.CreateCoreAsync(db, branchCode: "OTHER");

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var now = DateTime.UtcNow;

        var mine = await AddInvoiceAsync(
            db, seed, "INV-MINE", today, null, InvoicePaymentStatus.Unpaid, 100m, 0m, 100m);
        var theirs = await AddInvoiceAsync(
            db, otherBranch, "INV-THEIRS", today, null, InvoicePaymentStatus.Unpaid, 900m, 0m, 900m);

        await AddPaymentAsync(db, seed, "OR-MINE", mine.Id, 100m, PaymentMethod.Cash, now);
        await AddPaymentAsync(db, otherBranch, "OR-THEIRS", theirs.Id, 900m, PaymentMethod.Cash, now);
        await db.SaveChangesAsync();

        var service = new CashDeskService(database.CreateFactory(), Seed.CurrentUser(seed, RoleNames.Cashier));

        var dashboard = await service.GetCashDeskAsync();

        Assert.Equal(100m, dashboard.Collected.Total);
        Assert.Equal(1, dashboard.Collected.Count);
        Assert.Equal(100m, dashboard.WaitingBalance);
        Assert.Single(dashboard.TodayPayments);
        Assert.Equal("OR-MINE", dashboard.TodayPayments[0].DocumentNo);
    }

    [Fact]
    public async Task GetCashDesk_RejectsRolesOtherThanCashierAndManager()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);

        var service = new CashDeskService(
            database.CreateFactory(),
            Seed.CurrentUser(seed, RoleNames.ServiceAdvisor));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetCashDeskAsync());
    }

    private static async Task<Invoice> AddInvoiceAsync(
        AppDbContext db,
        SeedData seed,
        string invoiceNo,
        DateOnly invoiceDate,
        DateOnly? dueDate,
        InvoicePaymentStatus status,
        decimal total,
        decimal amountPaid,
        decimal balance)
    {
        var invoice = new Invoice
        {
            BranchId = seed.Branch.Id,
            InvoiceNo = invoiceNo,
            CustomerId = seed.Customer.Id,
            IssuedBy = seed.User.Id,
            InvoiceDate = invoiceDate,
            DueDate = dueDate,
            BillingType = InvoicePolicy.BillingTypeRepairOrder,
            VatRate = 12m,
            TotalAmount = total,
            AmountPaid = amountPaid,
            Balance = balance,
            PaymentStatus = (int)status
        };

        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();
        return invoice;
    }

    private static async Task AddPaymentAsync(
        AppDbContext db,
        SeedData seed,
        string paymentNo,
        int invoiceId,
        decimal amount,
        PaymentMethod method,
        DateTime paidAt)
    {
        db.Payments.Add(new Payment
        {
            PaymentNo = paymentNo,
            InvoiceId = invoiceId,
            Amount = amount,
            PaymentMethod = (int)method,
            ReceivedBy = seed.User.Id,
            PaidAt = paidAt,
            Status = PaymentPolicy.PostedStatus
        });

        await db.SaveChangesAsync();
    }

    private static async Task AddApprovalAsync(
        AppDbContext db,
        SeedData seed,
        int requestType,
        int referenceType,
        int referenceId,
        int requestedBy)
    {
        db.ApprovalRequests.Add(new ApprovalRequest
        {
            BranchId = seed.Branch.Id,
            RequestType = requestType,
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            Amount = 0m,
            Reason = "Test reason",
            RequestedBy = requestedBy,
            Status = ApprovalRequestStatus.Pending
        });

        await db.SaveChangesAsync();
    }
}