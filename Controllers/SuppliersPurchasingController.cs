using AutoServe.Entities.Part;
using AutoServe.Services.Parts;

namespace AutoServe.Controllers;

/// <summary>
/// Controller for the Suppliers & Purchasing module, coordinating between the Blazor views and supplier/purchase order services.
/// </summary>
public sealed class SuppliersPurchasingController
{
    private readonly ISupplierService _supplierService;
    private readonly IPurchaseOrderService _purchaseOrderService;

    public SuppliersPurchasingController(
        ISupplierService supplierService,
        IPurchaseOrderService purchaseOrderService)
    {
        _supplierService = supplierService;
        _purchaseOrderService = purchaseOrderService;
    }

    // --- Suppliers ---
    public Task<SupplierStats> GetSupplierStatsAsync() => _supplierService.GetStatsAsync();
    public Task<SupplierPage> GetSuppliersPageAsync(SupplierListFilter filter) => _supplierService.GetPageAsync(filter);
    public Task<Supplier?> GetSupplierAsync(int id) => _supplierService.GetAsync(id);
    public Task CreateSupplierAsync(Supplier supplier) => _supplierService.CreateAsync(supplier);
    public Task UpdateSupplierAsync(int id, Supplier supplier) => _supplierService.UpdateAsync(id, supplier);

    public List<string> ValidateSupplier(
        string name,
        string contactPerson,
        string contactNumber,
        string email,
        string address)
    {
        var results = new List<string>();
        var trimmedName = name.Trim();

        if (trimmedName.Length == 0)
        {
            results.Add("Supplier name is required.");
        }
        else if (trimmedName.Length > 100)
        {
            results.Add("Supplier names cannot be longer than 100 characters.");
        }

        if (contactPerson.Trim().Length > 70)
        {
            results.Add("Contact person cannot be longer than 70 characters.");
        }

        var trimmedNumber = contactNumber.Trim();

        if (trimmedNumber.Length == 0)
        {
            results.Add("Contact number is required.");
        }
        else if (trimmedNumber.Length > 15)
        {
            results.Add("Contact numbers cannot be longer than 15 characters.");
        }

        var trimmedEmail = email.Trim();

        if (trimmedEmail.Length > 0 && (!trimmedEmail.Contains('@') || trimmedEmail.Length > 70))
        {
            results.Add("Enter a valid email address or leave it blank.");
        }

        if (address.Trim().Length > 255)
        {
            results.Add("Address cannot be longer than 255 characters.");
        }

        return results;
    }

    // --- Purchase Orders ---
    public Task<PurchaseOrderContext> GetPurchaseOrderContextAsync() => _purchaseOrderService.GetContextAsync();
    public Task<PurchaseOrderStats> GetPurchaseOrderStatsAsync(int? branchId) => _purchaseOrderService.GetStatsAsync(branchId);
    public Task<PurchaseOrderListPage> GetPurchaseOrderPageAsync(PurchaseOrderListFilter filter) => _purchaseOrderService.GetPageAsync(filter);
    public Task<PurchaseOrderDetailView?> GetPurchaseOrderDetailAsync(int id) => _purchaseOrderService.GetDetailAsync(id);
    public Task<PurchaseOrderFormContext> GetPurchaseOrderFormContextAsync() => _purchaseOrderService.GetFormContextAsync();
    public Task<int> CreatePurchaseOrderAsync(PurchaseOrderCreateRequest request) => _purchaseOrderService.CreateAsync(request);
    public Task ApprovePurchaseOrderAsync(int id, string? remarks) => _purchaseOrderService.ApproveAsync(id, remarks);
    public Task RejectPurchaseOrderAsync(int id, string? reason) => _purchaseOrderService.RejectAsync(id, reason);
    public Task MarkPurchaseOrderOrderedAsync(int id) => _purchaseOrderService.MarkOrderedAsync(id);
    public Task ReceivePurchaseOrderAsync(int id, IReadOnlyList<ReceivePurchaseOrderItem> items) => _purchaseOrderService.ReceiveAsync(id, items);
}
