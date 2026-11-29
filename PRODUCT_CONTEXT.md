# PRODUCT_CONTEXT.md — AutoServe: Automotive Service Center

> Single source of truth for what AutoServe is, who uses it, how it works, and the decisions already made.
> Read this before designing, coding, or changing anything. Items under **Open decisions** are not settled.

---

## 1. Product summary

**AutoServe** is a desktop application for managing a **single, walk-in-only automotive service center**. It covers the whole job from customer check-in to payment: repair orders, diagnosis, estimates, parts inventory, billing, point of sale, reports, audit trail, and cloud sync/backup.

- **Type:** Desktop app (Windows), used on several computers in one shop.
- **Customers:** Walk-in only. No appointments, no online booking, no customer portal.
- **Scope:** One shop. Not multi-branch, not multi-tenant.
- **Currency / tax:** Philippine peso; VAT 12% applied on estimates and invoices.
- **Project context:** Final project for the course *IT13*. Development window **Nov 3 – Dec 18, 2026** (about 6 weeks); the demo is on **Dec 18**.

### Goals
1. Give every staff member a screen that fits their job and hides what they should not see.
2. Make the repair-order flow match how a real shop works: the technician diagnoses first, the advisor prices second.
3. Keep stock, money, and approvals traceable (audit log, approval requests, stock movements).
4. Keep working when the internet is down, and back up safely to the cloud when it is up.

### Non-goals
- Appointments or scheduling, online payments, customer-facing apps.
- Multi-branch operation.
- Two-way cloud sync or conflict resolution (explicitly rejected; see section 7).
- Accounting, payroll, or tax filing.

---

## 2. Users and roles

Five roles. **Owner / Administrator can do everything** every other role can do, plus administration.

| Role | Main job | Key limits |
|---|---|---|
| **Owner / Administrator** | Full access; manages users, roles, catalog, approvals, reports, sync, backup, audit log | None |
| **Service Advisor** | Customer and vehicle profiles, creates repair orders, prices and sends estimates, records customer/company approval, cancels repair orders | Does **not** diagnose and does **not** decide which parts or services are needed |
| **Mechanic / Technician** | Records diagnosis, drafts estimate lines (services, parts, labor hours), requests parts, records labor and parts used, marks the job Completed | **Price-blind** (never sees prices) and sees **only jobs assigned to them** |
| **Inventory Staff** | Parts catalog, stock levels and movements, issues parts to repair orders, suppliers, purchase orders | Cannot approve purchase orders or stock adjustments |
| **Cashier** | Generates invoices, records payments, runs over-the-counter POS sales, views unpaid invoices and company balances | Cannot approve voids, refunds, or large discounts |

### Permission model
- Permissions are stored in tables: `Users`, `Roles`, `Permissions`, `RolePermissions` (permission = Module + Action).
- Access levels in the role matrix use the codes **F** (full), **C** (create/edit), **V** (view), **A** (approve or limited), **—** (none). The authoritative matrix lives in the *AutoServe System Workflow and User Roles* doc.
- `RolePermissions.RequiresOwnerApproval` flags actions that need an Owner approval before they take effect.

### Owner approval is required for
Voids, refunds, large discounts, stock adjustments, purchase orders, and custom prices above the set limit. Each is recorded in **Approval Requests**.

### Reports per role
Each role sees only its own dashboard: Advisor sees repair-order status and workload; Technician sees own jobs; Inventory Staff sees stock and low-stock; Cashier sees own collections and company expenses; Owner sees everything.

---

## 3. Modules

1. **User Accounts and Roles**: login, users, roles, permissions.
2. **Profiles Management**: customers (individual and company), vehicles, technicians.
3. **Service Catalog**: services and labor rates (catalog is a convenience; **custom services and parts are allowed**).
4. **Repair Order Management**: the core workflow (section 4).
5. **Parts Inventory and Procurement**: parts, stock movements, suppliers, purchase orders, parts requests and issue.
6. **Point of Sale**: over-the-counter parts sales and receipts.
7. **Billing and Payments**: invoices, payments, discounts, voids/refunds, company account billing.
8. **Reports and Dashboard**: role-specific views.
9. **Sync Center and Backup**: push to cloud, compare/restore, local and cloud backups, sync mode (auto or manual).
10. **Audit Log**: who did what and when.

Supporting tables: `DocumentSequences` (numbering such as RO, INV), `Approval Requests`, `Refund Voids`, `Backup Logs`, `Sync Logs`. The `Settings` table was **dropped**.

---

