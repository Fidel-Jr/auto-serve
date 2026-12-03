using AutoServe.Entities.Auth;
using AutoServe.Entities.Customer;

namespace AutoServe.Entities.RepairOrder;

public class EstimateApproval
{
    public int Id { get; set; }
    public int EstimateId { get; set; }
    public Estimate? Estimate { get; set; }
    public string Decision { get; set; } = string.Empty;
    public string? ApprovedByName { get; set; }
    public string? ApprovedByRole { get; set; }
    public int? ContactId { get; set; }
    public CustomerContacts? Contact { get; set; }
    public int RecordedBy { get; set; }
    public User? RecordedByUser { get; set; }
    public string? Remarks { get; set; }
    public DateTime? FollowUpDate { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
