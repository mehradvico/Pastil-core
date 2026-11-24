# Reservation refund approval and admin detail implementation plan

**Goal:** Refunds for clinic, coach, groomer, pansion and school bookings require an explicit admin decision; present order-style lists and a complete reservation review screen.

**Architecture:** Cancellation eligibility and deadlines keep their current contract. Eligible cancellation creates a durable refund obligation, separate from spendable cash. Approval posts the wallet ledger once, atomically with the decision. A recurring outbox job emits deduplicated critical admin notices after the cancellation commits. Details aggregate existing payment, package, cancellation, rescheduling and refund histories.

**Constraints:** Preserve prior production data. Never complete clinic reservation54. Invoice correction and wallet reversal are a separate authorized repair with a receipt. Do not deploy services. Keep customer/provider authorization and admin permission checks.

- [ ] Add refund request model, unique source index, service and SQL migration.
- [ ] Prove pending does not increase balance, repeated approval credits once, rejection requires a reason, and existing refunds cannot be credited again.
- [ ] Route the five domain refund writers, package removals and unapplied gateway payments through the queue; keep deadlines and amounts unchanged.
- [ ] Seed critical notice type and add a retriable postcommit notice job with reservation navigation and elapsed deadline.
- [ ] Expose guarded admin review/approve/reject APIs and combined timeline.
- [ ] Add reusable panel tables and dedicated details with refund actions and existing reservation controls.
- [ ] Run focused SQL integration tests, API build, panel build, schema drift check and independent review.
- [ ] Apply database script under prior user authorization with a verified receipt, report API/panel redeployment requirement.
