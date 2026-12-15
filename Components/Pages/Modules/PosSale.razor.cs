using AutoServe.Entities.Billing;
using AutoServe.Entities.Customer;
using AutoServe.Services.PointOfSale;
using Microsoft.AspNetCore.Components;
using Permissions = AutoServe.Services.Auth.Permissions;

namespace AutoServe.Components.Pages.Modules;

public partial class PosSale
{
    private const decimal VatRate = 12m;
    private const decimal DiscountApprovalPercent = 10m;

    private string branchName = string.Empty;
    private string branchCode = string.Empty;
    private IReadOnlyList<PosAccountCustomerOption> accountCustomers = Array.Empty<PosAccountCustomerOption>();
    private string accountCustomerIdFilter = string.Empty;
    private bool canOfferCreditLimitOverride;
    private string searchTerm = string.Empty;
    private bool searching;
    private IReadOnlyList<PosPartRow>? searchResults;
    private readonly List<PosCartLine> cart = new();
    private decimal discountPercent;
    private string paymentMethod = "1";
    private string? referenceNumber;
    private decimal? amountTendered;
    private string errorMessage = string.Empty;
    private string infoMessage = string.Empty;
    private bool isAdding;
    private int? addingPartId;
    private bool isRequestingApproval;
    private bool approvalRequested;
    private int? discountApprovalRequestId;
    private bool discountApprovalConfirmed;
    private bool isPaying;

    public sealed class PosCartLine
    {
        public int PartId { get; set; }
        public string PartNo { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public decimal UnitPrice { get; set; }
        public int Quantity { get; set; }
        public decimal LineTotal { get; set; }
    }

    protected override async Task OnInitializedAsync()
    {
        var context = await Controller.GetSaleContextAsync();
        branchName = context.BranchName;
        branchCode = context.BranchCode;
        accountCustomers = context.AccountCustomers ?? Array.Empty<PosAccountCustomerOption>();
        await SearchPartsAsync();
    }

    private async Task SearchPartsAsync()
    {
        searching = true;
        errorMessage = string.Empty;

        try
        {
            searchResults = await Controller.SearchPartsAsync(
                string.IsNullOrWhiteSpace(searchTerm) ? null : searchTerm.Trim(), 1, 6);
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            searchResults = Array.Empty<PosPartRow>();
        }
        finally
        {
            searching = false;
        }
    }

    private async Task AddPartAsync(PosPartRow part)
    {
        isAdding = true;
        addingPartId = part.Id;
        errorMessage = string.Empty;

        try
        {
            var existing = cart.FirstOrDefault(line => line.PartId == part.Id);
            if (existing is not null)
            {
                var combined = existing.Quantity + 1;
                if (combined > part.QuantityOnHand)
                {
                    errorMessage = $"Quantity on hand for {part.PartNo} is {part.QuantityOnHand}.";
                    return;
                }

                existing.Quantity = combined;
                existing.LineTotal = Round(combined * existing.UnitPrice);
            }
            else
            {
                cart.Add(new PosCartLine
                {
                    PartId = part.Id,
                    PartNo = part.PartNo,
                    Name = part.Name,
                    UnitPrice = part.SellingPrice,
                    Quantity = 1,
                    LineTotal = Round(part.SellingPrice)
                });
            }
        }
        finally
        {
            isAdding = false;
            addingPartId = null;
        }
    }

    private void AdjustQuantity(int partId, int delta)
    {
        var line = cart.FirstOrDefault(l => l.PartId == partId);
        if (line is null)
        {
            return;
        }

        var quantity = Math.Max(1, line.Quantity + delta);
        var onHand = OnHandFor(partId);
        if (onHand > 0 && quantity > onHand)
        {
            quantity = onHand;
        }

        line.Quantity = quantity;
        line.LineTotal = Round(quantity * line.UnitPrice);
    }

    private int OnHandFor(int partId) =>
        searchResults?.FirstOrDefault(p => p.Id == partId)?.QuantityOnHand ?? 0;

    private void RemoveLine(int partId) =>
        cart.RemoveAll(line => line.PartId == partId);

