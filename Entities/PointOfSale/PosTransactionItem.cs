using AutoServe.Entities.Part;
using PartEntity = AutoServe.Entities.Part.Part;

namespace AutoServe.Entities.PointOfSale;

public class PosTransactionItem
{
    public int Id { get; set; }
    public int PosTransactionId { get; set; }
    public PosTransaction? PosTransaction { get; set; }
    public int PartId { get; set; }
    public PartEntity? Part { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
    public int StockMovementId { get; set; }
    public StockMovement? StockMovement { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsDeleted { get; set; }
}
