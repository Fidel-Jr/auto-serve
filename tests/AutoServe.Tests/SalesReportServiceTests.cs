using AutoServe.Data;
using AutoServe.Entities.Billing;
using AutoServe.Entities.Branch;
using AutoServe.Services.Auth;
using AutoServe.Services.Billing;
using AutoServe.Services.Reports;
using AutoServe.Tests.Testing;
using BranchEntity = AutoServe.Entities.Branch.Branch;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Tests;

public sealed class SalesReportServiceTests
{
    [Fact]
    public async Task RefundAfterPayment_DoesNotCreateNegativeReceivable()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);

        var today = DateTime.Today;
        var todayDate = DateOnly.FromDateTime(today);
        var paidAtUtc = DateTime.SpecifyKind(today.AddHours(10), DateTimeKind.Local).ToUniversalTime();

        var invoice = new Invoice
        {
            BranchId = seed.Branch.Id,
            InvoiceNo = "INV-TEST-001",
            RepairOrderId = seed.RepairOrder.Id,
            CustomerId = seed.Customer.Id,
            IssuedBy = seed.User.Id,
            InvoiceDate = todayDate,
            BillingType = InvoicePolicy.BillingTypeRepairOrder,
            LaborSubtotal = 1000m,
            PartsSubtotal = 0m,
            DiscountAmount = 0m,
            VatRate = 12m,
            VatAmount = 120m,
            TotalAmount = 1120m,
            AmountPaid = 620m,
            Balance = 500m,
            PaymentStatus = (int)InvoicePaymentStatus.PartiallyPaid
        };
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();

        db.Payments.AddRange(
            new Payment
            {
                PaymentNo = "OR-TEST-001",
                InvoiceId = invoice.Id,
                Amount = 1120m,
                PaymentMethod = (int)PaymentMethod.Cash,
                ReceivedBy = seed.User.Id,
                PaidAt = paidAtUtc,
                Status = 1
            },
            new Payment
            {
                PaymentNo = "OR-TEST-002",
                InvoiceId = invoice.Id,
                Amount = -500m,
                PaymentMethod = (int)PaymentMethod.Cash,
                ReceivedBy = seed.User.Id,
                PaidAt = paidAtUtc.AddMinutes(5),
                Status = 1
            });
        await db.SaveChangesAsync();

        var service = CreateAdminService(database, seed);
        var result = await service.GetReportAsync(new SalesReportFilter(null, today, today));

        Assert.Equal(1120m, result.Summary.Billed);
        Assert.Equal(500m, result.Summary.Refunds);
        Assert.Equal(620m, result.Summary.NetBilled);
        Assert.Equal(1120m, result.Summary.GrossCollected);
        Assert.Equal(620m, result.Summary.NetCollected);
        Assert.Equal(500m, result.Summary.Receivable);
        Assert.True(result.Summary.Receivable >= 0m);
        Assert.Equal(1, result.Summary.RefundCount);
    }

    [Fact]
    public async Task CollectedInRange_ExcludesPaymentsOutsideRange()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);

        var today = DateTime.Today;
        var todayDate = DateOnly.FromDateTime(today);
        var inRangeUtc = DateTime.SpecifyKind(today.AddHours(9), DateTimeKind.Local).ToUniversalTime();
        var outOfRangeUtc = DateTime.SpecifyKind(today.AddDays(-5).AddHours(9), DateTimeKind.Local).ToUniversalTime();

        var invoice = new Invoice
        {
            BranchId = seed.Branch.Id,
            InvoiceNo = "INV-TEST-002",
            RepairOrderId = seed.RepairOrder.Id,
            CustomerId = seed.Customer.Id,
            IssuedBy = seed.User.Id,
            InvoiceDate = todayDate,
            BillingType = InvoicePolicy.BillingTypeRepairOrder,
            LaborSubtotal = 1000m,
            VatRate = 12m,
            VatAmount = 120m,
            TotalAmount = 1120m,
            AmountPaid = 1120m,
            Balance = 0m,
            PaymentStatus = (int)InvoicePaymentStatus.Paid
        };
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();

        db.Payments.AddRange(
            new Payment
            {
                PaymentNo = "OR-IN-001",
                InvoiceId = invoice.Id,
                Amount = 400m,
                PaymentMethod = (int)PaymentMethod.GCash,
                ReceivedBy = seed.User.Id,
                PaidAt = inRangeUtc,
                Status = 1
            },
            new Payment
            {
                PaymentNo = "OR-OUT-001",
                InvoiceId = invoice.Id,
                Amount = 720m,
                PaymentMethod = (int)PaymentMethod.Cash,
                ReceivedBy = seed.User.Id,
                PaidAt = outOfRangeUtc,
                Status = 1
            });
        await db.SaveChangesAsync();

        var service = CreateAdminService(database, seed);
        var result = await service.GetReportAsync(new SalesReportFilter(null, today, today));

        Assert.Equal(400m, result.Summary.GrossCollected);
        Assert.Equal(400m, result.Summary.NetCollected);
    }

    [Fact]
    public async Task VoidedInvoices_AreExcludedFromBilledAndReceivable()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);

        var today = DateTime.Today;
        var todayDate = DateOnly.FromDateTime(today);

        db.Invoices.AddRange(
            new Invoice
            {
                BranchId = seed.Branch.Id,
                InvoiceNo = "INV-OK-001",
                RepairOrderId = seed.RepairOrder.Id,
                CustomerId = seed.Customer.Id,
                IssuedBy = seed.User.Id,
                InvoiceDate = todayDate,
                BillingType = InvoicePolicy.BillingTypeRepairOrder,
                LaborSubtotal = 500m,
                VatRate = 12m,
                VatAmount = 60m,
                TotalAmount = 560m,
                Balance = 560m,
                PaymentStatus = (int)InvoicePaymentStatus.Unpaid
            },
            new Invoice
            {
                BranchId = seed.Branch.Id,
                InvoiceNo = "INV-VOID-001",
                RepairOrderId = seed.RepairOrder.Id,
                CustomerId = seed.Customer.Id,
                IssuedBy = seed.User.Id,
                InvoiceDate = todayDate,
                BillingType = InvoicePolicy.BillingTypeRepairOrder,
                LaborSubtotal = 1000m,
                VatRate = 12m,
                VatAmount = 120m,
                TotalAmount = 1120m,
                Balance = 1120m,
                PaymentStatus = (int)InvoicePaymentStatus.Voided
            });
        await db.SaveChangesAsync();

        var service = CreateAdminService(database, seed);
        var result = await service.GetReportAsync(new SalesReportFilter(null, today, today));

        Assert.Equal(560m, result.Summary.Billed);
        Assert.Equal(560m, result.Summary.Receivable);
        Assert.Equal(1, result.Summary.VoidedCount);
        Assert.Equal(1120m, result.Summary.VoidedAmount);
    }

    [Fact]
    public async Task BranchManager_CannotSeeOtherBranches()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);

        var otherBranch = new BranchEntity
        {
            BranchCode = "CEBU",
            Name = "Cebu Branch",
            Address = "Cebu City",
            ContactNumber = "09170000000",
            Status = BranchStatus.Active
        };
        db.Branches.Add(otherBranch);
        await db.SaveChangesAsync();

        var today = DateTime.Today;
        var todayDate = DateOnly.FromDateTime(today);

        db.Invoices.AddRange(
            new Invoice
            {
                BranchId = seed.Branch.Id,
                InvoiceNo = "INV-MAIN-001",
                RepairOrderId = seed.RepairOrder.Id,
                CustomerId = seed.Customer.Id,
                IssuedBy = seed.User.Id,
                InvoiceDate = todayDate,
                BillingType = InvoicePolicy.BillingTypeRepairOrder,
                LaborSubtotal = 500m,
                VatRate = 12m,
                VatAmount = 60m,
                TotalAmount = 560m,
                Balance = 0m,
                AmountPaid = 560m,
                PaymentStatus = (int)InvoicePaymentStatus.Paid
            },
            new Invoice
            {
                BranchId = otherBranch.Id,
                InvoiceNo = "INV-CEBU-001",
                RepairOrderId = seed.RepairOrder.Id,
                CustomerId = seed.Customer.Id,
                IssuedBy = seed.User.Id,
                InvoiceDate = todayDate,
                BillingType = InvoicePolicy.BillingTypeRepairOrder,
                LaborSubtotal = 2000m,
                VatRate = 12m,
                VatAmount = 240m,
                TotalAmount = 2240m,
                Balance = 0m,
                AmountPaid = 2240m,
                PaymentStatus = (int)InvoicePaymentStatus.Paid
            });
        await db.SaveChangesAsync();

        var managerUser = new FakeCurrentUser(Permissions.BranchesViewAll)
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = RoleNames.BranchManager
        };
        var service = new SalesReportService(database.CreateFactory(), managerUser);

        var result = await service.GetReportAsync(new SalesReportFilter(otherBranch.Id, today, today));

        Assert.Equal(560m, result.Summary.Billed);
        Assert.Single(result.Branches);
        Assert.Equal(seed.Branch.Id, result.Branches[0].BranchId);
    }

    private static SalesReportService CreateAdminService(SqliteTestDatabase database, SeedData seed)
    {
        var adminUser = new FakeCurrentUser()
        {
            UserId = seed.User.Id,
            BranchId = seed.Branch.Id,
            RoleName = RoleNames.Administrator
        };
        return new SalesReportService(database.CreateFactory(), adminUser);
    }
}
