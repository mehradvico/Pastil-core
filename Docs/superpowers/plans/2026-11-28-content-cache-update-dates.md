# Content cache UpdateDate implementation plan

**Goal:** Return persisted modification dates for content, product/item, service catalog and reference-data responses used by frontend components.

**Scope:** Public content, catalog and settings; the user explicitly included products, product items and services. Orders, wallets, chat and reservation state are outside this change.

**Architecture:** Preserve existing response envelopes and the existing server-local DateTime convention. Store missing dates on individual catalog rows. SQL Server triggers cover EF, ExecuteUpdate, stored procedures and direct SQL. EF reads generated values back and disables OUTPUT for affected tables. Dates are row revisions, never collection or dependency-graph validators.

**Constraints:** Follow the existing checkout and preserve unrelated user changes. No builds, compilation, tests, migrations or database connections are executed by the agent, per AGENTS.md.

- [x] Inspect public and Site controllers, shared DTOs, mappings, Dapper and hand-built projections.
- [x] Add missing entity and response DTO dates, retaining existing dates and nullability.
- [x] Prepare migration, defaults and insert/update triggers; align EF model and snapshot.
- [x] Preserve stable content dates for visit/view/click-only changes to Product, Post, StoryItem and Banner.
- [x] Complete category-tree SQL, catalog anonymous projections, package mode responses and media metadata projections.
- [x] Correct generic insertion timestamp assignment and relevant Swagger response shapes.
- [x] Document wire names, routes, DTO coverage, cache keys, lists/deletions, dependencies, expiry, deployment and manual acceptance scenarios.
- [x] Review source diffs and whitespace without executing application code.

**Review focus:** Existing rows get a deployment baseline, not reconstructed historical dates. Child changes do not automatically revise parents. Scheduled visibility/capacity and counters cannot be validated from a content row date. Cached server responses may remain old until their existing TTL expires. The frontend must replace successfully refreshed pages/lists, including empty lists, and must not equate DateTime milliseconds with the full database timestamp.
