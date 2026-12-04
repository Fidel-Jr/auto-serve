using AutoServe.Entities.Auth;

namespace AutoServe.Entities.Billing;

public class RefundVoid
{
    public int Id { get; set; }
    public int ActionType { get; set; }
    public int RecordType { get; set; }
    public int RecordId { get; set; }
    public decimal Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public int RequestedBy { get; set; }
    public User? RequestedByUser { get; set; }
    public int? ApprovalRequestId { get; set; }
    public ApprovalRequest? ApprovalRequest { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
