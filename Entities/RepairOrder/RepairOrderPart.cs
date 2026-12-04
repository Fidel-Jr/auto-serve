using AutoServe.Entities.Auth;
using AutoServe.Entities.Part;
using AutoServe.Entities.Technician;
using PartEntity = AutoServe.Entities.Part.Part;
using TechnicianEntity = AutoServe.Entities.Technician.Technician;

namespace AutoServe.Entities.RepairOrder;

public class RepairOrderPart
{
    public int Id { get; set; }
    public int RepairOrderId { get; set; }
    public RepairOrder? RepairOrder { get; set; }
    public int EstimateId { get; set; }
    public Estimate? Estimate { get; set; }
    public int? PartId { get; set; }
    public PartEntity? Part { get; set; }
    public string Description { get; set; } = string.Empty;
    public bool IsSpecialOrder { get; set; }
    public int Quantity { get; set; }
    public decimal? UnitPrice { get; set; }
    public decimal? LineTotal { get; set; }
    public int Status { get; set; }
    public int QuantityIssued { get; set; }
    public int QuantityUsed { get; set; }
    public int? IssuedToTechnicianId { get; set; }
    public TechnicianEntity? IssuedToTechnician { get; set; }
    public int? IssuedBy { get; set; }
    public User? IssuedByUser { get; set; }
    public DateTime? IssuedAt { get; set; }
    public int? StockMovementId { get; set; }
    public DateTime? PartsArrivedAt { get; set; }
    public int EncodedBy { get; set; }
    public User? EncodedByUser { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsDeleted { get; set; }
}
