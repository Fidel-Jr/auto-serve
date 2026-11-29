using System;
using System.Collections.Generic;
using System.Text;

namespace AutoServe.Entities.Part
{
    public class Part
    {
        public int Id { get; set; }
        public string PartNo { get; set; }
        public int CategoryId { get; set; }
        public PartCategory? Category { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Brand { get; set; }
        public string Unit { get; set; }
        public decimal CostPrice { get; set; }
        public decimal SellingPrice { get; set; }
        public int? SupplierId { get; set; }
        public Supplier? Supplier { get; set; }
        public PartStatus Status { get; set; } = PartStatus.Active;
        public ICollection<PartStock> Stocks { get; set; } = new List<PartStock>();
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        public bool IsDeleted { get; set; } = false;
    }
}
