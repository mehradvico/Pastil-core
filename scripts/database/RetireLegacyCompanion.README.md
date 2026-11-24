# Legacy Companion retirement release handover

Prepared on 2026-11-23. **Production migration applied on 2026-11-24 with explicit user approval. Do not reapply it.** The initial synthetic rehearsal described below belongs to the earlier preparation stage; no project build or automated test was run during the production repair.

## Production execution — 2026-11-24

The updated API had been deployed against the legacy database schema. `POST /api/Account/refreshtoken` failed with SQL error 207 for `Users.ReferredByClinicId`; consultation/background queries also failed for `ProviderId` and `ProviderShare`.

- A full `COPY_ONLY` backup with `CHECKSUM` was created and verified with `RESTORE VERIFYONLY ... WITH CHECKSUM`. API, Payment, File and the analytics reader were stopped during the final backup/transaction and resumed afterward.
- The migration was committed and recorded in EF history. All 95 archive tables match their recorded source counts; reconciliation reported no missing archive rows, changed monetary amounts, lost modern campaign offers, unmapped ownership or stale legacy navigation/jobs. All three reviewed views retain their column contracts and settings.
- Per the user's explicit decision, deleted ownerless Pansion 1 (`پت دریم`, legacy Companion 14), its one pet configuration and three picture links were retained in typed archives and removed from live tables. It had no reservations, comments or stories. Global picture records/files were not removed. The owner constraint remains strict for every surviving pansion/school.
- Story 1 / Companion 7 uses the already reviewed Coach 2 destination. This choice is scoped to that story because the legacy business also has pansion/school destinations; other ambiguous stories still abort migration.
- The payload now normalizes the catalog `sys.objects.type` collation when comparing module types, and uses `MAXDOP 1` for exclusive archival copies to avoid an intra-query parallel deadlock. Reconciliation accounts for SQL Server storing an altered view with a `CREATE VIEW` header.
- API liveness, readiness and a public Category request returned HTTP 200. Post-restart API logs contained no schema/failure entries. An authenticated panel refresh was not exercised with the user's credentials.

Applied payload SHA-256: `775C5AE3F0D2D7D6BA84687485BC508395661FE2BE0D5B9BD62D4083A624D71F`.

Execution receipt and backup location: `backups/legacy-retirement/20261124-081238-1e14e4d4/receipt.json` at the workspace root. Reconciliation and HTTP observations: `verification.log` in the same directory. Earlier failed attempts rolled back and resumed services; their receipts are retained alongside the successful run. The user must build the API from the updated source; the repair did not build or deploy new binaries.

## Release order

The following procedure is for a database that has not yet applied this migration. The production database above has already completed it.

1. Review the full backend/client change together and perform the user-run checks below against the representative local schema with synthetic data, as the user explicitly selected. Do not replicate production rows for this rehearsal. Apply all preceding required schema migrations before retirement. The checked-in snapshot includes existing uncommitted project changes; review those separately too. See `backend/Docs/RETIREMENT_VALIDATION_FA.md` for the remaining release blockers and the distinction between the previously exercised SQL and the latest source.
2. Stop every old API, payment callback handler, scheduler and other database writer. Keep traffic closed throughout database transfer and coordinated backend/client deployment. Take and verify a restorable full backup.
3. Run the prepared migration with the **same connection and transaction** across all batches. The supported explicit runner is `backend/scripts/Apply-LegacyCompanionRetirement.ps1 -OldWritersStopped -BackupVerified`; supply the connection through the process environment `PASTIL_API_CONNECTION`. Review its `ShouldProcess` prompt. `-WhatIf` does not connect or change data. The runner records `20261123140000_RetireLegacyCompanion` in EF history in the same transaction.
4. Alternatively, use EF migration execution with `Pastil.LegacyCompanionRetirementReady=1` set via `sys.sp_set_session_context` on that exact open connection. The embedded SQL requires an active transaction and deliberately rejects ordinary old-release startup migration attempts. The standalone SQL payload is not an independent deployment script: a direct SQL client must wrap all `GO` batches in one transaction and record migration history only after successful reconciliation. Do not execute separate batches in separate sessions.
5. Review `LegacyCompanionArchive.Manifest` and `.Resolution`, run the reconciliation queries below, then deploy matching runtime/client contracts and perform user-run functional checks before reopening traffic. Distribute the matching clients and enforce the required client update/version gate. Older clients still requesting `/api/Companion` receive 404 by design: the release provides no legacy route aliases. Keep incompatible old clients out of the release traffic window.

