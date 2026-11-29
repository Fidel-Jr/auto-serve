using System;
using System.Collections.Generic;
using System.Text;

namespace AutoServe.Entities.Service
{
    public class Service
    {
        public int Id { get; set; }
        public string ServiceCode { get; set; }
        public int CategoryId { get; set; }
        public ServiceCategory? Category { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public decimal StandardHours { get; set; }
        public decimal LaborRate { get; set; }
        public ServiceStatus Status { get; set; } = ServiceStatus.Active;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        public bool IsDeleted { get; set; } = false;
    }
}
