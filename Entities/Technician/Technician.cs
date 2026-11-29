using System;
using System.Collections.Generic;
using System.Text;
using BranchEntity = AutoServe.Entities.Branch.Branch;

namespace AutoServe.Entities.Technician
{
    public class Technician
    {
        public int Id { get; set; }
        public int BranchId { get; set; }
        public BranchEntity? Branch { get; set; }
        public string TechnicianNo { get; set; }
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string ContactNumber { get; set; }
        public string Specialization { get; set; }
        public DateOnly DateHired { get; set; }
        public TechnicianStatus Status { get; set; } = TechnicianStatus.Active;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        public bool IsDeleted { get; set; } = false;
    }
}