## 4. Core workflow (repair order)

1. **Check-in**: Advisor finds or creates the customer and vehicle, records the complaint, mileage, and creates a **repair order** (assigns a technician).
2. **Diagnosis**: Technician inspects the vehicle first and records the diagnosis.
3. **Draft lines**: Technician lists the services, parts, and labor hours needed, from the catalog or **custom** entries when something is not in the catalog.
4. **Estimate**: Advisor prices the lines, applies VAT 12% and any discount, and sends the **estimate** (versioned: `VersionNo`).
5. **Approval**: Customer, or the company for company accounts, approves or declines; recorded as an estimate approval.
6. **Parts**: Technician requests parts; Inventory Staff **issues** them. Stock is deducted **only when a part is marked Issued**, in the same transaction that writes the stock-out movement. If a part is missing, the order goes to **Awaiting Parts** and a purchase order can be raised.
7. **Repair**: Technician records labor and parts actually used.
8. **Completion**: Technician marks the order **Completed**.
9. **Billing**: Cashier generates the invoice and records payment (paid now, or billed to the company account).
10. **Sync and audit**: Data is pushed to the cloud; actions are logged.

### Rules to preserve
- Quoted prices and values are **frozen** once quoted; later changes create a new estimate version.
- Repair-order line status follows quote to completion (Proposed, Priced, Approved, Declined, Done, Superseded).
- A technician never sees prices.
- Status changes are written to `RepairOrderStatusHistory`.
- A purchase-order line may point to a repair-order part so urgent, customer-approved parts are prioritised; ordering more than a job needs is allowed and the extra goes to stock.

---

## 5. Data model

**36 tables in the delivered data dictionary** (486 columns). After the later decision to drop `Settings`, the current design is **35 tables, 476 columns**. The Word data dictionary has not yet been regenerated with the later decisions (see section 9).

Main groups:
- **Access:** Users, Roles, Permissions, RolePermissions
- **Profiles:** Customers, Vehicles, Technicians, Services (catalog)
- **Repair orders:** RepairOrders, RepairOrderStatusHistory, Diagnoses, Estimates, EstimateApprovals, RepairOrderLabor, RepairOrderParts
- **Inventory:** Parts, StockMovements, Suppliers, PurchaseOrders, PurchaseOrderItems
- **Sales and billing:** POS transactions and items, Invoices, InvoiceItems, Payments, RefundVoids, ApprovalRequests
- **System:** AuditLogs, DocumentSequences, SyncLogs, BackupLogs

### Conventions
- Database: **SQL Server** (full edition, not Express). Use `varchar(n)`, **not** `nvarchar`.
- Field names are **PascalCase**.
- Ids: auto-increment **Integer** primary keys. Foreign keys are Integer.
- Money: `decimal(10,2)`. Hours and percentages: `decimal(5,2)`. Dates: `datetime2`. Flags: `bit`.
- DateTime fields have **no Length** in the dictionary.
- Fixed-value fields are stored as **integer codes** (enums) with the code list in the description and a CHECK constraint. Free text is kept only where the values are open-ended (e.g. `AuditLogs.Action`, `DocumentSequences.DocumentType`, permission Module/Action).
- Defaults are listed only when there is a real value (e.g. Active = 1), never for ids.
- Every syncable table carries `SyncStatus` (Pending / Synced / Failed), `UpdatedAt`, `IsDeleted`, and `LastSyncedAt`.

### Tightened lengths agreed so far
`ModelYear` 4; `CurrentMileage` / `MileageIn` 7; `VersionNo` 2; `Padding` 2; repair-order-part and POS item `Quantity` 4; `QuantityOnHand` / `ReorderLevel` 5; `QuantityChange` 6; `QuantityOrdered` / `QuantityReceived` 5.

### DocumentSequences types
CUST, VEH, TECH, SVC, RO, EST, INV, PAY, POS, PO.

---

## 6. Technology and architecture

