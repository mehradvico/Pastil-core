# Reserve completion implementation plan

> **For agentic workers:** Use superpowers:executing-plans in this existing working tree. Preserve unrelated in-progress changes.

**Goal:** Providers see packages and can reschedule reservations; package mutations are committed only together with completion and the independent final amount. Admins retain package management before completion.

**Architecture:** Extend existing completion DTOs with explicit package additions/removals. Reuse package pricing/refund services inside one serializable database transaction; disallow provider calls to standalone mutation APIs. Keep optional invoice upload/OCR and require human confirmation of suggestions.

**Tech Stack:** ASP.NET Core, EF Core SQL Server, xUnit LocalDB.

**Spec:** User instructions in this chat, including backend only and detailed Persian app handoff.

## Global constraints

- No app changes, no deployment or production database changes.
- Never recalculate the independent final amount from package totals.
- Roll back every package/refund change if completion fails.

## Review focus

- Provider bypass through standalone APIs after the appointment starts.
- Invalid or foreign package, overlapping add/remove arrays and removal of all packages.
- Concurrent completion/package edits and repeated completion.
- Commission based on final amount with rebate funding preserved.
- OCR currency ambiguity, invalid JSON and private invoice access.

## Tasks

- [x] Add regression tests for read-only provider package endpoints and completion with package edits.
- [x] Add completion changes DTO and internal transaction-aware package application for all four reserve kinds.
- [x] Wrap completion and package/refund edits in one transaction; move external completion effects after commit.
- [x] Verify invoice, OCR, migration and financial behavior; add tests for remaining concrete risks.
- [x] Rewrite Persian app documentation with exact endpoints, payloads, restrictions, errors and deployment prerequisite.
- [x] Build API, run relevant integration tests, inspect diff and document verification results.

Ruling: Continue the already-authorized implementation directly in the shared working tree; a new checkout would omit the existing uncommitted work this task must complete.

Ruling: User explicitly confirmed five kinds and that pansion/school extras preserve the original stay/course. Added dedicated extra-service catalog, atomic completion, legacy status adapters and school settlement gating.
