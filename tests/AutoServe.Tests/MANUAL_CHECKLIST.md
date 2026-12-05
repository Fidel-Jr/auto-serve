# Manual test checklist

Prerequisites:

- [ ] Stop any running `AutoServe.exe`, rebuild, and relaunch so the latest binaries are used.
- [ ] Use a test database with migration `20261130124511_AlignEstimateRevisionRules` applied.
- [ ] Have users for Administrator, Cashier, Service Advisor, and Branch Manager.
- [ ] Have two active branches, for example `MAIN` and `NORTH`.
- [ ] Have an individual customer and a company customer with one eligible and one ineligible repair approver contact.

## 1. Repair order number uniqueness and branch sequences

- [ ] Create an RO in `MAIN`: expect `RO-MAIN-0001`.
- [ ] Create an RO in `NORTH`: expect `RO-NORTH-0001`.
- [ ] Create another RO in `MAIN`: expect `RO-MAIN-0002`.
- [ ] Try to save a duplicate RO number in `MAIN`: expect rejection.
- [ ] Try to save an existing `MAIN` RO number in `NORTH`: expect rejection because RO numbers are globally unique.

## 2. Role-blocked repair order status changes

- [ ] As Administrator, try to change any repair order status: expect a clear unauthorized error and no status change.
- [ ] As Cashier, try to move an RO from `Estimate Sent` to `In Progress`: expect a clear unauthorized error and no status change.
- [ ] As Service Advisor, move an RO from `Awaiting Estimate` to `Estimate Sent`: expect success and a new status history row.
- [ ] As Branch Manager, move an RO from `Estimate Sent` to `On Hold`: expect success.
- [ ] Try to move an RO from `Estimate Sent` directly to `In Progress`: expect rejection.
- [ ] Try to move an RO from `Declined` to any other status: expect a final-status rejection.
- [ ] Try to cancel an RO without a reason: expect rejection; with a reason: expect `Cancelled`, stored cancel reason, status history, and audit log.
- [ ] Edit an open RO with a valid active technician from the same branch: expect success and an audit log.
- [ ] Try to edit a `Completed`, `Cancelled`, or `Declined` RO: expect rejection.

## 3. Estimate pricing and VAT

- [ ] Create a draft with `2.5` labor hours at `₱100.00` and `3` parts at `₱20.00`.
- [ ] Confirm labor subtotal `₱250.00`, parts subtotal `₱60.00`, VAT at `12%` = `₱37.20`, total `₱347.20`.
- [ ] Enter a `₱10.00` discount with a reason and save: confirm VAT `₱36.00`, total `₱336.00`, and no approval request.
- [ ] Enter a positive discount without a reason: expect validation requiring a discount reason.

## 4. Discount approval rule

- [ ] With a subtotal of `₱310.00`, enter a discount of `₱31.00` and a reason: expect the discount applied, VAT `₱33.48`, total `₱312.48`, and no approval request.
- [ ] Enter `₱31.01`: expect the discount applied to the draft, VAT `₱33.48`, total `₱312.47`, a warning naming Branch Manager approval, and one pending `EstimateDiscount` approval request with reason `Large discount`.
- [ ] Save the same over-limit discount again: expect no duplicate approval request.
- [ ] Try to send the estimate while approval is pending: expect rejection naming Branch Manager approval.
- [ ] Approve the request as a Branch Manager: expect Send to succeed and the RO to move to `Estimate Sent`.

## 5. Draft line editing

- [ ] In a draft, change an existing line's description, quantity, price, and status: expect the saved line totals and estimate totals to update.
- [ ] Add a new custom labor or special-order part line with a description, quantity, and price: expect it to be included after saving.
- [ ] Remove a line and save: expect it to be excluded from the estimate and totals.
- [ ] Leave a custom/special line unpriced: expect `Needs pricing` count and Send disabled.
- [ ] Try invalid line values such as blank description, zero quantity, fractional part quantity, or excessive labor hours: expect validation.

## 6. Partial customer approval

- [ ] Open a sent estimate with at least three lines.
- [ ] Choose `Partially approved`, mark at least one line approved and one declined, then record the decision.
- [ ] Confirm the estimate shows `Partially approved`, the repair order moves to `Approved`, and line statuses are saved.
- [ ] Confirm the stored labor subtotal, parts subtotal, VAT, and total are unchanged.
- [ ] Try `Partially approved` with all lines approved or all declined: expect validation requiring at least one approved and one declined line.

## 7. Declined and needs-time responses