    private void DiscountPercentChanged(ChangeEventArgs e)
    {
        if (decimal.TryParse(e.Value?.ToString(), out var value) && value >= 0)
        {
            discountPercent = Math.Min(value, 100m);
        }
        else
        {
            discountPercent = 0m;
        }

        discountApprovalConfirmed = false;
    }

    private decimal subtotal => Round(cart.Sum(line => line.LineTotal));
    private decimal discountAmount => Round(subtotal * discountPercent / 100m);
    private decimal vatAmount => Round((subtotal - discountAmount) * VatRate / 100m);
    private decimal totalAmount => subtotal - discountAmount + vatAmount;
    private decimal discountThreshold => Round(subtotal * DiscountApprovalPercent / 100m);
    private bool discountNeedsApproval => discountAmount > discountThreshold;

    private decimal changeAmount =>
        paymentMethod == "1" && amountTendered.HasValue
            ? Round(amountTendered.Value - totalAmount)
            : 0m;

    private int? SelectedAccountCustomerId =>
        int.TryParse(accountCustomerIdFilter, out var id) ? id : null;

    private bool PayDisabled =>
        isPaying || cart.Count == 0 ||
        (discountNeedsApproval && !discountApprovalConfirmed) ||
        (paymentMethod == "1" && (!amountTendered.HasValue || amountTendered.Value < totalAmount)) ||
        (paymentMethod == "4" && !SelectedAccountCustomerId.HasValue) ||
        ((paymentMethod == "2" || paymentMethod == "3") && string.IsNullOrWhiteSpace(referenceNumber));

    private string payHint
    {
        get
        {
            if (cart.Count == 0) return "Add parts to the cart.";
            if (paymentMethod == "4" && !SelectedAccountCustomerId.HasValue)
            {
                return "Select a company account for On Account sales.";
            }
            if (paymentMethod == "1" && (!amountTendered.HasValue || amountTendered.Value < totalAmount))
            {
                return "Amount received cannot be less than the total.";
            }

            if (discountNeedsApproval)
            {
                return discountApprovalConfirmed
                    ? string.Empty
                    : "Branch Manager approval is required for this discount.";
            }

            return string.Empty;
        }
    }

    private async Task RequestDiscountApprovalAsync()
    {
        if (discountAmount <= 0)
        {
            errorMessage = "Enter a discount amount before requesting approval.";
            return;
        }

        isRequestingApproval = true;
        errorMessage = string.Empty;

        try
        {
            var approvalId = await Controller.RequestDiscountApprovalAsync(
                discountAmount, "Point-of-sale discount above 10% of subtotal");

            if (approvalId is int id)
            {
                discountApprovalRequestId = id;
                approvalRequested = true;
                infoMessage = $"Discount approval request #{id} created. Awaiting Branch Manager approval.";
            }
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
        }
        finally
        {
            isRequestingApproval = false;
        }
    }

    private async Task PayAsync(bool overrideCreditLimit)
    {
        if (PayDisabled) return;

        errorMessage = string.Empty;
        infoMessage = string.Empty;
        canOfferCreditLimitOverride = false;
        isPaying = true;

        try
        {
            var lines = cart.Select(line => new PosSaleLineInput(
                line.PartId,
                line.Quantity,
                line.UnitPrice)).ToList();

            var result = await Controller.CompleteSaleAsync(new CreatePosSaleRequest(
                lines,
                paymentMethod == "4" ? SelectedAccountCustomerId : null,
                int.Parse(paymentMethod),
                paymentMethod == "1" ? amountTendered : totalAmount,
                referenceNumber,
                discountAmount,
                discountNeedsApproval ? discountApprovalRequestId : null,
                overrideCreditLimit));

            Navigation.NavigateTo(result.ReceiptUrl);
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            if (!overrideCreditLimit &&
                ex.Message.Contains("credit limit", StringComparison.OrdinalIgnoreCase))
            {
                canOfferCreditLimitOverride = true;
            }
        }
        finally
        {
            isPaying = false;
        }
    }

    private static decimal Round(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static string Peso(decimal value) =>
        $"\u20B1{value:N2}";
}
