# Admin response deadline extension

Scope approved by user: extend seller/provider response deadlines, including automatic expiry recovery; do not extend customer payment windows or change appointment dates.

- [x] Add admin-only reservation endpoint for clinic, coach, groomer and pansion. School reservations have no provider decision deadline.
- [x] Validate duration/reason, paid state, automatic expiry, refunds, linked trips and overlapping capacity inside a serializable transaction.
- [x] Preserve withdrawn refund history while freeing the canonical refund source for a future legitimate cancellation. Record administrator and reason in the existing reservation event history.
- [x] Add duration/reason controls in the shared reservation review panel and refresh both history and reservation after success.
- [x] Keep existing seller shipment extension; reject unpaid, deleted or finally cancelled orders and allow a 24-hour extension.
- [x] Review source diffs. User runs builds/tests; do not execute either.

Reservation deadline extension events use ReservationTimeChanges.Status = deadline-extend; CurrentStart/ProposedStart store old/new deadlines for this event only. They are never pending reschedule offers and are excluded from schedule history inference. Reasons are limited to the existing 200-character column. No schema migration is needed.
