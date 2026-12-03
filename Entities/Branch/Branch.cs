using System;
using System.Collections.Generic;
using System.Text;

namespace AutoServe.Entities.Branch
{
    public class Branch
    {
        public int Id { get; set; }
        public string BranchCode { get; set; }
        public decimal StockAdjustmentThreshold { get; set; } = 5000m;
        public string Name { get; set; }
        public string Address { get; set; }
        public string ContactNumber { get; set; }
        public BranchStatus Status { get; set; } = BranchStatus.Active;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        public bool IsDeleted { get; set; } = false;
    }
}
