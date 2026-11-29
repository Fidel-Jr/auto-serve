using System;
using System.Collections.Generic;
using System.Text;
using BranchEntity = AutoServe.Entities.Branch.Branch;

namespace AutoServe.Entities
{
    public class DocumentSequence
    {
        public int Id { get; set; }
        public int BranchId { get; set; }
        public BranchEntity? Branch { get; set; }
        public string DocumentType { get; set; }
        public string Prefix { get; set; }
        public int LastNumber { get; set; }
        public int Padding { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        public bool IsDeleted { get; set; } = false;
    }
}
