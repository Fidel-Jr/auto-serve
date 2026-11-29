using System;
using System.Collections.Generic;
using System.Text;

namespace AutoServe.Entities.Part
{
    public class PartStock
    {
        public int Id { get; set; }
        public int PartId { get; set; }
        public Part? Part { get; set; }
        public int BranchId { get; set; }
        public Entities.Branch.Branch? Branch { get; set; }
        public int QuantityOnHand { get; set; }
        public int ReorderLevel { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        public bool IsDeleted { get; set; } = false;
    }
}
