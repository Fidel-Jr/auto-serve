# AutoServe Testing Guide

This guide combines **automated testing** (for business logic, calculations, and permissions) with **end-to-end manual testing** (for UI flows, PDF generation, and role-based navigation).

---

## 1. Automated Test Suite

Run the xUnit test suite from the workspace root:

```powershell
dotnet test tests\AutoServe.Tests\AutoServe.Tests.csproj
```

| Area | Test Files | What It Covers |
|---|---|---|
| **Repair Orders & Workflow** | `RepairOrderServiceTests.cs`, `StatusWorkflowTests.cs`, `WorkStatusTests.cs`, `RepairOrderNumberTests.cs`, `RepairOrderUpdatedAtTests.cs` | RO creation, branch-specific numbering, status transitions, final-status locks, `UpdatedAt` tracking |
| **Estimates & Pricing** | `EstimatePricingTests.cs`, `EstimateDecisionTests.cs`, `EstimateVersioningTests.cs`, `EstimateQueueTests.cs` | 12% VAT, discounts, approval thresholds, customer/company decisions, revisioning & version comparison |
| **Inventory & Purchasing** | `StockServiceTests.cs`, `StockMovementsServiceTests.cs`, `LowStockServiceTests.cs`, `PartsIssueServiceTests.cs`, `PurchaseOrderServiceTests.cs`, `PurchaseRequestPreviewServiceTests.cs` | Stock deduction on issue, stock movements, low-stock alerts, purchase requests & PO receiving |
| **Billing, POS & Reports** | `InvoiceServiceTests.cs`, `PaymentServiceTests.cs`, `RefundVoidServiceTests.cs`, `PosServiceTests.cs`, `SalesReportServiceTests.cs` | Invoice generation, payments, voids/refunds, over-the-counter POS sales, sales reporting |
| **Dashboards, Approvals & Admin** | `DashboardServiceTests.cs`, `BranchManagerDashboardServiceTests.cs`, `CashDeskServiceTests.cs`, `ApprovalsInboxTests.cs`, `UserRoleAdminServiceTests.cs`, `CompanyAccountsAccessTests.cs` | Role-specific dashboards, branch approvals inbox, user/role permissions, company account access |

---

## 2. Manual Feature Testing (By Module)

> For detailed step-by-step assertions, see [MANUAL_CHECKLIST.md](tests/AutoServe.Tests/MANUAL_CHECKLIST.md).

### A. Authentication, Roles & Admin

| Feature | Pages / Components | Role(s) | How to Test | Expected Result |
|---|---|---|---|---|
| **Login & Role Navigation** | `Login.razor`, `NavMenu.razor` | All 5 Roles | Log in as each role (`Administrator`, `Branch Manager`, `Service Advisor`, `Inventory Staff`, `Cashier`) | Sidebar (`NavigationCatalog.cs`) only displays sections/items permitted for that role |
| **User & Role Management** | `AdminUsers.razor`, `AdminRoles.razor` | Administrator | Create/edit users and assign roles; test blocked actions (e.g., Admin changing RO status) | Unauthorized actions are rejected with a clear error |
| **Branch Management** | `Branches.razor`, `BranchForm.razor` | Administrator | Create/edit branches (e.g., `MAIN`, `NORTH`) and create ROs in each | Document numbers are isolated per branch (`RO-MAIN-0001`, `RO-NORTH-0001`) |
| **Audit Log & Oversight** | `AuditLog.razor`, `Oversight.razor` | Administrator | Perform RO status changes, estimate revisions, and cancellations | Actions appear in `AuditLog` with user, action, and timestamp |

### B. Profiles & Catalog Management

| Feature | Pages / Components | Role(s) | How to Test | Expected Result |
|---|---|---|---|---|
| **Customers (Individual & Company)** | `Customers.razor`, `CustomerDetail.razor` | Service Advisor / Admin | Create an individual customer and a company customer with eligible & ineligible approver contacts | Both save cleanly; company contacts are selectable during estimate approval |
| **Vehicles & Technicians** | `Vehicles.razor`, `VehicleDetail.razor`, `Technicians.razor` | Service Advisor / Admin | Add vehicles linked to customers, record mileage, and manage technician profiles | Vehicles link to customers; active technicians appear in RO assignment |
| **Service Catalog** | `Services.razor`, `ServicesList.razor` | Admin / Service Advisor | Add/edit standard services and labor rates | Catalog items appear when drafting/pricing estimates |
| **Company Accounts** | `CompanyAccounts.razor`, `AccountStatementPage.razor` | Cashier / Admin | View company balances and open account statements | Balances and billed invoices match recorded company transactions |

### C. Core Repair Order (RO) Workflow

