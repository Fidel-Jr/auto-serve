using AutoServe.Entities.Auth;
using AutoServe.Entities.Branch;
using AutoServe.Entities.Customer;
using AutoServe.Entities.PointOfSale;
using AutoServe.Entities.RepairOrder;
using BranchEntity = AutoServe.Entities.Branch.Branch;
using CustomerEntity = AutoServe.Entities.Customer.Customer;
using RepairOrderEntity = AutoServe.Entities.RepairOrder.RepairOrder;

namespace AutoServe.Entities.Billing;

public class Invoice
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public BranchEntity? Branch { get; set; }
    public string InvoiceNo { get; set; } = string.Empty;
    public int? RepairOrderId { get; set; }
    public RepairOrderEntity? RepairOrder { get; set; }
    public int? CustomerId { get; set; }
    public CustomerEntity? Customer { get; set; }
    public int? PosTransactionId { get; set; }
    public PosTransaction? PosTransaction { get; set; }
    public int IssuedBy { get; set; }
    public User? IssuedByUser { get; set; }
    public DateOnly InvoiceDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public int BillingType { get; set; }
    public decimal PartsSubtotal { get; set; }
    public decimal LaborSubtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public string? DiscountReason { get; set; }
    public decimal VatRate { get; set; }
    public decimal VatAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal AmountPaid { get; set; }
    public decimal Balance { get; set; }
    public int PaymentStatus { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsDeleted { get; set; }

    public ICollection<InvoiceItem> Items { get; set; } = new List<InvoiceItem>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
}