Any guard failure rolls back the entire runner/EF migration. Resolve its cause and review the conversion; do not remove the guard to force an installation. The prepared operation intentionally refuses newly appearing legacy reservations, insurance purchases, transactional links, kind-1 settlements, unknown legacy tables/columns/FKs, ambiguous venue mappings, accepted active unmapped memberships, or live consultations without a verified modern owner.

## Data retention and conversion

Every row of all 32 retired tables is copied with `SELECT * INTO LegacyCompanionArchive.[SourceTable]` under transaction-held exclusive locks, including deleted businesses, inactive services, packages, schedules, reports, join rows and memberships. Full pre-change copies of all affected modern tables, membership/expertise tables, shared comment base data and renamed notification/role rows are also retained. Typed copies preserve geography and binary values without JSON serialization. The manifest records source/archive counts and original column/default/computed/identity, FK, index and check metadata. Archive tables are retained; this release never drops them.

The archive is historical retention, while surviving live relationships are explicitly converted:

| Source | Modern destination / rule |
| --- | --- |
| Companion 1 / 5 / 15 / 10024 / 10018 | Clinic 5 / 6 / 7 / 8 / 9 respectively, including deleted venue history |
| Companion 7 / 11 | Coach 2 / 3 respectively |
| Companion 12 / 10019 / 10023 / 10025 | Groomer 10 / 11 / 12 / 22 respectively |
| Pansion 7 / Companion 10022 | Keep Pansion 7 and its existing Provider 12; remove legacy owner column |
| Story 1 / Companion 7 | Set CoachId=2; preserve content, dates, likes, views and status |
| Legacy consultation owner | Use its unique mapped Clinic/Coach; otherwise its verified Provider |
| SettlementCompanions | Rename to SettlementReservations; keep all modern Pansion/School/Consultation links |
| PansionReserve/SchoolReserve/ConsultationPurchase monetary CompanionShare | Rename column to ProviderShare without recalculating any amount |
| User clinic referral | Set ReferredByClinicId from its unique mapped Clinic; preserve registration source and used code |

Story destinations now support `ClinicId`, `CoachId`, `GroomerId`, `PansionId`, `SchoolId`, `StoreId`, and `ProviderId`. Consultation Package/Availability/Purchase ownership has an exactly-one CHECK across `ClinicId`, `CoachId`, and `ProviderId`. Pansion and School require a verified ProviderId. Shared Assistance/AssistanceGroup/AssistanceQuestionnaire/Expertise/AssistanceExpertise, WeekDay, OnlineSession and messages remain independent modules.

There are seven legacy membership rows and nine legacy expertise associations in the audited database:

| Legacy member | Destination | Resolution |
| --- | --- | --- |
| 1, 2 (users 4, 5) | ClinicUsers 3, 4 at Clinic 5 | Preserve accepted/active modern states; fill primary ExpertiseId=2 and add all eight missing expertise links |
| 6 (user 3) | CoachUsers 3 at Coach 2 | Preserve its current Deleted=true/Active=false state. The older active legacy invitation must not resurrect a deliberately removed modern member. Both full states and the decision remain in the archive |
| 5 (user 14) | CoachUsers 5 at Coach 3 | Preserve the existing modern membership and venue deletion state |
| 8 (user 10096) | GroomerUsers 4 at Groomer 12 | Preserve the existing accepted active modern membership |
| 3, 4 (users 2, 6, deleted Companion 2) | No modern venue | Neither is an accepted active membership. Retain complete invitations and member-3 expertise in the typed archive with explicit decisions |

If a mapped member has no modern row at release time, the conversion copies invitation, activation, deletion, primary expertise, and supported consultation availability fields exactly. Existing modern rows retain their current states and online availability. Missing expertise is merged only into an accepted active modern member. This preserves expired old online flags as history instead of changing current modern availability. Ambiguous duplicates fail.

Forty inactive zero-price legacy consultation packages were found: eight for source owner 6, and eight each for owners 12, 10016, 10017, 10019. Owner 6 has neither a modern venue nor a verified provider; its eight inactive unpurchased rows remain in the typed archive and are removed from the live consultation table. The other 32 retain their rows and statuses, owned by Providers 20, 8, 9, 11 respectively. A live/financial relationship to an unmapped owner fails the conversion. Legacy consultation purchases and availabilities are currently zero.

