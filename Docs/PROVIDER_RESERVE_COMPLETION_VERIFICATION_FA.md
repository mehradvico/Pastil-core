# بررسی تغییرات تکمیل رزرو — ۲۰۲۶/۱۱/۲۱

ساخت نهایی API با `dotnet build Api/Api.csproj --no-restore` موفق شد؛ ۰ خطا.

بررسی EF با `migrations has-pending-model-changes` نیز موفق بود: مدل فعلی تغییری خارج از snapshot آخر ندارد.

اجرای نهایی تست‌های مرتبط: **۱۴۶ موفق، ۰ ناموفق**. شامل جریان اقلام و تکمیل کلینیک، مربی، آرایشگاه، خدمات اضافهٔ پانسیون/مدرسه، rollback، نرخ نهایی کمیسیون، وصول بدهی، محدودیت کارمند حذف‌شده، منابع تسویه و ترجمهٔ کوئری مالی است.

پس از تأکید مجدد بر محاسبهٔ سهم‌ها فقط هنگام تکمیل، خروجی سهم کل ارائه‌دهنده از ماندهٔ تسویه جدا شد و سهم قطعی پیش از تکمیل پنهان شد. اجرای گستردهٔ مرتبط این اصلاح: **۲۰۷ موفق، ۰ ناموفق** (`final-commission.trx`). بررسی نهایی دسترسی و نمایش خروجی پس از تکمیل: **۱۸ موفق، ۰ ناموفق** (`commission-privacy-final.trx`). ساخت API نیز مجدداً بدون خطا انجام شد.

فایل نتیجه: `TestResults/reserve-completion/final-reservations.trx`.

در اجرای گستردهٔ پیشین کل مجموعه: ۱۹۹۷ موفق، ۳۱ ناموفق از ۲۰۲۸ مورد. بیشتر خطاها timeout اتصال LocalDB بود. دو تست تکمیل کلینیک از این اجرا بعداً اصلاح و در اجرای نهایی بالا سبز شدند؛ اجرای کامل دوباره سبز اعلام نمی‌شود. نام همهٔ موارد ناموفق اجرای گسترده برای شفافیت در زیر حفظ شده است.

فایل نتیجهٔ اجرای گسترده: `TestResults/reserve-completion/reserve-completion-full.trx`.

## موارد اجرای گسترده

