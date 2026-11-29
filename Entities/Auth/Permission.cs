using System;
using System.Collections.Generic;
using System.Text;

namespace AutoServe.Entities.Auth
{
    public class Permission
    {
        public int Id { get; set; }
        public string Code { get; set; }
        public string Action { get; set; }
        public string Description { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        public bool IsDeleted { get; set; } = false;
    }
}
