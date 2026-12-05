using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Billing;
using AutoServe.Entities.Part;
using AutoServe.Entities.RepairOrder;
using AutoServe.Services.Auth;
using AutoServe.Services.Billing;
using AutoServe.Services.Dashboard;
using AutoServe.Services.RepairOrders;
using AutoServe.Tests.Testing;
using BranchEntity = AutoServe.Entities.Branch.Branch;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Tests;

public sealed class BranchManagerDashboardServiceTests
{
    [Fact]
    public async Task GetBranchAsync_ScopesMetricsToManagersOwnBranch_AndExcludesVoids()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();
        var seed = await Seed.CreateCoreAsync(db);

        var otherBranch = new BranchEntity
        {
            BranchCode = "BR-02",
            Name = "Other Branch",
            Address = "456 Side St",
            ContactNumber = "09170000002"
        };
        db.Branches.Add(otherBranch);
        await db.SaveChangesAsync();

        var today = DateTime.Today;
        var todayDate = DateOnly.FromDateTime(today);
        var paidAtUtc = DateTime.SpecifyKind(today.AddHours(9), DateTimeKind.Local).ToUniversalTime();

        var ownInvoice = new Invoice
        {
            BranchId = seed.Branch.Id,
            InvoiceNo = "INV-BM-001",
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
        var voidedInvoice = new Invoice
        {
            BranchId = seed.Branch.Id,
            InvoiceNo = "INV-BM-VOID",
            CustomerId = seed.Customer.Id,
            IssuedBy = seed.User.Id,
            InvoiceDate = todayDate,
            BillingType = InvoicePolicy.BillingTypePosSale,
            TotalAmount = 900m,
            Balance = 900m,
            PaymentStatus = (int)InvoicePaymentStatus.Voided
        };
        var otherBranchInvoice = new Invoice
        {
            BranchId = otherBranch.Id,
            InvoiceNo = "INV-BM-OTHER",
            CustomerId = seed.Customer.Id,
            IssuedBy = seed.User.Id,
            InvoiceDate = todayDate,
            BillingType = InvoicePolicy.BillingTypePosSale,
            TotalAmount = 3000m,
            Balance = 3000m,
            PaymentStatus = (int)InvoicePaymentStatus.Unpaid
        };
        db.Invoices.AddRange(ownInvoice, voidedInvoice, otherBranchInvoice);
        await db.SaveChangesAsync();

        db.Payments.AddRange(
            new Payment
            {
                PaymentNo = "PAY-BM-001",
                InvoiceId = ownInvoice.Id,
                PaymentMethod = (int)PaymentMethod.Cash,
                Amount = 1120m,
                ReceivedBy = seed.User.Id,
                PaidAt = paidAtUtc,
                Status = 1
            },
            new Payment
            {
                PaymentNo = "PAY-BM-002",
                InvoiceId = ownInvoice.Id,
                PaymentMethod = (int)PaymentMethod.Cash,
                Amount = -500m,
                ReceivedBy = seed.User.Id,
                PaidAt = paidAtUtc.AddMinutes(5),
                Status = 1
            });

        db.ApprovalRequests.AddRange(
            new ApprovalRequest
            {
                BranchId = seed.Branch.Id,
                RequestType = ApprovalRequestTypes.POSDiscount,
                ReferenceId = 10,
                Amount = 150m,
                Reason = "VIP discount",
                RequestedBy = seed.User.Id,
                Status = ApprovalRequestStatus.Pending
            },
            new ApprovalRequest
            {
                BranchId = otherBranch.Id,
                RequestType = ApprovalRequestTypes.VoidInvoice,
                ReferenceId = 20,
                Amount = 900m,
                Reason = "Other branch void",
                RequestedBy = seed.User.Id,
                Status = ApprovalRequestStatus.Pending
            });

        var partCategory = new PartCategory
        {
            Name = "Filters",
            Description = "Engine filters"
        };
        db.PartCategories.Add(partCategory);
        await db.SaveChangesAsync();

        var part = new Part
        {
            PartNo = "PRT-001",
            CategoryId = partCategory.Id,
            Name = "Oil Filter",
            Description = "Engine oil filter",
            Brand = "AutoServe",
            Unit = "pcs",
            CostPrice = 100m,
            SellingPrice = 200m,
            Status = PartStatus.Active
        };
        db.Parts.Add(part);
        await db.SaveChangesAsync();

        db.PartStocks.AddRange(
            new PartStock
            {
                BranchId = seed.Branch.Id,
                PartId = part.Id,
                QuantityOnHand = 2,
                ReorderLevel = 5
            },
            new PartStock
            {
                BranchId = otherBranch.Id,
                PartId = part.Id,
                QuantityOnHand = 0,
                ReorderLevel = 5
            });
        await db.SaveChangesAsync();

        var service = new BranchManagerDashboardService(
            database.CreateFactory(),
            new FakeCurrentUser(Permissions.BranchesViewAll)
            {
                UserId = seed.User.Id,
                BranchId = seed.Branch.Id,
                RoleName = RoleNames.BranchManager
            });

        var model = await service.GetBranchAsync(DashboardDateRange.Today);

        Assert.Equal(seed.Branch.BranchCode, model.BranchCode);
        Assert.Equal(620m, model.Totals.BilledAmount);
        Assert.Equal(620m, model.Totals.CollectedAmount);
        Assert.Equal(500m, model.Totals.OutstandingBalance);
        Assert.Equal(1, model.Totals.PendingApprovalsCount);
        Assert.Equal(1, model.Totals.LowStockCount);
        Assert.Single(model.PendingApprovals);
        Assert.Single(model.LowStockItems);
    }
}
