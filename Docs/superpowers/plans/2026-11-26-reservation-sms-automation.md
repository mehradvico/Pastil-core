# Reservation SMS automation implementation plan

Goal: connect the supplied HTML specification to persisted, automatic SMS and push dispatch without builds or tests.
Spec: C:/Users/LapTopCity/Downloads/Telegram Desktop/pastil_sms_automation_spec.html
Architecture: existing Hangfire worker polls native reservation facts, a persistent workflow engine tracks cases/stages and creates channel outbox records, existing senders deliver them. Explicit operational facts require authenticated owner/customer endpoints. Never infer arrival, readiness, customer acceptance or dispute from time passing.

Constraints: no build, compile or tests. Do not deploy. Preserve unrelated changes. SMS templates already registered by user. Use existing token contracts for reused labels. No historical notification blast: activate only new events after configuration activation time. Use local reservation timestamps consistently with DateTime.Now existing domain. Primary/backup admin identities await user input; no arbitrary admin selection.

Tasks:
- Persistence entities, EF configuration and idempotent standalone SQL with verified runner, persistent rules from HTML.
- Source adapters and authenticated operational fact endpoints with reservation ownership checks.
- Workflow engine with ascending stages, cancellation/reschedule invalidation, separate channel delivery deduplication, case acknowledgement/resolution and notification event mapping.
- Hangfire/DI integration, disable overlapping old reminders only for covered events, preserve unrelated messages.
- Static review; run schema/data script only and inspect postcommit counts. Explain publication requirement since user forbids building.

Review focus: tenant ownership; deadline changes; old events after activation; ambiguous external delivery result; distinct primary/backup recipients; cancellation before queued delivery; existing SMS/push token mappings; native services without exact equivalents must not be silently mapped to wrong actors.
