using AutoServe.Entities.Auth;

namespace AutoServe.Entities.Billing;

public class Payment
{
    public int Id { get; set; }
    public string PaymentNo { get; set; } = string.Empty;
    public int InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }
    public decimal Amount { get; set; }
    public int PaymentMethod { get; set; }
    public string? ReferenceNumber { get; set; }
    public decimal? AmountTendered { get; set; }
    public decimal? ChangeGiven { get; set; }
    public string? PaidBy { get; set; }
    public int ReceivedBy { get; set; }
    public User? ReceivedByUser { get; set; }
    public DateTime PaidAt { get; set; }
    public int Status { get; set; }
    public string? Remarks { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsDeleted { get; set; }
}
