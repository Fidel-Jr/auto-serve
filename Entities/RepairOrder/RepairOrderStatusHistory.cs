using AutoServe.Entities.Auth;

namespace AutoServe.Entities.RepairOrder;

public class RepairOrderStatusHistory
{
    public int Id { get; set; }
    public int RepairOrderId { get; set; }
    public RepairOrder? RepairOrder { get; set; }
    public int? FromStatus { get; set; }
    public int ToStatus { get; set; }
    public int ChangedBy { get; set; }
    public User? ChangedByUser { get; set; }
    public string? Remarks { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