| Feature | Pages / Components | Role(s) | How to Test | Expected Result |
|---|---|---|---|---|
| **Check-in** | `CheckIn.razor`, `CheckInComplaint.razor` | Service Advisor | Select/create customer & vehicle, enter complaint & mileage, assign technician | RO is created with unique branch number and assigned technician |
| **Diagnosis & Draft Lines** | `TechnicianView.razor`, `JobCard.razor` | Service Advisor / Branch Manager | Open Technician View for an assigned RO; record diagnosis, draft catalog/custom lines, open Job Card | **Price-blind** in technician view; only assigned jobs are shown; Job Card PDF/view renders |
| **Estimate Pricing & VAT** | `Estimates.razor`, `EstimateDetail.razor` | Service Advisor | Price lines, verify 12% VAT, test within-limit vs. over-limit discounts, send estimate | VAT = 12%; over-limit discounts trigger Branch Manager approval before sending |
| **Customer/Company Approval** | `EstimateDetail.razor` | Service Advisor | Test `Approved`, `Partially approved`, `Declined` (with remarks), `Needs time` (future date), and company approver validation | RO moves to `Approved`, `Declined` (locked), or `On Hold` accordingly |
| **Estimate Revisioning** | `EstimateDetail.razor` | Service Advisor | Revise a sent estimate with a reason, edit lines/totals, send v2, compare v1 vs. v2 | v1 becomes `Superseded`, v2 is `Sent`, diff shows line & total changes |
| **Completion & Cancellation** | `CompleteRepairOrder.razor`, `RepairOrderDetail.razor` | Service Advisor / Branch Manager | Mark an in-progress RO `Completed`; cancel an open RO with a reason | Status history and audit log record both transitions; cancellation requires a reason |

### D. Parts Inventory & Procurement

| Feature | Pages / Components | Role(s) | How to Test | Expected Result |
|---|---|---|---|---|
| **Parts & Categories** | `Parts.razor`, `PartCategories.razor`, `Inventory.razor` | Inventory Staff | Create/edit part categories and parts with reorder levels | Parts appear in catalog with accurate `QuantityOnHand` |
| **Parts Issue to RO** | `PartsToIssue.razor` | Inventory Staff | Issue requested parts to an active RO | Stock is deducted **only when marked Issued** and a stock-out movement is logged |
| **Low Stock & Purchase Orders** | `LowStock.razor`, `PurchaseRequestPreview.razor`, `PurchaseOrders.razor`, `PurchaseOrderDetail.razor` | Inventory Staff | Trigger low stock, preview purchase request, create PO, and receive items | Received items increase `QuantityOnHand` and log stock-in movements |
| **Stock Movements & Adjustments** | `StockMovements.razor`, `NewStockMovement.razor` | Inventory Staff | Raise a stock adjustment over the branch threshold | Adjustment waits for Branch Manager approval before updating stock |

### E. Approvals Inbox

| Feature | Pages / Components | Role(s) | How to Test | Expected Result |
|---|---|---|---|---|
| **Branch Approvals Inbox** | `Approvals.razor` | Branch Manager | Open Approvals as Branch Manager (and test access as Admin/Inventory Staff); approve/reject pending discounts, stock adjustments, and POs | Only Branch Manager of that branch can access; approvals apply changes, rejections require a reason |

### F. Billing, Payments & Point of Sale (POS)

| Feature | Pages / Components | Role(s) | How to Test | Expected Result |
|---|---|---|---|---|
| **Invoices & Payments** | `CashDesk.razor`, `Billing.razor`, `Invoices.razor`, `InvoiceDetail.razor`, `PaymentReceipt.razor` | Cashier | Generate invoice from completed RO, verify 12% VAT, record payment (cash/company account), view receipt | Invoice totals match estimate; payment updates balance and generates receipt |
| **Voids & Refunds** | `InvoiceDetail.razor`, `CashDesk.razor` | Cashier / Branch Manager | Attempt a void or refund | Enforces approval/authorization rules before taking effect |
| **Point of Sale (POS)** | `PosSale.razor`, `PosTransactions.razor`, `PosTransactionDetail.razor` | Cashier | Run an over-the-counter parts sale and inspect transaction history | Stock is deducted immediately; transaction & receipt appear in history |

### G. Dashboards & Reports

| Feature | Pages / Components | Role(s) | How to Test | Expected Result |
|---|---|---|---|---|
| **Role Dashboards** | `Home.razor`, `AdminDashboard.razor`, `BranchManagerDashboard.razor`, `CashDesk.razor` | All Roles | Open the home/dashboard page for each role | Each role sees only its own relevant metrics |
| **Sales Report** | `SalesReport.razor` | Admin / Branch Manager | Filter by date range and compare against created invoices and POS sales | Report totals match recorded invoices and POS transactions |