All five mapped Clinic referral codes exactly match their original Companion codes. Existing referral links are currently zero; any new link must map to a unique Clinic or the migration stops.

Settlement enum values 2–7 remain unchanged. Retired value 1 is not reused; independent provider consultation settlement uses 8. Pastil Club retired numeric values are not reassigned. Its modern application methods add SchoolReservation=8 and ConsultationPurchase=9. MessageTypes/PushTypes labels, venue/delivery Code/CodeGroup labels, provider Role 3, and ContactUsGroups `companion-request` → `provider-request` are renamed in place while preserving IDs/accounts and archived originals.

Four modern campaigns had incorrectly retained legacy application method 2 with Global targets. Their reviewed catalog names provide a deterministic conversion: `club-public-clinic-discount-100k` → 6, `club-public-grooming-discount-80k` → 5, `club-public-school-discount-100k` → 8, `club-public-online-service-credit-60k` → 9. Their 764 pending/approved offers retain status, value, expiry and history. The online campaign's method-9 credit is usable on independent consultation checkout; previously broad credits keep their current scope behavior. School and consultation coupon creation use their existing modern rebate types.

The user explicitly chose to deactivate and archive the 25 unexpired offers for `club-companion-reservation-fixed-50000`. Its complete 191 pending/approved offer rows, including expired history, are archived and then cancelled in place; the obsolete template and its automation/manual issuance are disabled. Every decision is logged. An unexpired offer for any additional unknown legacy-only campaign stops the migration. Claimed live legacy redemptions, outstanding legacy promotional credits, or pending legacy point/referral entitlements also stop it until explicitly converted. The read-only audit found none of these. Historical point/cost/usage rows retain their numeric data; event-2 earning rules are deactivated. The current policy seed no longer reactivates the retired campaign.

Provider consultation availability now has persisted `ConsultationOnline` and `ConsultationOnlineExpiresAt`. Only an unambiguous accepted active undeleted legacy self-membership matching `Providers.UserId` transfers there; current candidates are Providers 5 and 13. Generic provider staff receive no clinical or agent permission. Modern venue team membership state resolution remains independent of these owner flags.

## Persisted notification navigation

PushPatterns, PushNotifications, NoticeTypes and Notices are copied completely before navigation changes. The audit found 26 patterns with stale legacy URLs (21 modern and 5 legacy-only), 23 affected notice types (10 modern and 13 legacy-only), and 255 already-sent inbox rows with stale URLs (128 modern and 127 legacy-only). There were 196 legacy notices. All 68 existing modern notices in the affected notice categories already had valid detail URLs; those URLs and their lifecycle/read history are retained.

Modern owner push destinations become `/clinicProfile`, `/coachProfile`, `/groomerProfile`, their `/reserves` lists, `/pansionProfile/pansion`, or `/pansionProfile/pansionReserve`, keyed by the configured PushType label and exact original URL. Clinic/Coach chat templates and materialized chat links become `/reserve?kind=clinic|coach&reserveId=...`. Modern notice fallback templates use `/admin/venues?kind=6|7|5|4`, or `/admin/venues` for service/consultation-package notices; valid reference IDs and venue metadata preserve exact `/admin/{kind}/detail-{id}` destinations. The confirmed `/providers` hub receives generic School owner reschedule links; its native-app guidance does not invent a School browser management page.

Delivery/queue state for retained modern notifications is unchanged. URL placeholders on queued generic notice/reschedule notifications are converted with their verified notice reference or kind. Any unknown old URL on an active modern template, retained inbox row, notice or queued URL token aborts release for explicit review. Legacy-only patterns/types are disabled, inaccessible inbox URLs are cleared, and legacy notices receive `ArchivedAtUtc` while preserving their existing records, titles, metadata and read history. Only obsolete pending legacy delivery is cancelled; no modern queued work is silently discarded. Original URLs and lifecycle fields remain in the typed archive with resolution entries.

## Persisted jobs and deployment configuration

The matching runtime also resolves logical PushType enum names through persisted labels instead of assuming enum values are database IDs. The read-only audit found, for example, `PushClinicReserveApprovalRequired` at database ID 10111 while its logical enum value is 137. Delivery metadata, marketing allowance/history, automation dispatch, reschedule queues, payment reminders and trip reminder deduplication use the same label identity; actual foreign keys remain unchanged. Rehearse these paths with enabled test recipients before opening traffic. No notification was sent during this work.

