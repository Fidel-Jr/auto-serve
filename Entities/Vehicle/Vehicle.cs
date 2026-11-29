using System;
using System.Collections.Generic;
using System.Text;
using CustomerEntity = AutoServe.Entities.Customer.Customer;

namespace AutoServe.Entities.Vehicle
{
    public class Vehicle
    {
        public int Id { get; set; }
        public string VehicleNo { get; set; }
        public int CustomerId { get; set; }
        public CustomerEntity? Customer { get; set; }
        public string PlateNumber { get; set; }
        public string Make { get; set; }
        public string Model { get; set; }
        public int ModelYear { get; set; }
        public VehicleType VehicleType { get; set; }
        public string Color { get; set; }
        public string ChassisNumber { get; set; }
        public int CurrentMileage { get; set; }
        public string AssignedDriver { get; set; }
        public VehicleStatus Status { get; set; } = VehicleStatus.Active;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        public bool IsDeleted { get; set; } = false;

    }
}
