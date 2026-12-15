# AutoServe — Presentation Script & Demo Dataset

## 1. Introduction (30 sec)
> "Good morning everyone. Today we're presenting **AutoServe**, an integrated **ERP and CRM system** built specifically for automotive repair shops.
>
> In many repair shops, customer records, job cards, parts inventory, and billing are handled in separate notebooks or spreadsheets—leading to lost service history, stockouts, and unbilled parts. AutoServe solves this by connecting **Customer Relationship Management (CRM)** and **Enterprise Resource Planning (ERP)** into one unified workflow."

---

## 2. Sample Demo Dataset (Check-in & End-to-End Flow)

Use these sample values during the live demo so everything flows smoothly:

### **Check-in Details**
| Field | Sample Value |
| :--- | :--- |
| **Customer** | `Juan Dela Cruz` *(or `Mindanao Delivery Services Corp.` for Company Account)* |
| **Vehicle** | `Toyota Vios 2018` — Plate: `NAB 4821` |
| **Mileage In** | `65,400` km |
| **Customer Complaint** | `Squeaking noise when braking and due for regular oil change` |
| **Assigned Technician** | `Mark Bautista` |

### **Job Card Encoding (Services & Parts)**
| Type | Item | Qty / Hours |
| :--- | :--- | :--- |
| **Service (Labor)** | `Brake Pad Replacement` | `1.5 hrs` |
| **Service (Labor)** | `General Vehicle Inspection` | `1.0 hr` |
| **Part** | `Front Brake Pads` | `1` |

### **Estimate & Customer Response**
- **Scenario:** Select **Partially Approved**
  - `Brake Pad Replacement` → **Approved**
  - `General Vehicle Inspection` → **Approved**
  - `Front Brake Pads` → **Declined** *(or keep Approved if demoing Parts Issue)*
- **Remarks:** `Customer will bring own brake pads / approved labor only`

### **Billing & Payment**
- **Payment Method:** `Cash` or `GCash`
- **Amount:** Full invoice balance

---

## 3. Spoken Demo Script (5–7 Minutes)

### **Step 1: CRM — Customer, Vehicle & Check-in (1.5 min)**
*(Log in as **Service Advisor** → Open **Check-in**)*
> "Starting on the **CRM** side: when a customer arrives, the Service Advisor doesn't need to re-enter everything. We search for the customer or vehicle—here we can see their **complete vehicle profile and past service history**, or whether they're an **individual** or a **Company Account** with fleet billing.
>
> We record the current mileage (`65,400 km`), customer complaint, and assign a technician. That creates a tracked **Repair Order**."

### **Step 2: ERP — Job Card, Estimate & Inventory Control (2 min)**
*(Open **Job Card** → **Download PDF** → **Encode** → **Estimate**)*
> "Moving into **ERP Operations**: we generate and print—or download as PDF—the **Job Card** for the technician. Once diagnosed, we encode the labor and parts needed.
>
> From there, we build the **Estimate** with transparent pricing and send it to the customer. AutoServe even supports **Partial Approval**—if a customer approves some items and declines others, only the approved items move forward.
>
> *(Switch to **Inventory Staff** → **Parts to issue**)*
> Next, **Inventory Staff** sees the approved parts in their **Parts to Issue** queue. When they issue the part, branch stock is **automatically deducted** in real time, and the Repair Order automatically moves to **In Progress**. If stock is low, they can also create a **Purchase Order**."

### **Step 3: Billing, POS & Itemized Receipts (1 min)**
*(Switch to **Cashier** → **Cash Desk** / **Invoices** → **Record payment**)*
> "Once the repair is **Completed**, the **Cashier** generates the **Invoice** and records the payment—whether **Cash, GCash, or Card**. The **Cash Desk** tracks collections by payment method and date range, and produces an **itemized Payment Receipt** listing every part and service billed."

### **Step 4: Management, Oversight & Offline-First Sync (1 min)**
*(Switch to **Branch Manager** / **Admin** → **Dashboard**, **Analytics**, **Audit Log**, **Sync & backup**)*
> "Finally, for management and governance:
> - **Branch Managers** get a live **Dashboard** and **Analytics**—showing revenue mix (Repair Orders vs. POS), workshop pipeline, and top-performing services and parts.
> - **Admins** have **Audit Logs** with before-and-after values, role-based permissions, and **Offline-First Sync & Backup**—so even if the internet goes down, the shop keeps running on LocalDB and automatically syncs with the cloud when the connection returns.
>
> Thank you, and we're ready for your questions."

---