Rename deployment environment `PASTIL_COMPANION_OWNER_MAX_SESSIONS` to `PASTIL_PROVIDER_OWNER_MAX_SESSIONS`, and configuration `Security:CompanionOwnerMaxSessions` to `Security:ProviderOwnerMaxSessions`, keeping the reviewed value.

If the default `HangFire` storage exists, its Job, State, JobParameter, Hash and Set tables are copied in full, with the original schema recorded in the manifest. The two old recurring identities `CompanionDebtAutoCollect` and `CompanionDebtReminders` are removed from the recurring Hash/Set only while all workers are stopped; the matching release registers `ReserveDebtAutoCollect` and `ReserveDebtReminders`. Outstanding known debt calls (`AutoCollectAsync` / `SendDebtRemindersAsync`) have only their exact interface type renamed to `Application.Services.ReserveDebtSrv.IReserveDebtService, Application`, retaining arguments, queues, state and job IDs. Any other outstanding legacy invocation or unknown legacy recurring definition stops release for review. No meaningful notification jobs are silently dropped. The audit found 388 matching historical succeeded debt jobs and no outstanding legacy invocation.

## Audited source counts

The read-only inventory found 26 businesses (7 undeleted), 94 inactive legacy services and 110 active modern catalog services. No legacy reservations, insurance sales, paid legacy purchases, legacy payment/wallet/trip/prescription/reschedule links, legacy settlement links, or kind-1 settlements were present. Active nondeleted migrated venue counts are 2 Clinics, 1 Coach, and 4 Groomers; mapping history also contains deleted venues.

Nonempty retired table counts: Companions 26; CompanionAssistances 94; CompanionAssistancePackages 183; CompanionAssistancePackageOnlines 8; CompanionAssistancePackageOnlineSelections 13; CompanionAssistancePackagePictures 8; CompanionAssistancePackageTypes 15; CompanionAssistanceTimes 116; CompanionAssistanceUsers 13; CodeCompanionAssistance 161; CompanionPets 2; CompanionReports 4; CompanionTimes 722; CompanionTypes 20; CompanionUsers 7; CompanionUserExpertises 9; CompanionZones 13. Every other retired source table was empty. These are evidence from the audit, not hardcoded migration assumptions; the manifest records actual release counts.

## User-run reconciliation

Run the companion `RetireLegacyCompanion.Reconcile.sql` after application on the restored rehearsal database and again before opening production traffic. Its mismatch result sets should be empty; the visible decision rows must match the reviewed transfer above. Review all status conflicts rather than interpreting the archive count as proof of live relationship correctness.

Exercise provider owner/member permissions, accepted/inactive/deleted memberships, Clinic expertise routing and referral signup, Story 1 navigation to Coach 2, Pansion 7 ownership, independent Clinic/Coach/Groomer reservations, Pansion/School stays, payment callbacks, discounts, wallet refunds, trip linkage, reserve completion/invoices, debt collection, all modern settlement pools (including Provider consultation kind 8), consultation chat/call/prescription permissions, and renamed notifications. Shared catalog data and online sessions must remain accessible. These release checks remain required even after the local validation below.

## Reviewed SQL module dependencies

The read-only SQL metadata audit found two legacy-only rating procedures (`dbo.UpdateCompanionCommentsRate`, `dbo.UpdateCompanionReserveCommentRate`), three surviving analytics views requiring narrow column changes, and no triggers attached to retired tables. Exact UTF-16 definition hashes guard the five reviewed modules against changed behavior. Any additional surviving module referring to a retired table, removed/renamed column, or renamed settlement table aborts retirement; identifier boundaries avoid confusing `CompanionShare` with the table `Companions`. Attached retired-table triggers, if introduced before release, have their full definitions/options archived before their parent tables disappear. Encrypted/CLR definitions that cannot be archived stop release.

`LegacyCompanionArchive.ModuleDefinitions`, `.ModulePermissions`, and `.ModuleExtendedProperties` retain original DDL, session options, execution context, trigger state, ordered output-column metadata, grants and extended properties. Only the two reviewed procedures are explicitly dropped. The reviewed views are altered in place after column migration, preserving object IDs, grants, output names/order/types/nullability and unrelated modern analytics behavior: `tarantula.Reserves` reads `r.ProviderShare`; `tarantula.Users.WasReferred` reads `u.ReferredByClinicId`; `tarantula.Payments.ForCompanionReserve` retains its old report-column name but becomes constant false after the guard proves no legacy payment links exist. That obsolete output preserves the external analytics contract and is not reclassified as a modern service flag. Other payment flags remain unchanged. Reconciliation checks the exact transformed definitions, options, output contracts, and absence of retired modules.

