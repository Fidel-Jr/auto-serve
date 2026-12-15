using AutoServe.Entities.Auth;
using AutoServe.Entities;
using BranchEntity = AutoServe.Entities.Branch.Branch;
using AutoServe.Entities.Customer;
using Microsoft.EntityFrameworkCore;
using AutoServe.Entities.Vehicle;
using AutoServe.Entities.Part;
using AutoServe.Entities.Technician;
using AutoServe.Entities.Service;
using AutoServe.Entities.RepairOrder;
using AutoServe.Entities.Billing;
using AutoServe.Entities.PointOfSale;

namespace AutoServe.Data
{
    public class AppDbContext : DbContext
    {
        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            StampUpdatedAt();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(
            bool acceptAllChangesOnSuccess,
            CancellationToken cancellationToken = default)
        {
            StampUpdatedAt();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        private void StampUpdatedAt()
        {
            var now = DateTime.UtcNow;

            foreach (var entry in ChangeTracker.Entries())
            {
                if (entry.State is not (EntityState.Added or EntityState.Modified))
                {
                    continue;
                }

                var updatedAt = entry.Metadata.FindProperty("UpdatedAt");
                if (updatedAt is null || updatedAt.ClrType != typeof(DateTime))
                {
                    continue;
                }

                if (entry.State == EntityState.Modified ||
                    (entry.CurrentValues[updatedAt] is DateTime dt && dt == default))
                {
                    entry.CurrentValues[updatedAt] = now;
                }
            }
        }

        public DbSet<Role> Roles { get; set; }
        public DbSet<User> Users { get; set; }
        public DbSet<Permission> Permissions { get; set; }
        public DbSet<RolePermission> RolePermissions { get; set; }
        public DbSet<BranchEntity> Branches { get; set; }
        public DbSet<Customer> Customers { get; set; }
        public DbSet<CustomerContacts> CustomerContacts { get; set; }
        public DbSet<DocumentSequence> DocumentSequences { get; set; }

        public DbSet<Vehicle> Vehicles { get; set; }
        public DbSet<Technician> Technicians { get; set; }
        public DbSet<ServiceCategory> ServiceCategories { get; set; }
        public DbSet<Service> Services { get; set; }

        public DbSet<Supplier> Suppliers { get; set; }
        public DbSet<PartCategory> PartCategories { get; set; }
        public DbSet<Part> Parts { get; set; }
        public DbSet<PartStock> PartStocks { get; set; }
        public DbSet<StockMovement> StockMovements { get; set; }
        public DbSet<PurchaseOrder> PurchaseOrders { get; set; }
        public DbSet<PurchaseOrderItem> PurchaseOrderItems { get; set; }
        public DbSet<RepairOrder> RepairOrders { get; set; }
        public DbSet<RepairOrderStatusHistory> RepairOrderStatusHistory { get; set; }
        public DbSet<Diagnosis> Diagnoses { get; set; }
        public DbSet<Estimate> Estimates { get; set; }
        public DbSet<EstimateApproval> EstimateApprovals { get; set; }
        public DbSet<RepairOrderLabor> RepairOrderLabor { get; set; }
        public DbSet<RepairOrderPart> RepairOrderParts { get; set; }
        public DbSet<ApprovalRequest> ApprovalRequests { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }
        public DbSet<Invoice> Invoices { get; set; }
        public DbSet<InvoiceItem> InvoiceItems { get; set; }
        public DbSet<Payment> Payments { get; set; }
        public DbSet<RefundVoid> RefundVoids { get; set; }
        public DbSet<PosTransaction> PosTransactions { get; set; }
        public DbSet<PosTransactionItem> PosTransactionItems { get; set; }
        public DbSet<Entities.System.SyncLog> SyncLogs { get; set; }
        public DbSet<Entities.System.BackupLog> BackupLogs { get; set; }

        public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
        {

        }
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<BranchEntity>(entity =>
            {
                entity.ToTable("Branches");

                entity.HasKey(b => b.Id);

                entity.Property(b => b.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(b => b.BranchCode)
                    .HasMaxLength(10)
                    .IsRequired();

                entity.HasIndex(b => b.BranchCode)
                    .IsUnique();

                entity.Property(b => b.StockAdjustmentThreshold)
                    .HasPrecision(10, 2)
                    .IsRequired();

                entity.Property(b => b.Name)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.Property(b => b.Address)
                    .HasMaxLength(255)
                    .IsRequired();

                entity.Property(b => b.ContactNumber)
                    .HasMaxLength(15);

                entity.Property(b => b.Status)
                    .IsRequired();

                entity.Property(b => b.CreatedAt)
                    .IsRequired();

                entity.Property(b => b.UpdatedAt)
                    .IsRequired();

                entity.Property(b => b.IsDeleted)
                    .IsRequired();

                entity.HasQueryFilter(b => !b.IsDeleted);
            });

            modelBuilder.Entity<DocumentSequence>(entity =>
            {
                entity.ToTable("DocumentSequences");

                entity.HasKey(d => d.Id);

                entity.Property(d => d.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(d => d.BranchId)
                    .IsRequired();

                entity.Property(d => d.DocumentType)
                    .HasMaxLength(20)
                    .IsRequired();

                entity.Property(d => d.Prefix)
                    .HasMaxLength(20)
                    .IsRequired();

                entity.Property(d => d.LastNumber)
                    .IsRequired();

                entity.Property(d => d.Padding)
                    .IsRequired();

                entity.Property(d => d.CreatedAt)
                    .IsRequired();

                entity.Property(d => d.UpdatedAt)
                    .IsRequired();

                entity.Property(d => d.IsDeleted)
                    .IsRequired();

                entity.HasIndex(d => new { d.DocumentType, d.BranchId })
                    .IsUnique();

                entity.HasOne(d => d.Branch)
                    .WithMany()
                    .HasForeignKey(d => d.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasQueryFilter(d => !d.IsDeleted);
            });

            modelBuilder.Entity<Customer>(entity =>
            {
                entity.ToTable("Customers");

                entity.HasKey(c => c.Id);

                entity.Property(c => c.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(c => c.CustomerNo)
                    .HasMaxLength(20)
                    .IsRequired();

                entity.Property(c => c.CustomerType)
                    .IsRequired();

                entity.Property(c => c.Name)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.Property(c => c.ContactNumber)
                    .HasMaxLength(15)
                    .IsRequired();

                entity.Property(c => c.Email)
                    .HasMaxLength(70);

                entity.Property(c => c.Address)
                    .HasMaxLength(255);

                entity.Property(c => c.PaymentTerm)
                    .IsRequired();

                entity.Property(c => c.AllowAccount)
                    .IsRequired();

                entity.Property(c => c.PaymentTermsDays)
                    .IsRequired();

                entity.Property(c => c.CreditLimit)
                    .HasPrecision(12, 2);

                entity.Property(c => c.Note)
                    .HasMaxLength(255);

                entity.Property(c => c.Status)
                    .IsRequired();

                entity.Property(c => c.CreatedAt)
                    .IsRequired();

                entity.Property(c => c.UpdatedAt)
                    .IsRequired();

                entity.Property(c => c.IsDeleted)
                    .IsRequired();

                entity.HasIndex(c => c.CustomerNo)
                    .IsUnique();

                entity.HasQueryFilter(c => !c.IsDeleted);
            });

            modelBuilder.Entity<CustomerContacts>(entity =>
            {
                entity.ToTable("CustomerContacts");

                entity.HasKey(c => c.Id);

                entity.Property(c => c.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(c => c.CustomerId)
                    .IsRequired();

                entity.Property(c => c.FullName)
                    .HasMaxLength(70)
                    .IsRequired();

                entity.Property(c => c.Position)
                    .HasMaxLength(50);

                entity.Property(c => c.ContactNumber)
                    .HasMaxLength(15)
                    .IsRequired();

                entity.Property(c => c.Email)
                    .HasMaxLength(70);

                entity.Property(c => c.CanApproveRepairs)
                    .IsRequired();

                entity.Property(c => c.IsPrimary)
                    .IsRequired();

                entity.Property(c => c.CreatedAt)
                    .IsRequired();

                entity.Property(c => c.UpdatedAt)
                    .IsRequired();

                entity.Property(c => c.IsDeleted)
                    .IsRequired();

                entity.HasOne(c => c.Customer)
                    .WithMany()
                    .HasForeignKey(c => c.CustomerId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasQueryFilter(c => !c.IsDeleted);
            });

            modelBuilder.Entity<Vehicle>(entity =>
            {
                entity.ToTable("Vehicles");

                entity.HasKey(v => v.Id);

                entity.Property(v => v.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(v => v.VehicleNo)
                    .HasMaxLength(20)
                    .IsRequired();

                entity.Property(v => v.CustomerId)
                    .IsRequired();

                entity.Property(v => v.PlateNumber)
                    .HasMaxLength(15)
                    .IsRequired();

                entity.Property(v => v.Make)
                    .HasMaxLength(50)
                    .IsRequired();

                entity.Property(v => v.Model)
                    .HasMaxLength(50)
                    .IsRequired();

                entity.Property(v => v.ModelYear)
                    .IsRequired();

                entity.Property(v => v.VehicleType)
                    .IsRequired();

                entity.Property(v => v.Color)
                    .HasMaxLength(30);

                entity.Property(v => v.ChassisNumber)
                    .HasMaxLength(30);

                entity.Property(v => v.CurrentMileage);

                entity.Property(v => v.AssignedDriver)
                    .HasMaxLength(70);

                entity.Property(v => v.Status)
                    .IsRequired();

                entity.Property(v => v.CreatedAt)
                    .IsRequired();

                entity.Property(v => v.UpdatedAt)
                    .IsRequired();

                entity.Property(v => v.IsDeleted)
                    .IsRequired();

                entity.HasIndex(v => v.VehicleNo)
                    .IsUnique();

                entity.HasIndex(v => v.PlateNumber)
                    .IsUnique();

                entity.HasOne(v => v.Customer)
                    .WithMany()
                    .HasForeignKey(v => v.CustomerId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasQueryFilter(v => !v.IsDeleted);
            });

            modelBuilder.Entity<Technician>(entity =>
            {
                entity.ToTable("Technicians");

                entity.HasKey(t => t.Id);

                entity.Property(t => t.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(t => t.BranchId)
                    .IsRequired();

                entity.Property(t => t.TechnicianNo)
                    .HasMaxLength(20)
                    .IsRequired();

                entity.Property(t => t.FirstName)
                    .HasMaxLength(50)
                    .IsRequired();

                entity.Property(t => t.LastName)
                    .HasMaxLength(50)
                    .IsRequired();

                entity.Property(t => t.ContactNumber)
                    .HasMaxLength(20);

                entity.Property(t => t.Specialization)
                    .HasMaxLength(100);

                entity.Property(t => t.DateHired)
                    .HasColumnType("date");

                entity.Property(t => t.Status)
                    .IsRequired();

                entity.Property(t => t.CreatedAt)
                    .IsRequired();

                entity.Property(t => t.UpdatedAt)
                    .IsRequired();

                entity.Property(t => t.IsDeleted)
                    .IsRequired();

                entity.HasIndex(t => t.TechnicianNo)
                    .IsUnique();

                entity.HasOne(t => t.Branch)
                    .WithMany()
                    .HasForeignKey(t => t.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasQueryFilter(t => !t.IsDeleted);
            });

            modelBuilder.Entity<ServiceCategory>(entity =>
            {
                entity.ToTable("ServiceCategories");

                entity.HasKey(c => c.Id);

                entity.Property(c => c.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(c => c.Name)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.Property(c => c.Description)
                    .HasMaxLength(255);

                entity.Property(c => c.CreatedAt)
                    .IsRequired();

                entity.Property(c => c.UpdatedAt)
                    .IsRequired();

                entity.Property(c => c.IsDeleted)
                    .IsRequired();

                entity.HasIndex(c => c.Name)
                    .IsUnique();

                entity.HasQueryFilter(c => !c.IsDeleted);
            });

            modelBuilder.Entity<Service>(entity =>
            {
                entity.ToTable("Services");

                entity.HasKey(s => s.Id);

                entity.Property(s => s.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(s => s.ServiceCode)
                    .HasMaxLength(20)
                    .IsRequired();

                entity.Property(s => s.CategoryId)
                    .IsRequired();

                entity.Property(s => s.Name)
                    .HasMaxLength(150)
                    .IsRequired();

                entity.Property(s => s.Description)
                    .HasMaxLength(255);

                entity.Property(s => s.StandardHours)
                    .HasPrecision(5, 2)
                    .IsRequired();

                entity.Property(s => s.LaborRate)
                    .HasPrecision(10, 2)
                    .IsRequired();

                entity.Property(s => s.Status)
                    .IsRequired();

                entity.Property(s => s.CreatedAt)
                    .IsRequired();

                entity.Property(s => s.UpdatedAt)
                    .IsRequired();

                entity.Property(s => s.IsDeleted)
                    .IsRequired();

                entity.HasIndex(s => s.ServiceCode)
                    .IsUnique();

                entity.HasOne(s => s.Category)
                    .WithMany()
                    .HasForeignKey(s => s.CategoryId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasQueryFilter(s => !s.IsDeleted);
            });

            modelBuilder.Entity<PartCategory>(entity =>
            {
                entity.ToTable("PartCategories");

                entity.HasKey(c => c.Id);

                entity.Property(c => c.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(c => c.Name)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.Property(c => c.Description)
                    .HasMaxLength(255);

                entity.Property(c => c.CreatedAt)
                    .IsRequired();

                entity.Property(c => c.UpdatedAt)
                    .IsRequired();

                entity.Property(c => c.IsDeleted)
                    .IsRequired();

                entity.HasIndex(c => c.Name)
                    .IsUnique();

                entity.HasQueryFilter(c => !c.IsDeleted);
            });

            modelBuilder.Entity<Supplier>(entity =>
            {
                entity.ToTable("Suppliers");

                entity.HasKey(s => s.Id);

                entity.Property(s => s.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(s => s.Name)
                    .HasMaxLength(100)
                    .IsRequired();

                entity.Property(s => s.ContactPerson)
                    .HasMaxLength(70);

                entity.Property(s => s.ContactNumber)
                    .HasMaxLength(15)
                    .IsRequired();

                entity.Property(s => s.Email)
                    .HasMaxLength(70);

                entity.Property(s => s.Address)
                    .HasMaxLength(255);

                entity.Property(s => s.Status)
                    .IsRequired();

                entity.Property(s => s.CreatedAt)
                    .IsRequired();

                entity.Property(s => s.UpdatedAt)
                    .IsRequired();

                entity.Property(s => s.IsDeleted)
                    .IsRequired();

                entity.HasIndex(s => s.Name)
                    .IsUnique();

                entity.HasQueryFilter(s => !s.IsDeleted);
            });

            modelBuilder.Entity<Part>(entity =>
            {
                entity.ToTable("Parts");

                entity.HasKey(p => p.Id);

                entity.Property(p => p.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(p => p.PartNo)
                    .HasColumnName("PartNumber")
                    .HasMaxLength(30)
                    .IsRequired();

                entity.Property(p => p.CategoryId)
                    .IsRequired();

                entity.Property(p => p.Name)
                    .HasMaxLength(150)
                    .IsRequired();

                entity.Property(p => p.Description)
                    .HasMaxLength(255);

                entity.Property(p => p.Brand)
                    .HasMaxLength(50);

                entity.Property(p => p.Unit)
                    .HasMaxLength(20)
                    .IsRequired();

                entity.Property(p => p.CostPrice)
                    .HasPrecision(10, 2)
                    .IsRequired();

                entity.Property(p => p.SellingPrice)
                    .HasPrecision(10, 2)
                    .IsRequired();

                entity.Property(p => p.SupplierId)
                    .IsRequired(false);

                entity.Property(p => p.Status)
                    .IsRequired();

                entity.Property(p => p.CreatedAt)
                    .IsRequired();

                entity.Property(p => p.UpdatedAt)
                    .IsRequired();

                entity.Property(p => p.IsDeleted)
                    .IsRequired();

                entity.HasIndex(p => p.PartNo)
                    .IsUnique();

                entity.HasOne(p => p.Category)
                    .WithMany()
                    .HasForeignKey(p => p.CategoryId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(p => p.Supplier)
                    .WithMany()
                    .HasForeignKey(p => p.SupplierId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasQueryFilter(p => !p.IsDeleted);
            });

            modelBuilder.Entity<PartStock>(entity =>
            {
                entity.ToTable("PartStocks");

                entity.HasKey(s => s.Id);

                entity.Property(s => s.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(s => s.PartId)
                    .IsRequired();

                entity.Property(s => s.BranchId)
                    .IsRequired();

                entity.Property(s => s.QuantityOnHand)
                    .IsRequired();

                entity.Property(s => s.ReorderLevel)
                    .IsRequired();

                entity.Property(s => s.CreatedAt)
                    .IsRequired();

                entity.Property(s => s.UpdatedAt)
                    .IsRequired();

                entity.Property(s => s.IsDeleted)
                    .IsRequired();

                entity.HasIndex(s => new { s.PartId, s.BranchId })
                    .IsUnique();

                entity.HasOne(s => s.Part)
                    .WithMany(p => p.Stocks)
                    .HasForeignKey(s => s.PartId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(s => s.Branch)
                    .WithMany()
                    .HasForeignKey(s => s.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasQueryFilter(s => !s.IsDeleted);
            });

            modelBuilder.Entity<StockMovement>(entity =>
            {
                entity.ToTable("StockMovements");

                entity.HasKey(m => m.Id);

                entity.Property(m => m.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(m => m.BranchId)
                    .IsRequired();

                entity.Property(m => m.PartId)
                    .IsRequired();

                entity.Property(m => m.MovementType)
                    .IsRequired();

                entity.Property(m => m.QuantityChange)
                    .IsRequired();

                entity.Property(m => m.QuantityAfter)
                    .IsRequired();

                entity.Property(m => m.UnitCost)
                    .HasPrecision(10, 2)
                    .IsRequired(false);

                entity.Property(m => m.ReferenceType)
                    .IsRequired();

                entity.Property(m => m.ReferenceId)
                    .IsRequired(false);

                entity.Property(m => m.Reason)
                    .HasMaxLength(255)
                    .IsRequired(false);

                entity.Property(m => m.PerformedBy)
                    .IsRequired();

                entity.Property(m => m.ApprovedBy)
                    .IsRequired(false);

                entity.Property(m => m.CreatedAt)
                    .IsRequired();

                entity.HasOne(m => m.Branch)
                    .WithMany()
                    .HasForeignKey(m => m.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(m => m.Part)
                    .WithMany()
                    .HasForeignKey(m => m.PartId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(m => m.PerformedByUser)
                    .WithMany()
                    .HasForeignKey(m => m.PerformedBy)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(m => m.ApprovedByUser)
                    .WithMany()
                    .HasForeignKey(m => m.ApprovedBy)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<PurchaseOrder>(entity =>
            {
                entity.ToTable("PurchaseOrders");

                entity.HasKey(p => p.Id);

                entity.Property(p => p.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(p => p.BranchId)
                    .IsRequired();

                entity.Property(p => p.PoNumber)
                    .HasMaxLength(20)
                    .IsRequired();

                entity.Property(p => p.SupplierId)
                    .IsRequired();

                entity.Property(p => p.RepairOrderId)
                    .IsRequired(false);

                entity.Property(p => p.Status)
                    .IsRequired();

                entity.Property(p => p.CreatedBy)
                    .IsRequired();

                entity.Property(p => p.ApprovedBy)
                    .IsRequired(false);

                entity.Property(p => p.ApprovedAt)
                    .IsRequired(false);

                entity.Property(p => p.OrderDate)
                    .IsRequired(false);

                entity.Property(p => p.ExpectedDate)
                    .IsRequired(false);

                entity.Property(p => p.ReceivedDate)
                    .IsRequired(false);

                entity.Property(p => p.TotalCost)
                    .HasPrecision(10, 2)
                    .IsRequired();

                entity.Property(p => p.Notes)
                    .HasMaxLength(255)
                    .IsRequired(false);

                entity.Property(p => p.CreatedAt)
                    .IsRequired();

                entity.Property(p => p.UpdatedAt)
                    .IsRequired();

                entity.Property(p => p.IsDeleted)
                    .IsRequired();

                entity.HasIndex(p => p.PoNumber)
                    .IsUnique();

                entity.HasOne(p => p.Branch)
                    .WithMany()
                    .HasForeignKey(p => p.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(p => p.Supplier)
                    .WithMany()
                    .HasForeignKey(p => p.SupplierId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(p => p.RepairOrder)
                    .WithMany()
                    .HasForeignKey(p => p.RepairOrderId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(p => p.CreatedByUser)
                    .WithMany()
                    .HasForeignKey(p => p.CreatedBy)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(p => p.ApprovedByUser)
                    .WithMany()
                    .HasForeignKey(p => p.ApprovedBy)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasQueryFilter(p => !p.IsDeleted);
            });

            modelBuilder.Entity<PurchaseOrderItem>(entity =>
            {
                entity.ToTable("PurchaseOrderItems");

                entity.HasKey(i => i.Id);

                entity.Property(i => i.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(i => i.PurchaseOrderId)
                    .IsRequired();

                entity.Property(i => i.PartId)
                    .IsRequired(false);

                entity.Property(i => i.RepairOrderPartId)
                    .IsRequired(false);

                entity.Property(i => i.Description)
                    .HasMaxLength(255)
                    .IsRequired();

                entity.Property(i => i.QuantityOrdered)
                    .IsRequired();

                entity.Property(i => i.QuantityReceived)
                    .IsRequired();

                entity.Property(i => i.UnitCost)
                    .HasPrecision(10, 2)
                    .IsRequired();

                entity.Property(i => i.LineTotal)
                    .HasPrecision(10, 2)
                    .IsRequired();

                entity.Property(i => i.CreatedAt)
                    .IsRequired();

                entity.Property(i => i.UpdatedAt)
                    .IsRequired();

                entity.Property(i => i.IsDeleted)
                    .IsRequired();

                entity.HasOne(i => i.PurchaseOrder)
                    .WithMany(p => p.Items)
                    .HasForeignKey(i => i.PurchaseOrderId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(i => i.Part)
                    .WithMany()
                    .HasForeignKey(i => i.PartId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(i => i.RepairOrderPart)
                    .WithMany()
                    .HasForeignKey(i => i.RepairOrderPartId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasQueryFilter(i => !i.IsDeleted);
            });

            modelBuilder.Entity<RepairOrder>(entity =>
            {
                entity.ToTable("RepairOrders");
                entity.HasKey(r => r.Id);
                entity.Property(r => r.Id).ValueGeneratedOnAdd();
                entity.Property(r => r.RoNumber).HasMaxLength(20).IsRequired();
                entity.Property(r => r.Complaint).HasMaxLength(500).IsRequired();
                entity.Property(r => r.RequestedService).HasMaxLength(255).IsRequired();
                entity.Property(r => r.CancelReason).HasMaxLength(255);
                entity.Property(r => r.CompletionNote).HasMaxLength(1000);
                entity.Property(r => r.BranchId).IsRequired();
                entity.Property(r => r.CustomerId).IsRequired();
                entity.Property(r => r.VehicleId).IsRequired();
                entity.Property(r => r.CreatedBy).IsRequired();
                entity.Property(r => r.CreatedAt).IsRequired();
                entity.Property(r => r.UpdatedAt).IsRequired();
                entity.Property(r => r.IsDeleted).IsRequired();
                entity.HasIndex(r => r.RoNumber).IsUnique();
                entity.HasOne(r => r.Branch).WithMany().HasForeignKey(r => r.BranchId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(r => r.Customer).WithMany().HasForeignKey(r => r.CustomerId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(r => r.Vehicle).WithMany().HasForeignKey(r => r.VehicleId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(r => r.Contact).WithMany().HasForeignKey(r => r.ContactId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(r => r.Technician).WithMany().HasForeignKey(r => r.TechnicianId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(r => r.CompletedByUser).WithMany().HasForeignKey(r => r.CompletedBy).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(r => r.CreatedByUser).WithMany().HasForeignKey(r => r.CreatedBy).OnDelete(DeleteBehavior.Restrict);
                entity.HasQueryFilter(r => !r.IsDeleted);
            });

            modelBuilder.Entity<RepairOrderStatusHistory>(entity =>
            {
                entity.ToTable("RepairOrderStatusHistory");
                entity.HasKey(h => h.Id);
                entity.Property(h => h.Id).ValueGeneratedOnAdd();
                entity.Property(h => h.RepairOrderId).IsRequired();
                entity.Property(h => h.ToStatus).IsRequired();
                entity.Property(h => h.ChangedBy).IsRequired();
                entity.Property(h => h.Remarks).HasMaxLength(255);
                entity.Property(h => h.CreatedAt).IsRequired();
                entity.HasOne(h => h.RepairOrder).WithMany().HasForeignKey(h => h.RepairOrderId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(h => h.ChangedByUser).WithMany().HasForeignKey(h => h.ChangedBy).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Diagnosis>(entity =>
            {
                entity.ToTable("Diagnoses");
                entity.HasKey(d => d.Id);
                entity.Property(d => d.Id).ValueGeneratedOnAdd();
                entity.Property(d => d.RepairOrderId).IsRequired();
                entity.Property(d => d.TechnicianId).IsRequired();
                entity.Property(d => d.EncodedBy).IsRequired();
                entity.Property(d => d.Findings).HasMaxLength(1000).IsRequired();
                entity.Property(d => d.Notes).HasMaxLength(500);
                entity.Property(d => d.CreatedAt).IsRequired();
                entity.Property(d => d.UpdatedAt).IsRequired();
                entity.Property(d => d.IsDeleted).IsRequired();
                entity.HasOne(d => d.RepairOrder).WithMany().HasForeignKey(d => d.RepairOrderId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(d => d.Technician).WithMany().HasForeignKey(d => d.TechnicianId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(d => d.EncodedByUser).WithMany().HasForeignKey(d => d.EncodedBy).OnDelete(DeleteBehavior.Restrict);
                entity.HasQueryFilter(d => !d.IsDeleted);
            });

            modelBuilder.Entity<Estimate>(entity =>
            {
                entity.ToTable("Estimates");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).ValueGeneratedOnAdd();
                entity.Property(e => e.EstimateNo).HasMaxLength(20).IsRequired();
                entity.Property(e => e.RepairOrderId).IsRequired();
                entity.Property(e => e.PreparedBy).IsRequired();
                entity.Property(e => e.PartsSubtotal).HasPrecision(10, 2).IsRequired();
                entity.Property(e => e.LaborSubtotal).HasPrecision(10, 2).IsRequired();
                entity.Property(e => e.DiscountAmount).HasPrecision(10, 2).IsRequired();
                entity.Property(e => e.DiscountReason).HasMaxLength(255);
                entity.Property(e => e.VatRate).HasPrecision(5, 2).IsRequired();
                entity.Property(e => e.VatAmount).HasPrecision(10, 2).IsRequired();
                entity.Property(e => e.TotalAmount).HasPrecision(10, 2).IsRequired();
                entity.Property(e => e.RevisionReason).HasMaxLength(255);
                entity.Property(e => e.Notes).HasMaxLength(255);
                entity.Property(e => e.CreatedAt).IsRequired();
                entity.Property(e => e.UpdatedAt).IsRequired();
                entity.Property(e => e.IsDeleted).IsRequired();
                entity.HasIndex(e => e.EstimateNo).IsUnique();
                entity.HasIndex(e => new { e.RepairOrderId, e.VersionNo }).IsUnique();
                entity.HasOne(e => e.RepairOrder).WithMany().HasForeignKey(e => e.RepairOrderId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(e => e.PreparedByUser).WithMany().HasForeignKey(e => e.PreparedBy).OnDelete(DeleteBehavior.Restrict);
                entity.HasQueryFilter(e => !e.IsDeleted);
            });

            modelBuilder.Entity<EstimateApproval>(entity =>
            {
                entity.ToTable("EstimateApprovals");
                entity.HasKey(a => a.Id);
                entity.Property(a => a.Id).ValueGeneratedOnAdd();
                entity.Property(a => a.EstimateId).IsRequired();
                entity.Property(a => a.Decision).HasMaxLength(20).IsRequired();
                entity.Property(a => a.ApprovedByName).HasMaxLength(70);
                entity.Property(a => a.ApprovedByRole).HasMaxLength(50);
                entity.Property(a => a.RecordedBy).IsRequired();
                entity.Property(a => a.Remarks).HasMaxLength(255);
                entity.Property(a => a.FollowUpDate);
                entity.Property(a => a.CreatedAt).IsRequired();
                entity.HasOne(a => a.Estimate).WithMany().HasForeignKey(a => a.EstimateId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(a => a.Contact).WithMany().HasForeignKey(a => a.ContactId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(a => a.RecordedByUser).WithMany().HasForeignKey(a => a.RecordedBy).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<RepairOrderLabor>(entity =>
            {
                entity.ToTable("RepairOrderLabor");
                entity.HasKey(l => l.Id);
                entity.Property(l => l.Id).ValueGeneratedOnAdd();
                entity.Property(l => l.RepairOrderId).IsRequired();
                entity.Property(l => l.EstimateId).IsRequired();
                entity.Property(l => l.Description).HasMaxLength(255).IsRequired();
                entity.Property(l => l.EstimatedHours).HasPrecision(5, 2).IsRequired();
                entity.Property(l => l.ActualHours).HasPrecision(5, 2);
                entity.Property(l => l.LaborRate).HasPrecision(10, 2);
                entity.Property(l => l.LineTotal).HasPrecision(10, 2);
                entity.Property(l => l.EncodedBy).IsRequired();
                entity.Property(l => l.CreatedAt).IsRequired();
                entity.Property(l => l.UpdatedAt).IsRequired();
                entity.Property(l => l.IsDeleted).IsRequired();
                entity.HasOne(l => l.RepairOrder).WithMany().HasForeignKey(l => l.RepairOrderId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(l => l.Estimate).WithMany().HasForeignKey(l => l.EstimateId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(l => l.Service).WithMany().HasForeignKey(l => l.ServiceId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(l => l.Technician).WithMany().HasForeignKey(l => l.TechnicianId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(l => l.EncodedByUser).WithMany().HasForeignKey(l => l.EncodedBy).OnDelete(DeleteBehavior.Restrict);
                entity.HasQueryFilter(l => !l.IsDeleted);
            });

            modelBuilder.Entity<RepairOrderPart>(entity =>
            {
                entity.ToTable("RepairOrderParts");
                entity.HasKey(p => p.Id);
                entity.Property(p => p.Id).ValueGeneratedOnAdd();
                entity.Property(p => p.RepairOrderId).IsRequired();
                entity.Property(p => p.EstimateId).IsRequired();
                entity.Property(p => p.Description).HasMaxLength(255).IsRequired();
                entity.Property(p => p.Quantity).IsRequired();
                entity.Property(p => p.QuantityIssued).IsRequired();
                entity.Property(p => p.QuantityUsed).IsRequired();
                entity.Property(p => p.UnitPrice).HasPrecision(10, 2);
                entity.Property(p => p.LineTotal).HasPrecision(10, 2);
                entity.Property(p => p.EncodedBy).IsRequired();
                entity.Property(p => p.CreatedAt).IsRequired();
                entity.Property(p => p.UpdatedAt).IsRequired();
                entity.Property(p => p.IsDeleted).IsRequired();
                entity.HasOne(p => p.RepairOrder).WithMany().HasForeignKey(p => p.RepairOrderId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(p => p.Estimate).WithMany().HasForeignKey(p => p.EstimateId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(p => p.Part).WithMany().HasForeignKey(p => p.PartId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(p => p.IssuedToTechnician).WithMany().HasForeignKey(p => p.IssuedToTechnicianId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(p => p.IssuedByUser).WithMany().HasForeignKey(p => p.IssuedBy).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(p => p.EncodedByUser).WithMany().HasForeignKey(p => p.EncodedBy).OnDelete(DeleteBehavior.Restrict);
                entity.HasQueryFilter(p => !p.IsDeleted);
            });

            modelBuilder.Entity<ApprovalRequest>(entity =>
            {
                entity.ToTable("ApprovalRequests");
                entity.HasKey(a => a.Id);
                entity.Property(a => a.Id).ValueGeneratedOnAdd();
                entity.Property(a => a.BranchId).IsRequired();
                entity.Property(a => a.ReferenceId).IsRequired();
                entity.Property(a => a.PartId).IsRequired(false);
                entity.Property(a => a.MovementType).IsRequired(false);
                entity.Property(a => a.QuantityChange).IsRequired(false);
                entity.Property(a => a.Amount).HasPrecision(10, 2).IsRequired();
                entity.Property(a => a.Reason).HasMaxLength(255).IsRequired();
                entity.Property(a => a.RequestedBy).IsRequired();
                entity.Property(a => a.DecisionRemarks).HasMaxLength(255);
                entity.Property(a => a.IsSelfApproved).IsRequired();
                entity.Property(a => a.CreatedAt).IsRequired();
                entity.Property(a => a.UpdatedAt).IsRequired();
                entity.Property(a => a.IsDeleted).IsRequired();
                entity.HasOne(a => a.Branch).WithMany().HasForeignKey(a => a.BranchId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(a => a.Part).WithMany().HasForeignKey(a => a.PartId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(a => a.RequestedByUser).WithMany().HasForeignKey(a => a.RequestedBy).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(a => a.DecidedByUser).WithMany().HasForeignKey(a => a.DecidedBy).OnDelete(DeleteBehavior.Restrict);
                entity.HasQueryFilter(a => !a.IsDeleted);
            });

            modelBuilder.Entity<AuditLog>(entity =>
            {
                entity.ToTable("AuditLogs");
                entity.HasKey(a => a.Id);
                entity.Property(a => a.Id).ValueGeneratedOnAdd();
                entity.Property(a => a.BranchId).IsRequired();
                entity.Property(a => a.Action).HasMaxLength(30).IsRequired();
                entity.Property(a => a.TableName).HasMaxLength(100).IsRequired();
                entity.Property(a => a.RecordId).IsRequired();
                entity.Property(a => a.RecordLabel).HasMaxLength(50).IsRequired();
                entity.Property(a => a.Description).HasMaxLength(500).IsRequired();
                if (Database.IsSqlServer())
                {
                    entity.Property(a => a.OldValues).HasColumnType("nvarchar(max)");
                    entity.Property(a => a.NewValues).HasColumnType("nvarchar(max)");
                }
                entity.Property(a => a.CreatedAt).IsRequired();
                entity.HasOne(a => a.Branch).WithMany().HasForeignKey(a => a.BranchId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(a => a.User).WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Role>(entity =>
            {
                entity.ToTable("Roles");

                entity.HasKey(r => r.Id);

                entity.Property(r => r.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(r => r.Name)
                    .HasMaxLength(50)
                    .IsRequired();

                entity.Property(r => r.Description)
                    .HasMaxLength(255)
                    .IsRequired();

                entity.Property(r => r.IsSystem)
                    .IsRequired();

                entity.Property(r => r.CreatedAt)
                    .IsRequired();

                entity.Property(r => r.UpdatedAt)
                    .IsRequired();

                entity.Property(r => r.IsDeleted)
                    .IsRequired();

                entity.HasIndex(r => r.Name)
                    .IsUnique();

                entity.HasQueryFilter(r => !r.IsDeleted);
            });

            modelBuilder.Entity<User>(entity =>
            {
                entity.ToTable("Users");

                entity.HasKey(u => u.Id);

                entity.Property(u => u.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(u => u.BranchId)
                    .IsRequired();

                entity.Property(u => u.Username)
                    .HasMaxLength(50)
                    .IsRequired();

                entity.Property(u => u.PasswordHash)
                    .HasMaxLength(255)
                    .IsRequired();

                entity.Property(u => u.FullName)
                    .HasMaxLength(70)
                    .IsRequired();

                entity.Property(u => u.ContactNumber)
                    .HasMaxLength(15)
                    .IsRequired(false);

                entity.Property(u => u.Status)
                    .IsRequired();

                entity.Property(u => u.CreatedAt)
                    .IsRequired();

                entity.Property(u => u.UpdatedAt)
                    .IsRequired();

                entity.Property(u => u.IsDeleted)
                    .IsRequired();

                entity.HasIndex(u => u.Username)
                    .IsUnique();

                entity.HasOne(u => u.Role)
                    .WithMany()
                    .HasForeignKey(u => u.RoleId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(u => u.Branch)
                    .WithMany()
                    .HasForeignKey(u => u.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(u => u.CreatedByUser)
                    .WithMany()
                    .HasForeignKey(u => u.CreatedBy)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasQueryFilter(u => !u.IsDeleted);
            });

            modelBuilder.Entity<Permission>(entity =>
            {
                entity.ToTable("Permissions");

                entity.HasKey(p => p.Id);

                entity.Property(p => p.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(p => p.Code)
                    .HasMaxLength(50)
                    .IsRequired();

                entity.Property(p => p.Action)
                    .HasMaxLength(50)
                    .IsRequired();

                entity.Property(p => p.Description)
                    .HasMaxLength(255);

                entity.Property(p => p.CreatedAt)
                    .IsRequired();

                entity.Property(p => p.UpdatedAt)
                    .IsRequired();

                entity.Property(p => p.IsDeleted)
                    .IsRequired();

                entity.HasIndex(p => p.Code)
                    .IsUnique();

                entity.HasQueryFilter(p => !p.IsDeleted);
            });

            modelBuilder.Entity<RolePermission>(entity =>
            {
                entity.ToTable("RolePermissions");

                entity.HasKey(rp => rp.Id);

                entity.Property(rp => rp.Id)
                    .ValueGeneratedOnAdd();

                entity.Property(rp => rp.RequiresOwnerApproval)
                    .IsRequired();

                entity.Property(rp => rp.CreatedAt)
                    .IsRequired();

                entity.Property(rp => rp.UpdatedAt)
                    .IsRequired();

                entity.Property(rp => rp.IsDeleted)
                    .IsRequired();

                entity.HasOne(rp => rp.Role)
                    .WithMany()
                    .HasForeignKey(rp => rp.RoleId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(rp => rp.Permission)
                    .WithMany()
                    .HasForeignKey(rp => rp.PermissionId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasQueryFilter(rp => !rp.IsDeleted);
            });

            modelBuilder.Entity<Invoice>(entity =>
            {
                entity.ToTable("Invoices");
                entity.HasKey(i => i.Id);
                entity.Property(i => i.Id).ValueGeneratedOnAdd();
                entity.Property(i => i.BranchId).IsRequired();
                entity.Property(i => i.InvoiceNo).HasMaxLength(20).IsRequired();
                entity.Property(i => i.RepairOrderId).IsRequired(false);
                entity.Property(i => i.CustomerId).IsRequired(false);
                entity.Property(i => i.PosTransactionId).IsRequired(false);
                entity.Property(i => i.IssuedBy).IsRequired();
                entity.Property(i => i.InvoiceDate).IsRequired();
                entity.Property(i => i.DueDate).IsRequired(false);
                entity.Property(i => i.BillingType).IsRequired();
                entity.Property(i => i.PartsSubtotal).HasPrecision(10, 2).IsRequired();
                entity.Property(i => i.LaborSubtotal).HasPrecision(10, 2).IsRequired();
                entity.Property(i => i.DiscountAmount).HasPrecision(10, 2).IsRequired();
                entity.Property(i => i.DiscountReason).HasMaxLength(255).IsRequired(false);
                entity.Property(i => i.VatRate).HasPrecision(5, 2).IsRequired();
                entity.Property(i => i.VatAmount).HasPrecision(10, 2).IsRequired();
                entity.Property(i => i.TotalAmount).HasPrecision(10, 2).IsRequired();
                entity.Property(i => i.AmountPaid).HasPrecision(10, 2).IsRequired();
                entity.Property(i => i.Balance).HasPrecision(10, 2).IsRequired();
                entity.Property(i => i.PaymentStatus).IsRequired();
                entity.Property(i => i.Notes).HasMaxLength(255).IsRequired(false);
                entity.Property(i => i.CreatedAt).IsRequired();
                entity.Property(i => i.UpdatedAt).IsRequired();
                entity.Property(i => i.IsDeleted).IsRequired();
                entity.HasIndex(i => i.InvoiceNo).IsUnique();
                entity.HasIndex(i => i.RepairOrderId);
                entity.HasOne(i => i.Branch).WithMany().HasForeignKey(i => i.BranchId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(i => i.RepairOrder).WithMany().HasForeignKey(i => i.RepairOrderId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(i => i.Customer).WithMany().HasForeignKey(i => i.CustomerId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(i => i.PosTransaction).WithMany().HasForeignKey(i => i.PosTransactionId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(i => i.IssuedByUser).WithMany().HasForeignKey(i => i.IssuedBy).OnDelete(DeleteBehavior.Restrict);
                entity.HasQueryFilter(i => !i.IsDeleted);
            });

            modelBuilder.Entity<InvoiceItem>(entity =>
            {
                entity.ToTable("InvoiceItems");
                entity.HasKey(i => i.Id);
                entity.Property(i => i.Id).ValueGeneratedOnAdd();
                entity.Property(i => i.InvoiceId).IsRequired();
                entity.Property(i => i.ItemType).HasMaxLength(10).IsRequired();
                entity.Property(i => i.RepairOrderLaborId).IsRequired(false);
                entity.Property(i => i.RepairOrderPartId).IsRequired(false);
                entity.Property(i => i.Description).HasMaxLength(255).IsRequired();
                entity.Property(i => i.Quantity).HasPrecision(7, 2).IsRequired();
                entity.Property(i => i.UnitPrice).HasPrecision(10, 2).IsRequired();
                entity.Property(i => i.LineTotal).HasPrecision(10, 2).IsRequired();
                entity.Property(i => i.CreatedAt).IsRequired();
                entity.Property(i => i.UpdatedAt).IsRequired();
                entity.Property(i => i.IsDeleted).IsRequired();
                entity.HasOne(i => i.Invoice).WithMany(i => i.Items).HasForeignKey(i => i.InvoiceId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(i => i.RepairOrderLabor).WithMany().HasForeignKey(i => i.RepairOrderLaborId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(i => i.RepairOrderPart).WithMany().HasForeignKey(i => i.RepairOrderPartId).OnDelete(DeleteBehavior.Restrict);
                entity.HasQueryFilter(i => !i.IsDeleted);
            });

            modelBuilder.Entity<Payment>(entity =>
            {
                entity.ToTable("Payments");
                entity.HasKey(p => p.Id);
                entity.Property(p => p.Id).ValueGeneratedOnAdd();
                entity.Property(p => p.PaymentNo).HasMaxLength(20).IsRequired();
                entity.Property(p => p.InvoiceId).IsRequired();
                entity.Property(p => p.Amount).HasPrecision(10, 2).IsRequired();
                entity.Property(p => p.PaymentMethod).IsRequired();
                entity.Property(p => p.ReferenceNumber).HasMaxLength(50).IsRequired(false);
                entity.Property(p => p.AmountTendered).HasPrecision(10, 2).IsRequired(false);
                entity.Property(p => p.ChangeGiven).HasPrecision(10, 2).IsRequired(false);
                entity.Property(p => p.PaidBy).HasMaxLength(70).IsRequired(false);
                entity.Property(p => p.ReceivedBy).IsRequired();
                entity.Property(p => p.PaidAt).IsRequired();
                entity.Property(p => p.Status).IsRequired();
                entity.Property(p => p.Remarks).HasMaxLength(255).IsRequired(false);
                entity.Property(p => p.CreatedAt).IsRequired();
                entity.Property(p => p.UpdatedAt).IsRequired();
                entity.Property(p => p.IsDeleted).IsRequired();
                entity.HasIndex(p => p.PaymentNo).IsUnique();
                entity.HasOne(p => p.Invoice).WithMany(i => i.Payments).HasForeignKey(p => p.InvoiceId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(p => p.ReceivedByUser).WithMany().HasForeignKey(p => p.ReceivedBy).OnDelete(DeleteBehavior.Restrict);
                entity.HasQueryFilter(p => !p.IsDeleted);
            });

            modelBuilder.Entity<RefundVoid>(entity =>
            {
                entity.ToTable("RefundsVoids");
                entity.HasKey(r => r.Id);
                entity.Property(r => r.Id).ValueGeneratedOnAdd();
                entity.Property(r => r.ActionType).IsRequired();
                entity.Property(r => r.RecordType).IsRequired();
                entity.Property(r => r.RecordId).IsRequired();
                entity.Property(r => r.Amount).HasPrecision(10, 2).IsRequired();
                entity.Property(r => r.Reason).HasMaxLength(255).IsRequired();
                entity.Property(r => r.RequestedBy).IsRequired();
                entity.Property(r => r.ApprovalRequestId).IsRequired(false);
                entity.Property(r => r.CreatedAt).IsRequired();
                entity.HasOne(r => r.RequestedByUser).WithMany().HasForeignKey(r => r.RequestedBy).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(r => r.ApprovalRequest).WithMany().HasForeignKey(r => r.ApprovalRequestId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<PosTransaction>(entity =>
            {
                entity.ToTable("PosTransactions");
                entity.HasKey(p => p.Id);
                entity.Property(p => p.Id).ValueGeneratedOnAdd();
                entity.Property(p => p.BranchId).IsRequired();
                entity.Property(p => p.PosNumber).HasMaxLength(20).IsRequired();
                entity.Property(p => p.CustomerId).IsRequired(false);
                entity.Property(p => p.CashierId).IsRequired();
                entity.Property(p => p.Subtotal).HasPrecision(10, 2).IsRequired();
                entity.Property(p => p.DiscountAmount).HasPrecision(10, 2).IsRequired();
                entity.Property(p => p.VatRate).HasPrecision(5, 2).IsRequired();
                entity.Property(p => p.VatAmount).HasPrecision(10, 2).IsRequired();
                entity.Property(p => p.TotalAmount).HasPrecision(10, 2).IsRequired();
                entity.Property(p => p.PaymentMethod).IsRequired();
                entity.Property(p => p.ReferenceNumber).HasMaxLength(50).IsRequired(false);
                entity.Property(p => p.AmountTendered).HasPrecision(10, 2).IsRequired();
                entity.Property(p => p.ChangeAmount).HasPrecision(10, 2).IsRequired();
                entity.Property(p => p.Status).IsRequired();
                entity.Property(p => p.CreatedAt).IsRequired();
                entity.Property(p => p.UpdatedAt).IsRequired();
                entity.Property(p => p.IsDeleted).IsRequired();
                entity.HasIndex(p => p.PosNumber).IsUnique();
                entity.HasOne(p => p.Branch).WithMany().HasForeignKey(p => p.BranchId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(p => p.Customer).WithMany().HasForeignKey(p => p.CustomerId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(p => p.Cashier).WithMany().HasForeignKey(p => p.CashierId).OnDelete(DeleteBehavior.Restrict);
                entity.HasQueryFilter(p => !p.IsDeleted);
            });

            modelBuilder.Entity<PosTransactionItem>(entity =>
            {
                entity.ToTable("PosTransactionItems");
                entity.HasKey(p => p.Id);
                entity.Property(p => p.Id).ValueGeneratedOnAdd();
                entity.Property(p => p.PosTransactionId).IsRequired();
                entity.Property(p => p.PartId).IsRequired();
                entity.Property(p => p.Quantity).IsRequired();
                entity.Property(p => p.UnitPrice).HasPrecision(10, 2).IsRequired();
                entity.Property(p => p.LineTotal).HasPrecision(10, 2).IsRequired();
                entity.Property(p => p.StockMovementId).IsRequired();
                entity.Property(p => p.CreatedAt).IsRequired();
                entity.Property(p => p.UpdatedAt).IsRequired();
                entity.Property(p => p.IsDeleted).IsRequired();
                entity.HasOne(p => p.PosTransaction).WithMany(p => p.Items).HasForeignKey(p => p.PosTransactionId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(p => p.Part).WithMany().HasForeignKey(p => p.PartId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(p => p.StockMovement).WithMany().HasForeignKey(p => p.StockMovementId).OnDelete(DeleteBehavior.Restrict);
                entity.HasQueryFilter(p => !p.IsDeleted);
            });

            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                entityType.UseSqlOutputClause(false);
            }
        }
    }
}
