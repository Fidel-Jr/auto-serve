using System;
using System.Collections.Generic;
using System.Text;

namespace AutoServe.Entities.Customer
{
    public class Customer
    {
        public int Id { get; set; }
        public string CustomerNo { get; set; }
        public CustomerType CustomerType { get; set; } = CustomerType.Individual;
        public string Name { get; set; }
        public string ContactNumber { get; set; }
        public string Email { get; set; }
        public string Address { get; set; }
        public PaymentTerms PaymentTerm { get; set; } = PaymentTerms.PaysAfterService;
        public string Note { get; set; }
        public CustomerStatus Status { get; set; } = CustomerStatus.Active;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        public bool IsDeleted { get; set; } = false;
    }
}