These final SQL-module changes received static review only. Current payload SHA-256: `75F9A98A17C71728E52569A9CFF9BD2CB805E69F105363F69B09C07125AF8327`. They were added after the successful rehearsal below; no further build/test was run under the user's renewed no-automation instruction. The synthetic fixture is now prepared to install all six actual metadata-only module definitions in dependency order, preserving exact definition text and session options, plus a synthetic attached trigger and view grant. Its fifteenth scenario rejects an unknown dependent non-schema-bound view. Positive assertions compare all three views' columns/types/order/nullability, preserve the unchanged eligibility definition and grant, and exercise modern Clinic/Pansion shares, Clinic referral and payment classification. This newly prepared fixture has not been executed. The existing rehearsal and Release DLL do not validate this revision.

To run the final synthetic rehearsal manually, start in the repository root and execute the following in order. Preparation regenerates the synthetic seed and schema scripts; creation always makes a new verified LocalDB-only database. Do not reuse the earlier committed fixture. These helpers contain no production data connection and require the retained metadata files in the same folder.

```powershell
python tmp/legacy-retirement/rehearsal/prepare_synthetic.py
& tmp/legacy-retirement/rehearsal/Create-SyntheticLocal.ps1
& tmp/legacy-retirement/rehearsal/Run-Rehearsal.ps1
```

Expect 15 results only after actually running them: 13 guard rollback cases, positive rollback and positive commit. Inspect `migration-results.json` for the current payload hash, all successful results and clean reconciliation. Rebuild the embedded resource afterward and verify its hash before deployment.

## Executed local validation

The earlier SQL payload SHA-256 `C508D16A7E6C5C699FBC86993A75C85BC6269FBD58EADE93EE6519152E8590DB` was executed on a verified, uniquely named SQL LocalDB 17 instance database on 2026-11-23. The local schema reproduced 349 actual source table definitions, 1,234 indexes, and 832 constraints from read-only metadata. The 238 fixture rows across 74 tables were wholly synthetic; production business/personal rows were never copied. The schema-only EF comparison also reported **zero pending model differences** after preserving existing TPT comment tables and aligning the snapshot with existing WeekDay FKs and the existing payment-attribution table.

Fourteen real SQL scenarios passed: twelve rollback guard cases, a complete successful migration followed by rollback, and a complete successful migration committed locally. Negative cases covered missing release approval, an unknown legacy ownership column, a newly active legacy service, ambiguous venue mapping, an accepted active unmapped member, venue ownership conflict, ambiguous story destination, live consultation without a modern owner, unknown modern notification URL, unknown outstanding Hangfire job, a claimed live old reward, and pending legacy point entitlement. The success cases ran the full reconciliation script plus assertions for geography preservation, membership state precedence, expertise transfer, owner availability, story engagement, consultation ownership, unchanged monetary amounts/modern settlement links, stable configured catalog IDs, modern campaign preservation, chosen offer cancellation, queue preservation, chat/reschedule URL repair, exact resource-key renaming, notice read history, and known queued job conversion. The committed fixture produced 93 archive-manifest rows and 124 resolution entries with no reconciliation mismatches.

The rehearsal caught and fixed two release defects: metadata subqueries for absent checks/indexes/FKs needed explicit `[]` fallbacks, and the existing nonnullable NoticeType/Notice navigation columns must be cleared to an empty string. Evidence and synthetic tooling are retained locally under `tmp/legacy-retirement/rehearsal`, including `migration-results.json`, `assert-positive.sql`, and the database-free `ModelDiff` helper.

This validates migration mechanics against the actual schema with representative synthetic states. It does **not** prove reconciliation of actual production row values, concurrent writers, production SQL Server 16 execution, or coordinated client deployment. Production-row replication was rejected by automatic approval review for its sensitivity scope, and the user chose synthetic data instead. The production connection was never used for writes or backup creation; no production deployment/upload occurred.

## Recovery

Before the transaction commits, any failure rolls back all transfer/archive/drop work. After commit, `Down` intentionally throws: automatic reconstruction could overwrite subsequent modern writes. Stop all writers, restore the verified pre-release database backup and deploy the matching old application/client release together. If any modern writes occurred after release, reconcile them separately before choosing a restore point. Keep the typed archive and its manifest for record-level recovery and audit; it is not a substitute for a tested full backup or a general automatic downgrade.