- `Application.Tests.Clinic.ClinicSettlementTests.ProviderFinance_ClinicPool_BalancesDetailAndPendingMatchSettlement` — timeout اتصال SQL
- `Application.Tests.Security.AnonymousExposureTests.Every_anonymous_write_endpoint_is_on_the_reviewed_allowlist` — assertion یا پیکربندی تست
- `Application.Tests.Groomer.GroomerReserveServiceTests.PaymentCallback_WalletDebitFailureBlocksPayment` — timeout اتصال SQL
- `Application.Tests.Clinic.ClinicReserveCompleteTests.Complete_Validation_AndAccess` — assertion یا پیکربندی تست
- `Application.Tests.Groomer.GroomerSettlementTests.Settle_PaysOnlyCompletedUncancelledReserves_Once_AndLinksThem` — timeout اتصال SQL
- `Application.Tests.PastilFundedDiscountTests.Procedure_applies_store_wide_discount_to_every_item_of_the_store_even_without_end_date` — timeout اتصال SQL
- `Application.Tests.Clinic.ClinicPhase3Tests.SettlementItems_ListsClinicReserves` — timeout اتصال SQL
- `Application.Tests.Groomer.GroomerReserveServiceTests.Availability_HidesPastSlotsAndAssigneeConflicts` — timeout اتصال SQL
- `Application.Tests.PastilFundedDiscountTests.Procedure_without_discounts_or_with_store_only_behaves_like_before` — timeout اتصال SQL
- `Application.Tests.Clinic.ClinicPhase3Tests.MultiPackage_SeveralPackagesOfOneService_AreAllowed_ButTheSamePackageTwiceIsRejected` — timeout اتصال SQL
- `Application.Tests.PastilFundedDiscountTests.Procedure_restores_base_price_when_store_wide_discounts_are_deleted_or_deactivated` — timeout اتصال SQL
- `Application.Tests.PastilFundedDiscountTests.Admin_can_add_a_pastil_discount_only_up_to_the_stores_commission` — timeout اتصال SQL
- `Application.Tests.Security.ProviderStaffAccessTests.Every_provider_panel_controller_has_an_explicit_rule` — assertion یا پیکربندی تست
- `Application.Tests.Coach.ProviderPasswordTests.ChangePassword_WorksOnlyForProviders_WithValidInput` — timeout اتصال SQL
- `Application.Tests.PastilFundedDiscountTests.Sellers_can_never_create_or_touch_a_pastil_discount_and_their_own_discount_is_unlimited` — timeout اتصال SQL
- `Application.Tests.Groomer.GroomerReserveServiceTests.SearchAndFind_ScopeByBookerAndOwner_AndHideAccountingFromBooker` — timeout اتصال SQL
- `Application.Tests.Groomer.GroomerReserveServiceTests.Create_ChecksPetSizeAcceptedPetsAndMode` — timeout اتصال SQL
- `Application.Tests.Reminder.ReminderPushConfigurationTests.UserReminderToday_IsAppendedAfterAllPreviousMessageTypes_NeverRenumberingThem` — assertion یا پیکربندی تست
- `Application.Tests.Groomer.GroomerReserveServiceTests.Create_ReplacesOwnUnpaidHoldForSamePet` — timeout اتصال SQL
- `Application.Tests.CompanionReserveOperatorConfirmPushTests.Service_worker_maps_the_confirm_action_to_a_confirm_query_param` — assertion یا پیکربندی تست
- `Application.Tests.Groomer.GroomerSettlementTests.SearchForProviderUser_ShowsOnlyOwnGroomerSettlements` — timeout اتصال SQL
- `Application.Tests.PastilFundedDiscountTests.Procedure_ends_the_layered_discount_at_the_earliest_end_date` — timeout اتصال SQL
- `Application.Tests.Groomer.GroomerReserveServiceTests.Assignee_MustBeOwnerOrStaff` — timeout اتصال SQL
- `Application.Tests.Clinic.ClinicPhase3Tests.Reschedule_MovesPaidReserve_AndRejectsSameTimeAndPast` — assertion یا پیکربندی تست
- `Application.Tests.PastilFundedDiscountTests.Procedure_adds_store_and_pastil_layers_independently` — timeout اتصال SQL
- `Application.Tests.Clinic.ClinicProfileServiceTests.Gallery_AddRemoveWithOwnershipAndNoDuplicates` — timeout اتصال SQL
- `Application.Tests.Groomer.GroomerSettlementTests.Settle_FailsAtomicallyWhenAReserveChangesInTheMeantime` — timeout اتصال SQL
- `Application.Tests.Groomer.GroomerSettlementTests.ProviderFinance_GroomerPool_BalancesDetailAndPendingMatchSettlement` — timeout اتصال SQL
- `Application.Tests.Clinic.ClinicReserveCompleteTests.Complete_NotReceived_BecomesDebt_LocksAfterSevenDays_AndWalletPaymentAddsShares` — assertion یا پیکربندی تست
- `Application.Tests.Groomer.GroomerSettlementTests.Settle_ValidatesProviderCardAndNothingToSettle` — timeout اتصال SQL
- `Application.Tests.Clinic.ClinicPhase3Tests.MultiPackage_QuoteCreateAndPay_SplitsCommissionPerItem` — timeout اتصال SQL

## انتشار

اسکریپت `scripts/ReserveCompletionPackagesInvoice.sql` از EF برای چهار migration جدید تولید شد. baseline آن `20261119102143_NotificationWorkflows` است. با دستور `./scripts/Apply-ReserveCompletionPackagesInvoice.ps1 -Apply` روی `pastil_db` اجرا شد. اجرا در یک تراکنش، با قفل migration و بررسی schema پیش از commit انجام شد؛ اتصال تازه بعدی نیز ۴ migration، ۴ جدول و ۲۷ ستون جدید رزرو را تأیید کرد. تعداد ستون‌های چهار جدول جدید ۳۷ و تعداد ایندکس‌های افزوده ۴ بود.

رسید اجرا: `../backups/reserve-completion/20261121-185636/receipt.json`. زمان commit در رسید: `2026-11-21T18:57:21.8924842Z`. ثبت قبل از تغییر شامل metadata مدل و hash اسکریپت است؛ نسخهٔ پشتیبان کامل داده نیست. API از سوی این کار دیپلوی نشده و برای دیپلوی آماده است.

تشخیص تصویر به زیرساخت AI موجود متصل است؛ فراخوانی واقعی مدل با فاکتور/حساب عملیاتی در این بررسی انجام نشده است. تغییرات کد اپ نماینده در این کار نگه داشته نشده‌اند؛ تحویل اپ از طریق مستند قرارداد API است.
