using AutoServe.Entities.RepairOrder;

namespace AutoServe.Entities.Billing;

public class InvoiceItem
{
    public int Id { get; set; }
    public int InvoiceId { get; set; }
    public Invoice? Invoice { get; set; }
    public string ItemType { get; set; } = string.Empty;
    public int? RepairOrderLaborId { get; set; }
    public RepairOrderLabor? RepairOrderLabor { get; set; }
    public int? RepairOrderPartId { get; set; }
    public RepairOrderPart? RepairOrderPart { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsDeleted { get; set; }
}
