using AutoServe.Entities.Auth;

namespace AutoServe.Entities.RepairOrder;

public class Estimate
{
    public int Id { get; set; }
    public string EstimateNo { get; set; } = string.Empty;
    public int RepairOrderId { get; set; }
    public RepairOrder? RepairOrder { get; set; }
    public int VersionNo { get; set; }
    public int PreparedBy { get; set; }
    public User? PreparedByUser { get; set; }
    public int Status { get; set; }
    public decimal PartsSubtotal { get; set; }
    public decimal LaborSubtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public string? DiscountReason { get; set; }
    public decimal VatRate { get; set; }
    public decimal VatAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public DateTime? SentAt { get; set; }
    public string? RevisionReason { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsDeleted { get; set; }
}
