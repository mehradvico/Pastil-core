# Parsian default and ZarinPal fallback

Goal: apply one automatic gateway policy to every real checkout: Parsian first, ZarinPal when Parsian start is unavailable.

Implementation uses the existing PaymentService and MerchantService; no new packages, settings or database migration. Public merchant IDs are routing hints under this policy, rather than a forced provider selection. Authorized test gateways retain their existing behavior.

- [x] Resolve omitted/public merchant IDs to active Parsian, then active ZarinPal, deterministically by merchant ID.
- [x] Remove early missing-merchant rejection in checkout entry points so centralized selection can run.
- [x] Classify unavailable Parsian starts separately from explicit bank rejection; fallback only on unavailable starts and supported amounts.
- [x] Persist the final merchant with the issued token and URL; preserve idempotency across public gateway routing.
- [x] Sort public merchant results with Parsian first and document the frontend contract and manual acceptance scenarios.
- [x] Add fallback policy regression cases for the user to run.
- [x] Bound the complete Parsian start call to 3 seconds and ZarinPal start to 5 seconds; retain existing callback/verify/reversal timeouts.

Review focus: callback must never switch providers; test merchants remain authorized separately; a known bank rejection must not trigger fallback; amounts below the existing ZarinPal minimum cannot switch; replay must return the original payment URL.

Per project instructions, no build, compilation, or automated tests are run by the agent. Verification here is source/diff review; runtime validation remains with the user.