- **UI/host:** .NET **MAUI Blazor Hybrid** (C#). Blazor pages run inside a native desktop window, so screens are built like a website (Razor components, HTML, CSS).
- **Database:** one **shared SQL Server** instance in the shop that every PC connects to over the shop network.
- **Cloud:** **MonsterASP.NET** MSSQL database used for backup and remote viewing.
- **Data access:** EF Core is the assumed choice.
- **Suggested solution layout (3 projects):**
  - `AutoServe.Core`: entities, enums, interfaces, DTOs.
  - `AutoServe.Data`: DbContext, entity configurations, migrations, seed data.
  - `AutoServe.App`: MAUI Blazor Hybrid host, services, Razor components, `wwwroot`.
- Pages call services; services use the DbContext. Pages never touch the database directly.
- Business rules (stock deduction, role checks, audit logging) live in services.
- Cloud access sits behind an interface (`ICloudStore`) so the implementation can change.
- Connection strings go in configuration, **never** hard-coded in pages.

---

## 7. Sync and backup

**Decision:** one shared shop SQL Server, **one-way push** to the cloud. This matches how multi-user ERP desktop apps usually work.

- **Push:** new and changed rows (`SyncStatus = Pending`) are pushed, parents before children, as **idempotent upserts by Id**. The cloud keeps the same Ids (no identity on the cloud side, or `IDENTITY_INSERT`).
- **Modes:** automatic or manual, chosen in the Sync Center.
- **Pull** exists only for **restore and compare**, not for routine two-way merging.
- **Not needed (rejected):** `version_no`, `cloud_updated_at`, `devices`, `sync_state`, `sync_conflicts`, a Conflict status.
- **Backup is separate from sync.** Sync is not a backup. Use scheduled `.bak` files (SQL Server Agent) plus a **Backup Now** button, stored locally and in the cloud. Test a restore before the demo. `BackupLogs` are local-only.
- **MonsterASP.NET notes:** remote access is off by default (enable under Databases, Users and remote); connect with SQL authentication and `TrustServerCertificate=True`. The main database user has full permissions, so **never embed it in the app**; use a limited user or a web API.

---

## 8. Design and brand

- **Brand:** AutoServe logo is a navy gear with an orange check mark; wordmark "Auto" (navy) + "Serve" (orange); tagline "AUTOMOTIVE SERVICE CENTER".
- **Palette:** navy `#0D2B45`, orange `#D9550F` (bright accent `#F26A1B` on dark backgrounds), neutral `#F4F6F9`, text `#4A5B6D`.
- **Type:** Space Grotesk for headings and wordmark, Inter for body text.
- **Login screen (designed):** split layout. Left: navy brand panel with the redrawn gear mark, large wordmark and tagline, and a faint **static** background gear (no animation). Right: white sign-in card with Username, Password (show/hide), Remember my username, Forgot password, Sign in, and error/loading states. Uses **Username, not email**.
- Put the colors in CSS variables in `app.css` so every page shares them.
- Accessibility: real labels, 44px touch targets, 4.5:1 text contrast, no emoji.
- The login design lives in the *AutoServe Login Design* canvas.

---

## 9. Status and documents

| Item | State |
|---|---|
| Workflow and roles doc | Done, but still mentions PostgreSQL; update to SQL Server on MonsterASP.NET |
| Development plan doc | Done, needs revision: SQL Server, `decimal(10,2)` money, network DB setup day in week 1, week 6 = one-way push + restore/compare |
| Data model doc | Done, predates later changes (LastSyncedAt, Integer ids/enums, no Settings) |
| Data dictionary (Word) | Delivered with 36 tables; later decisions not yet applied |
| Use case diagrams (PlantUML) | Simple version delivered (5 actors, 20 use cases, no include/extend) |
| Login design | Done (canvas) |
| Code | Not started |

---

## 10. Open decisions

1. **Update the data dictionary** with the later decisions: drop `Settings`, Integer-AI Ids/FKs, Integer-coded Status fields (`RepairOrders.Status`, status history `FromStatus` / `ToStatus`, `RecordType`), tightened lengths, DocumentType list, labor-line status codes.
2. **`PurchaseOrders.RepairOrderId` FK:** recommended to drop; not decided.
3. **`RepairOrderParts.InstalledBy` / `InstalledAt`:** keep or drop; not decided.
4. **`VatRate` column:** whether to keep it now that Settings is gone; not decided.
5. Lockout rule on the login screen ("attempts left before the account is locked") is a placeholder.
6. Update the Workflow, Development Plan, and Data Model docs to match current decisions.

---

## 11. Glossary

- **Repair order (RO):** the job record for one vehicle visit.
- **Estimate:** priced quote built from the technician's draft lines; versioned.
- **Issue (parts):** hand parts from stock to a repair order; the moment stock is deducted.
- **Awaiting Parts:** repair-order status when needed parts are not in stock.
- **Custom service / part:** a line not in the catalog, entered by the technician.
- **Price-blind:** technician screens never show prices.
- **Company account:** customer type billed later rather than paid at the counter.
- **Sync Center:** screen to push data, compare local and cloud, and restore.