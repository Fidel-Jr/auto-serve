# AutoServe Data Models

Field reference for the AutoServe database tables. Suffixes: `-PK` primary key, `-FK` foreign key, `-UK` unique key, `AI` auto-increment.

## Repair Orders

| Field Name | Data Type | Length | Description |
| --- | --- | --- | --- |
| `Id-PK` | Integer - AI | 11 | Unique repair order ID |
| `BranchId-FK` | Integer - AI | 11 | Branch where the vehicle was checked in |
| `RoNumber-UK` | Text | 20 | Display number, for example RO-0001 |
| `CustomerId-FK` | Integer - AI | 11 | The customer |
| `VehicleId-FK` | Integer - AI | 11 | The vehicle for this visit |
| `ContactId-FK` | Integer - AI | 11 | Company contact who brought the vehicle |
| `TechnicianId-FK` | Integer - AI | 11 | Assigned technician |
| `CompletedBy-FK` | Integer - AI | 11 | Staff user who marked the order Completed |
| `CreatedBy-FK` | Integer - AI | 11 | Service Advisor who checked the vehicle in |
| `Complaint` | Text | 500 | Customer complaint |
| `RequestedService` | Text | 255 | Service the customer asked for |
| `MileageIn` | Integer | 7 | Mileage at check-in in km |
| `Status` | Integer | 1 | Current status |
| `CancelReason` | Text | 255 | Reason when declined or cancelled |
| `CompletedAt` | DateTime | - | When the Technician marked it Completed |
| `CreatedAt` | DateTime | - | Check-in date and time |
| `UpdatedAt` | DateTime | - | Last change |
| `IsDeleted` | Boolean | 1 | Soft delete flag |

## Repair Order Status History

| Field Name | Data Type | Length | Description |
| --- | --- | --- | --- |
| `Id-PK` | Integer - AI | 11 | Unique row ID |
| `RepairOrderId-FK` | Integer - AI | 11 | The repair order |
| `FromStatus` | Integer | 1 | Previous status (empty for the first row) |
| `ToStatus` | Integer | 1 | New status |
| `ChangedBy-FK` | Integer - AI | 11 | Who changed it |
| `Remarks` | Text | 255 | Note about the change |
| `CreatedAt` | DateTime | - | When the status changed |

## Diagnoses

| Field Name | Data Type | Length | Description |
| --- | --- | --- | --- |
| `Id-PK` | Integer - AI | 11 | Unique diagnosis ID |
| `RepairOrderId-FK` | Integer - AI | 11 | The repair order |
| `TechnicianId-FK` | Integer - AI | 11 | Technician who diagnosed |
| `EncodedBy` | Integer - AI | 11 | Staff user who typed the diagnosis into the system |
| `Findings` | Text | 1000 | What is wrong with the vehicle |
| `Notes` | Text | 500 | Extra remarks |
| `DiagnosedAt` | DateTime | - | When the technician wrote the diagnosis on the job card |
| `SubmittedAt` | DateTime | - | When submitted for estimate (empty while still being encoded) |
| `CreatedAt` | DateTime | - | Created date and time |
| `UpdatedAt` | DateTime | - | Last change |
| `IsDeleted` | Boolean | 1 | Soft delete flag |

## Estimates

| Field Name | Data Type | Length | Description |
| --- | --- | --- | --- |
| `Id-PK` | Integer - AI | 11 | Unique estimate ID |
| `EstimateNo-UK` | Text | 20 | Display number, for example EST-0001 |
| `RepairOrderId-FK` | Integer - AI | 11 | The repair order |
| `VersionNo` | Integer | 2 | Revision number |
| `PreparedBy-FK` | Integer - AI | 11 | Service Advisor who priced it |
| `Status` | Integer | 1 | Estimate status: 1 Draft, 2 Sent, 3 Approved, 4 Declined, 5 Superseded, 6 Partially Approved, 7 Needs Time |
| `PartsSubtotal` | Decimal | 10,2 | Total of part lines |
| `LaborSubtotal` | Decimal | 10,2 | Total of labor lines |
| `VatRate` | Decimal | 5,2 | VAT percentage |
| `VatAmount` | Decimal | 10,2 | VAT amount |
| `TotalAmount` | Decimal | 10,2 | Estimated total |
| `SentAt` | DateTime | - | When it was sent to the customer |
| `Notes` | Text | 255 | Remarks |
| `CreatedAt` | DateTime | - | Created date and time |
| `UpdatedAt` | DateTime | - | Last change |
| `IsDeleted` | Boolean | 1 | Soft delete flag |

## Estimate Approvals

| Field Name | Data Type | Length | Description |
| --- | --- | --- | --- |
| `Id-PK` | Integer - AI | 11 | Unique decision ID |
| `EstimateId-FK` | Integer - AI | 11 | The estimate decided on |
| `Decision` | Text | 20 | Approved, Partially Approved, Declined, or Needs Time |
| `ApprovedByName` | Text | 70 | Name of the person who decided; required for company customers |
| `ApprovedByRole` | Text | 50 | Role such as Fleet Manager; required for company customers |
| `ContactId-FK` | Integer - AI | 11 | Authorized company contact who approved; required for company customers |
| `RecordedBy-FK` | Integer - AI | 11 | Service Advisor who recorded it |
| `Remarks` | Text | 255 | Note, such as which items were declined |
| `CreatedAt` | DateTime | - | When it was recorded |

