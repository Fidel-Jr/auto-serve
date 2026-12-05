using AutoServe.Entities.Auth;
using AutoServe.Entities.Customer;
using BranchEntity = AutoServe.Entities.Branch.Branch;
using CustomerEntity = AutoServe.Entities.Customer.Customer;

namespace AutoServe.Entities.PointOfSale;

public class PosTransaction
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public BranchEntity? Branch { get; set; }
    public string PosNumber { get; set; } = string.Empty;
    public int? CustomerId { get; set; }
    public CustomerEntity? Customer { get; set; }
    public int CashierId { get; set; }
    public User? Cashier { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal VatRate { get; set; }
    public decimal VatAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public int PaymentMethod { get; set; }
    public string? ReferenceNumber { get; set; }
    public decimal AmountTendered { get; set; }
    public decimal ChangeAmount { get; set; }
    public int Status { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsDeleted { get; set; }

    public ICollection<PosTransactionItem> Items { get; set; } = new List<PosTransactionItem>();
}
