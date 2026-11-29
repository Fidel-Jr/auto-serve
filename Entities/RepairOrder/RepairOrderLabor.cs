using AutoServe.Entities.Auth;
using AutoServe.Entities.Service;
using AutoServe.Entities.Technician;
using ServiceEntity = AutoServe.Entities.Service.Service;
using TechnicianEntity = AutoServe.Entities.Technician.Technician;

namespace AutoServe.Entities.RepairOrder;

public class RepairOrderLabor
{
    public int Id { get; set; }
    public int RepairOrderId { get; set; }
    public RepairOrder? RepairOrder { get; set; }
    public int EstimateId { get; set; }
    public Estimate? Estimate { get; set; }
    public int? ServiceId { get; set; }
    public ServiceEntity? Service { get; set; }
    public string Description { get; set; } = string.Empty;
    public bool IsCustom { get; set; }
    public int? TechnicianId { get; set; }
    public TechnicianEntity? Technician { get; set; }
    public decimal EstimatedHours { get; set; }
    public decimal? ActualHours { get; set; }
    public decimal? LaborRate { get; set; }
    public decimal? LineTotal { get; set; }
    public DateTime? PerformedDate { get; set; }
    public int Status { get; set; }
    public int EncodedBy { get; set; }
    public User? EncodedByUser { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsDeleted { get; set; }
}