## Repair Order Labor

| Field Name | Data Type | Length | Description |
| --- | --- | --- | --- |
| `Id-PK` | Integer - AI | 11 | Unique labor line ID |
| `RepairOrderId-FK` | Integer - AI | 11 | The repair order |
| `EstimateId-FK` | Integer - AI | 11 | Estimate version the line belongs to |
| `ServiceId-FK` | Integer - AI | 11 | Catalog service (empty for a custom service) |
| `Description` | Text | 255 | Service name or custom description |
| `IsCustom` | Boolean | 1 | 1 when the service is not in the catalog |
| `TechnicianId-FK` | Integer - AI | 11 | Technician who performed it |
| `EstimatedHours` | Decimal | 5,2 | Hours entered by the Technician; this is what is billed |
| `ActualHours` | Decimal | 5,2 | Hours worked, entered after the repair |
| `LaborRate` | Decimal | 10,2 | Rate per hour, saved when the line is priced (empty means Needs Pricing) |
| `LineTotal` | Decimal | 10,2 | EstimatedHours × LaborRate, frozen when the estimate is sent |
| `PerformedDate` | Date | - | Date the work was done |
| `Status` | Integer | 1 | Customer decision on the line: 1 Pending, 2 Approved, 3 Declined |
| `EncodedBy-FK` | Integer - AI | 11 | Staff user who typed this line into the system |
| `CreatedAt` | DateTime | - | Created date and time |
| `UpdatedAt` | DateTime | - | Last change |
| `IsDeleted` | Boolean | 1 | Soft delete flag |

## Repair Order Parts

| Field Name | Data Type | Length | Description |
| --- | --- | --- | --- |
| `Id-PK` | Integer - AI | 11 | Unique part line ID |
| `RepairOrderId-FK` | Integer - AI | 11 | The repair order |
| `EstimateId-FK` | Integer - AI | 11 | Estimate version the line belongs to |
| `PartId-FK` | Integer - AI | 11 | Catalog part (empty for a special-order part) |
| `Description` | Text | 255 | Part name or special-order description |
| `IsSpecialOrder` | Boolean | 1 | 1 when the part is not in the catalog |
| `Quantity` | Integer | 4 | Quantity needed |
| `UnitPrice` | Decimal | 10,2 | Price per unit, saved when the line is priced |
| `LineTotal` | Decimal | 10,2 | Quantity × UnitPrice, frozen when the estimate is sent |
| `Status` | Integer | 1 | Customer decision on the line: 1 Pending, 2 Approved, 3 Declined |
| `IssuedBy-FK` | Integer - AI | 11 | Inventory Staff who issued the part |
| `IssuedAt` | DateTime | - | When it was issued |
| `StockMovementId-FK` | Integer - AI | 11 | The stock-out record created on issue |
| `EncodedBy-FK` | Integer - AI | 11 | Staff user who typed this line into the system |
| `CreatedAt` | DateTime | - | Created date and time |
| `UpdatedAt` | DateTime | - | Last change |
| `IsDeleted` | Boolean | 1 | Soft delete flag |

## Approval Requests

| Field Name | Data Type | Length | Description |
| --- | --- | --- | --- |
| `Id-PK` | Integer - AI | 11 | Unique request ID |
| `BranchId-FK` | Integer - AI | 11 | Branch the request came from |
| `RequestType` | Integer | 1 | What needs approval |
| `ReferenceType` | Integer | 1 | Kind of record concerned |
| `ReferenceId` | Integer - AI | 11 | ID of that record |
| `Amount` | Decimal | 10,2 | Amount involved |
| `Reason` | Text | 255 | Why it is requested |
| `RequestedBy-FK` | Integer - AI | 11 | User who asked |
| `Status` | Integer | 1 | Decision status |
| `DecidedBy-FK` | Integer - AI | 11 | Owner/Admin who decided |
| `DecidedAt` | DateTime | - | Decision date and time |
| `DecisionRemarks` | Text | 255 | Note on the decision |
| `CreatedAt` | DateTime | - | Requested date and time |
| `UpdatedAt` | DateTime | - | Last change |
| `IsDeleted` | Boolean | 1 | Soft delete flag |

## Audit Logs

| Field Name | Data Type | Length | Description |
| --- | --- | --- | --- |
| `Id-PK` | Integer - AI | 11 | Unique log ID |
| `BranchId-FK` | Integer - AI | 11 | Branch where the action happened |
| `UserId-FK` | Integer - AI | 11 | Who did it (empty for system actions) |
| `Action` | Text | 30 | For example: Create, Update, Approve, Issue, Pay, Sync, or Login |
| `TableName` | Text | 100 | Table affected |
| `RecordId` | Integer - AI | 11 | ID of the record affected |
| `RecordLabel` | Text | 50 | Readable number, for example RO-0001 |
| `Description` | Text | 500 | For example: Cashier recorded GCash payment for INV-0001 |
| `OldValues` | Text | MAX | Values before the change |
| `NewValues` | Text | MAX | Values after the change |
| `CreatedAt` | DateTime | - | Date and time of the action |
