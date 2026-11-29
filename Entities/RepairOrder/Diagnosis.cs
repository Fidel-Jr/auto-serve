using AutoServe.Entities.Auth;
using AutoServe.Entities.Technician;
using TechnicianEntity = AutoServe.Entities.Technician.Technician;

namespace AutoServe.Entities.RepairOrder;

public class Diagnosis
{
    public int Id { get; set; }
    public int RepairOrderId { get; set; }
    public RepairOrder? RepairOrder { get; set; }
    public int TechnicianId { get; set; }
    public TechnicianEntity? Technician { get; set; }
    public int EncodedBy { get; set; }
    public User? EncodedByUser { get; set; }
    public string Findings { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public DateTime? DiagnosedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsDeleted { get; set; }
}
