using AutoServe.Entities.Auth;
using AutoServe.Entities.Branch;
using AutoServe.Entities.Customer;
using AutoServe.Entities.Technician;
using AutoServe.Entities.Vehicle;
using BranchEntity = AutoServe.Entities.Branch.Branch;
using CustomerEntity = AutoServe.Entities.Customer.Customer;
using TechnicianEntity = AutoServe.Entities.Technician.Technician;
using VehicleEntity = AutoServe.Entities.Vehicle.Vehicle;

namespace AutoServe.Entities.RepairOrder;

public class RepairOrder
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public BranchEntity? Branch { get; set; }
    public string RoNumber { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public CustomerEntity? Customer { get; set; }
    public int VehicleId { get; set; }
    public VehicleEntity? Vehicle { get; set; }
    public int? ContactId { get; set; }
    public CustomerContacts? Contact { get; set; }
    public int? TechnicianId { get; set; }
    public TechnicianEntity? Technician { get; set; }
    public int? CompletedBy { get; set; }
    public User? CompletedByUser { get; set; }
    public int CreatedBy { get; set; }
    public User? CreatedByUser { get; set; }
    public string Complaint { get; set; } = string.Empty;
    public string RequestedService { get; set; } = string.Empty;
    public int MileageIn { get; set; }
    public int Status { get; set; }
    public string? CancelReason { get; set; }
    public string? CompletionNote { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public bool IsDeleted { get; set; }
}
