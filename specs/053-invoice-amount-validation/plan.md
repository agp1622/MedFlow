# Implementation Plan

Branch `053-invoice-amount-validation`, issue #77.

- API: `ValidateAmountAndDueDate` in `InvoicesController`; messages `Invoice.AmountInvalid`, `Invoice.DueDatePast` (es/en).
- Client: `invSchema` max amount and due date refine, `min`/`max` on inputs, i18n keys.
- Tests: `InvoiceValidationTests`.
