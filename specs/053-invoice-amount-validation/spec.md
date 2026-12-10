# Feature Specification: Invoice Amount and Due Date Validation

**Feature Branch**: `053-invoice-amount-validation`
**Created**: 2026-12-10
**Status**: Implemented
**Input**: GitHub issue #77 - "[MEDIUM] Invoices Accept Zero, Negative, or Excessive Amounts & Past Due Dates on Creation"

## Clarifications

### Session 2026-12-10

- Q: Amount range? → A: 0.01 to 1,000,000.00 with at most two decimals, as the issue recommends.
- Q: Due date strictness? → A: A due date more than one day before the current UTC date is rejected (one day of slack because the picked date is a local date and the server clock is UTC). No due date stays allowed.
- Q: Update? → A: Amount and due date are checked only when they change, so existing invoices can still be marked paid, cancelled or annotated.

## Requirements *(mandatory)*

- **FR-001**: Create MUST reject an amount outside 0.01..1,000,000.00 or with more than two decimals (400, `errors.amount`).
- **FR-002**: Create MUST reject a due date more than a day in the past (400, `errors.dueDate`).
- **FR-003**: Update MUST apply the same checks to a changed amount or due date only.
- **FR-004**: The new-invoice form MUST show the same limits and restrict the due date picker to today or later.
