using AutoServe.Data;
using AutoServe.Entities;
using AutoServe.Entities.Billing;
using AutoServe.Entities.Customer;
using AutoServe.Services.Auth;
using AutoServe.Services.Billing;
using AutoServe.Services.Customers;
using AutoServe.Tests.Testing;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Tests;

public sealed class CompanyAccountsAccessTests
{
    [Fact]
    public async Task GetCompanyAccounts_ScopesToOwnBranchForNonAdmin()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var other = await Seed.CreateCoreAsync(db, branchCode: "OTHER");

        var mine = await AddAccountCustomerAsync(db, seed, "CUST-MINE", "My Company");
        var theirs = await AddAccountCustomerAsync(db, other, "CUST-THEIRS", "Their Company");
        await AddOnAccountInvoiceAsync(db, seed, "INV-MINE", mine.Id, 500m);
        await AddOnAccountInvoiceAsync(db, other, "INV-THEIRS", theirs.Id, 900m);

        // Cashier: has CompanyAccounts.View, no Branches.ViewAll -> own branch only.
        var cashier = new FakeCurrentUser(new[] { Permissions.BranchesViewAll }) { UserId = seed.User.Id, BranchId = seed.Branch.Id, RoleName = RoleNames.Cashier };
        var service = CreateService(database, cashier);

        var page = await service.GetCompanyAccountsAsync(
            new CompanyAccountFilter(null, null, false, 1, 50));

        Assert.Single(page.Items);
        Assert.Equal("CUST-MINE", page.Items[0].CustomerNo);
    }

    [Fact]
    public async Task GetCompanyAccounts_AdminSeesAllBranches()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var other = await Seed.CreateCoreAsync(db, branchCode: "OTHER");

        var mine = await AddAccountCustomerAsync(db, seed, "CUST-MINE", "My Company");
        var theirs = await AddAccountCustomerAsync(db, other, "CUST-THEIRS", "Their Company");
        await AddOnAccountInvoiceAsync(db, seed, "INV-MINE", mine.Id, 500m);
        await AddOnAccountInvoiceAsync(db, other, "INV-THEIRS", theirs.Id, 900m);

        // Administrator: has Branches.ViewAll -> all branches.
        var admin = new FakeCurrentUser { UserId = seed.User.Id, BranchId = seed.Branch.Id, RoleName = RoleNames.Administrator };
        var service = CreateService(database, admin);

        var page = await service.GetCompanyAccountsAsync(
            new CompanyAccountFilter(null, null, false, 1, 50));

        Assert.Equal(2, page.Items.Count);
    }

    [Fact]
    public async Task GetCompanyAccounts_RequiresCompanyAccountsView()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);

        var denied = new FakeCurrentUser(new[] { Permissions.CompanyAccountsView }) { UserId = seed.User.Id, BranchId = seed.Branch.Id, RoleName = RoleNames.ServiceAdvisor };
        var service = CreateService(database, denied);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.GetCompanyAccountsAsync(new CompanyAccountFilter(null, null, false, 1, 50)));
    }

    [Fact]
    public async Task GetAccountStatement_ScopesInvoicesToOwnBranch()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var other = await Seed.CreateCoreAsync(db, branchCode: "OTHER");

        var customer = await AddAccountCustomerAsync(db, seed, "CUST-SHARED", "Shared Company");
        await AddOnAccountInvoiceAsync(db, seed, "INV-MAIN", customer.Id, 300m);
        await AddOnAccountInvoiceAsync(db, other, "INV-OTHER", customer.Id, 700m);

        var cashier = new FakeCurrentUser(new[] { Permissions.BranchesViewAll }) { UserId = seed.User.Id, BranchId = seed.Branch.Id, RoleName = RoleNames.Cashier };
        var service = CreateService(database, cashier);

        var statement = await service.GetAccountStatementAsync(customer.Id);

        Assert.Single(statement.Invoices);
        Assert.Equal("INV-MAIN", statement.Invoices[0].InvoiceNo);
        Assert.Equal(300m, statement.TotalBalance);
    }

    [Fact]
    public async Task UpdateAsync_ChangingAccountFieldsWithoutManage_IsRejected()
    {
        await using var database = await SqliteTestDatabase.CreateAsync();
        await using var db = database.CreateContext();

        var seed = await Seed.CreateCoreAsync(db);
        var customer = await AddAccountCustomerAsync(db, seed, "CUST-EDIT", "Edit Company");

        // Has Customers.Edit but not CompanyAccounts.Manage.
        var advisor = new FakeCurrentUser(new[] { Permissions.CompanyAccountsManage }) { UserId = seed.User.Id, BranchId = seed.Branch.Id, RoleName = RoleNames.ServiceAdvisor };
        var service = CreateService(database, advisor);

        var edited = new Customer
        {
            CustomerType = CustomerType.Company,
            Name = "Edit Company",
            ContactNumber = "555",
            Email = string.Empty,
            Address = string.Empty,
            Note = string.Empty,
            Status = CustomerStatus.Active,
            AllowAccount = false, // change from true -> false
            PaymentTermsDays = customer.PaymentTermsDays,
            CreditLimit = customer.CreditLimit
        };

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.UpdateAsync(customer.Id, edited, Array.Empty<CustomerContacts>()));
    }

    private static CustomerService CreateService(SqliteTestDatabase database, FakeCurrentUser user) =>
        new(database.CreateFactory(), new FakeDocumentNumberService(), user);

    private static async Task<Customer> AddAccountCustomerAsync(
        AppDbContext db, SeedData seed, string customerNo, string name)
    {
        var customer = new Customer
        {
            CustomerNo = customerNo,
            CustomerType = CustomerType.Company,
            Name = name,
            ContactNumber = "555-1000",
            Email = string.Empty,
            Address = string.Empty,
            Note = string.Empty,
            Status = CustomerStatus.Active,
            AllowAccount = true,
            PaymentTermsDays = 15
        };

        db.Customers.Add(customer);
        await db.SaveChangesAsync();
        return customer;
    }

    private static async Task AddOnAccountInvoiceAsync(
        AppDbContext db, SeedData seed, string invoiceNo, int customerId, decimal amount)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        db.Invoices.Add(new Invoice
        {
            BranchId = seed.Branch.Id,
            InvoiceNo = invoiceNo,
            CustomerId = customerId,
            IssuedBy = seed.User.Id,
            InvoiceDate = today,
            DueDate = today.AddDays(15),
            BillingType = InvoicePolicy.BillingTypeRepairOrder,
            VatRate = 12m,
            TotalAmount = amount,
            AmountPaid = 0m,
            Balance = amount,
            PaymentStatus = (int)InvoicePaymentStatus.Unpaid
        });

        await db.SaveChangesAsync();
    }
}