## 4. Why Data Analytics & Accounting Matter (Q&A / Talking Points)

### **Data Analytics (`/analytics`)**
- **Why it's important:** Raw daily transactions don't tell a manager what's actually driving profit or where bottlenecks are.
- **How AutoServe helps:**
  - **Revenue Mix (Repair Orders vs. POS):** Shows whether income comes from workshop repairs or over-the-counter parts sales.
  - **Workshop Pipeline:** Highlights bottlenecks (e.g., orders stuck in *Awaiting Estimate*, *On Hold*, or *Awaiting Parts*) so managers can act fast.
  - **Top 5 Services & Parts:** Identifies the highest-earning labor services and fastest-moving parts for smarter pricing and restocking.

### **Accounting & Financial Control**
- **Why it's important:** Repair shops lose money through unbilled parts, unapproved discounts, and untracked cash/receivables.
- **How AutoServe helps:**
  - **Accurate Billing & Receivables:** Every approved repair order and POS sale generates an **Invoice** with VAT, discounts, and live **Balance Due / Overdue** tracking (including **Company Accounts**).
  - **Shift Accountability (Cash Desk):** Cashiers balance **Cash vs. GCash vs. Card** collections by date range, with **itemized Payment Receipts** and **Void/Refund** approvals.
  - **Inventory Valuation & COGS:** Tracks capital tied up on shelves (`QuantityOnHand × CostPrice`) and **Purchase Order** spend per supplier.
  - **Audit Trail:** Every financial action (discounts, voids, refunds, invoices) is logged with **Old vs. New values** and **Self-Approval** flags for full accountability.

---

## 5. Possible Panel / Audience Questions & Answers

1. **Q: What happens if the internet goes down during busy hours?**
   - **A:** AutoServe is **offline-first**—it reads and writes to **LocalDB** so operations never stop. When internet returns, **Dotmim.Sync** automatically performs two-way synchronization with the Cloud SQL Server, and Admins can also inspect table-by-table sync status on `/sync`.

2. **Q: How do you prevent staff from giving unauthorized discounts or voiding invoices?**
   - **A:** Role-based permissions + approval thresholds. Discounts above the branch threshold, invoice voids, and refunds require **Branch Manager approval**, and every action is recorded in the **Audit Log** with before/after values.

3. **Q: What if a customer approves only part of the estimate?**
   - **A:** AutoServe supports **Partially Approved** estimates—Service Advisors mark each labor or part line individually, and only approved items proceed to Parts Issue and Invoicing.

4. **Q: How do you handle parts that aren't in the catalog yet?**
   - **A:** Technicians/Advisors can add **special-order parts** on the Job Card. Inventory Staff can then register the part in the catalog, **link it** directly on the **Parts to Issue** page, and create a **Purchase Order** to receive stock.

5. **Q: Why can't a Branch Manager edit the master Service or Parts catalog?**
   - **A:** To enforce **separation of duties** and pricing consistency across branches—only **Admin** manages the shared global catalog, while Branch Managers have read-only access and manage their own branch's technicians, stock, and approvals.

6. **Q: How does this help with CRM specifically, not just ERP?**
   - **A:** It centralizes **Customer & Company Accounts** (including credit/overdue tracking), **Vehicle Service History** (mileage, plate, past repairs), and transparent **Estimate Approvals**—speeding up repeat check-ins and building customer trust.

7. **Q: How is data backed up in case the local PC or cloud server fails?**
   - **A:** We follow a multi-layer approach: `Dotmim.Sync` keeps a live offsite copy in Cloud SQL Server, and Admins can also generate a full **34-table JSON backup** on `/sync` and download it to OneDrive / Google Drive.

8. **Q: How does the system support multiple branches?**
   - **A:** Every branch has its own **users, technicians, stock levels (`PartStocks`), repair orders, and invoices**. Branch Managers and staff only see their own branch's data, while the **Admin** has company-wide oversight and branch-comparison analytics.

9. **Q: How does the Cashier balance their shift at the end of the day?**
   - **A:** On the **Cash Desk**, Cashiers can filter by date (`Today`, `Yesterday`, `Last 7 days`, `This month`, or custom range) to see exact totals broken down by **Cash, GCash, and Card**, along with **itemized Payment Receipts**.

10. **Q: What tech stack did you use?**
    - **A:** **.NET MAUI Blazor Hybrid** with **Entity Framework Core**, **SQL Server (LocalDB + Cloud)**, **Dotmim.Sync** for two-way synchronization, **QuestPDF** for Job Card PDFs, and **Chart.js** for Data Analytics.