- [ ] Choose `Declined` without remarks: expect rejection requiring a decline reason.
- [ ] Choose `Declined` with remarks: expect the estimate to show `Declined`, the RO to become `Declined`, and no further status changes to be allowed.
- [ ] Choose `Needs time` without a follow-up date: expect rejection requiring a follow-up date.
- [ ] Choose a past follow-up date: expect rejection.
- [ ] Choose a future follow-up date: expect the estimate to show `Needs time`, the RO to become `On Hold`, and the follow-up date to appear in the approval and status history remarks.

## 8. Company approver requirements

- [ ] Open a sent estimate for a company customer.
- [ ] Try to record a decision with a blank approver name: expect rejection.
- [ ] Try with a blank approver role: expect rejection.
- [ ] Try with no company contact selected: expect rejection.
- [ ] Select the ineligible contact: expect rejection.
- [ ] Select the eligible contact, enter name and role, then record the decision: expect success.
- [ ] Confirm the approval summary shows the approver name, role, and contact.

## 9. Estimate revisioning and version comparison

- [ ] Open a sent estimate for an `Estimate Sent` repair order and choose to revise it.
- [ ] Submit a blank revision reason: expect rejection.
- [ ] Submit ` Additional work `: expect the saved reason to be trimmed to `Additional work`.
- [ ] Confirm the old estimate remains `Sent`, the new estimate is version `2` with status `Draft`, and the RO remains `Estimate Sent`.
- [ ] Confirm the original note, subtotals, VAT, total, and all labor/part lines were copied.
- [ ] Confirm an audit log entry with action `Revised` exists.
- [ ] Edit the revision's lines, discount, and notes, then save.
- [ ] Send the revision: expect the old estimate to become `Superseded`, an audit log entry for the revised send, a status history entry, and the RO to remain `Estimate Sent`.
- [ ] Compare versions `1` and `2`: expect added/removed lines, quantity/price/status changes, and changed totals to be listed.

## 10. Branch approvals inbox

- [ ] As Inventory Staff, raise a purchase request and a stock adjustment over the branch threshold: expect both to wait for approval and no stock movement yet.
- [ ] As Branch Manager, open Approvals: expect only this branch's pending items with reference, value, reason, and requester, plus the Waiting/Approved/Rejected tabs.
- [ ] As Branch Manager, open a request raised at another branch: expect it not to appear and a direct decision to fail because it is outside your branch.
- [ ] Try to open Approvals as Administrator or Inventory Staff: expect a `Only a Branch Manager` error and no list.
- [ ] Approve the stock adjustment: expect the movement posted, the quantity on hand updated, and the request to leave the Waiting tab.
- [ ] Approve the purchase request: expect the order to move to Approved so Inventory Staff can place it.
- [ ] Reject a purchase request without a reason: expect validation; with a reason, expect Rejected and the reason stored.
- [ ] Raise a request as a Branch Manager, then decide it from the same account: expect success and a `Self-approved` badge on the row.
- [ ] Raise a request as a Cashier, then decide it from the Branch Manager account: expect no self-approved badge.

## 11. Owner / Admin oversight

- [ ] As Administrator, open the home page: expect the read-only company dashboard with totals for all branches.
- [ ] Confirm the Administrator cannot enter the Cash Desk, cannot edit customers/vehicles/technicians, and sees no Approvals entry.
- [ ] Open Oversight: expect exceptions from every branch, including self-approved requests, with branch and type filters and a `Self-approved only` toggle.
- [ ] Confirm Owner / Admin pages hide operational action buttons and only allow viewing.
- [ ] Confirm service, part, supplier, and category catalogs remain available to the Administrator.

## 12. Start work and awaiting parts

- [ ] Open an `Approved` repair order with at least one approved part line: expect `Start work` and `Mark awaiting parts` actions.
- [ ] Start work: expect the status to move to `In Progress` and the status history to record the change.
- [ ] Mark awaiting parts with no line selected: expect the confirm button to stay disabled and no status change.
- [ ] Mark awaiting parts with a missing line selected: expect `Awaiting Parts`, and the status history remarks to list the chosen line and remaining quantity.
- [ ] Open the repair order from the list's `Awaiting Parts` tab: expect the tab count and row status.
- [ ] As Inventory Staff, issue part of the missing quantity: expect the repair order to stay `Awaiting Parts`.
- [ ] Issue the rest of every approved part line: expect the repair order to return to `In Progress` automatically and the `Parts arrived` banner on the detail page.
- [ ] Open an `Awaiting Parts` repair order: expect no `Start work` button; it resumes automatically once the parts are issued.
