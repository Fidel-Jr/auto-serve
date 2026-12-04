using AutoServe.Entities.Auth;
using BranchEntity = AutoServe.Entities.Branch.Branch;
using RepairOrderEntity = AutoServe.Entities.RepairOrder.RepairOrder;

namespace AutoServe.Entities.Part;

public class PurchaseOrder
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public BranchEntity? Branch { get; set; }
    public string PoNumber { get; set; } = string.Empty;
    public int SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public int? RepairOrderId { get; set; }
    public RepairOrderEntity? RepairOrder { get; set; }
    public int Status { get; set; }
    public int CreatedBy { get; set; }
    public User? CreatedByUser { get; set; }
    public int? ApprovedBy { get; set; }
    public User? ApprovedByUser { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? OrderDate { get; set; }
    public DateTime? ExpectedDate { get; set; }
    public DateTime? ReceivedDate { get; set; }
    public decimal TotalCost { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsDeleted { get; set; }
    public ICollection<PurchaseOrderItem> Items { get; set; } = new List<PurchaseOrderItem>();
}
