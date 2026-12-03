using AutoServe.Entities.Auth;
using BranchEntity = AutoServe.Entities.Branch.Branch;

namespace AutoServe.Entities.Part;

public class StockMovement
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public BranchEntity? Branch { get; set; }
    public int PartId { get; set; }
    public Part? Part { get; set; }
    public int MovementType { get; set; }
    public int QuantityChange { get; set; }
    public int QuantityAfter { get; set; }
    public decimal? UnitCost { get; set; }
    public int ReferenceType { get; set; }
    public int? ReferenceId { get; set; }
    public string? Reason { get; set; }
    public int PerformedBy { get; set; }
    public User? PerformedByUser { get; set; }
    public int? ApprovedBy { get; set; }
    public User? ApprovedByUser { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
