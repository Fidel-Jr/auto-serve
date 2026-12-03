using AutoServe.Entities.RepairOrder;

namespace AutoServe.Entities.Part;

public class PurchaseOrderItem
{
    public int Id { get; set; }
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    public int? PartId { get; set; }
    public Part? Part { get; set; }
    public int? RepairOrderPartId { get; set; }
    public RepairOrderPart? RepairOrderPart { get; set; }
    public string Description { get; set; } = string.Empty;
    public int QuantityOrdered { get; set; }
    public int QuantityReceived { get; set; }
    public decimal UnitCost { get; set; }
    public decimal LineTotal { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsDeleted { get; set; }
}
