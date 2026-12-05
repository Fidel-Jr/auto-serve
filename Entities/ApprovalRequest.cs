using AutoServe.Entities.Auth;
using AutoServe.Entities.Branch;
using BranchEntity = AutoServe.Entities.Branch.Branch;
using PartEntity = AutoServe.Entities.Part.Part;

namespace AutoServe.Entities;

public class ApprovalRequest
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public BranchEntity? Branch { get; set; }
    public int RequestType { get; set; }
    public int ReferenceType { get; set; }
    public int ReferenceId { get; set; }
    public int? PartId { get; set; }
    public PartEntity? Part { get; set; }
    public int? MovementType { get; set; }
    public int? QuantityChange { get; set; }
    public decimal Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public int RequestedBy { get; set; }
    public User? RequestedByUser { get; set; }
    public int Status { get; set; }
    public int? DecidedBy { get; set; }
    public User? DecidedByUser { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionRemarks { get; set; }
    public bool IsSelfApproved { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsDeleted { get; set; }
}
