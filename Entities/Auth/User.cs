using System;
using System.Collections.Generic;
using System.Text;
using BranchEntity = AutoServe.Entities.Branch.Branch;

namespace AutoServe.Entities.Auth
{
    public class User
    {
        public int Id { get; set; }
        public int BranchId { get; set; }
        public BranchEntity? Branch { get; set; }
        public string Username { get; set; }
        public string PasswordHash { get; set; }
        public string FullName { get; set; }
        public string? ContactNumber { get; set; }
        public int RoleId { get; set; }
        public Role? Role { get; set; }
        public UserStatus Status { get; set; } = UserStatus.Active;
        public int CreatedBy { get; set; }
        public User? CreatedByUser { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        public bool IsDeleted { get; set; } = false;
    }
}
