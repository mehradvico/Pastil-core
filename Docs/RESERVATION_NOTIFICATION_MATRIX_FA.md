# ماتریس اعلان سفارش و رزروهای مستقل

> تاریخ بررسی: ۲۰۲۶/۱۱/۲۳ · مبنا: کد آماده‌شده برای حذف جریان قدیمی Companion. مسیرهای ارسال با بازبینی ایستای کد بررسی شدند و تنظیمات لینک اعلان‌ها نیز به‌صورت خواندنی از دیتابیس بررسی شد. در این ممیزی تحویل واقعی پوش/پیامک، شماره‌ها، اشتراک‌ها و اجرای job آزمایش نشده و تغییرات هنوز روی سرور اعمال نشده‌اند.

در بررسی دیتابیس، ۲۶ قالب پوش با لینک قدیمی پیدا شد: ۲۱ قالب مربوط به جریان‌های جدید و ۵ قالب مختص جریان حذف‌شده. مهاجرت، لینک قالب‌های جدید و پیام‌های موجود را به مقصد معتبر منتقل می‌کند و قالب‌های قدیمی را با حفظ سابقه غیرفعال می‌کند. ۲۳ نوع اعلان پنل و ۲۵۵ پیام موجود با لینک قدیمی نیز در همین انتقال پوشش داده می‌شوند؛ در زمان بررسی، هیچ‌کدام از این ۲۵۵ پیام در صف ارسال نبودند.

شناسهٔ واقعی بعضی نوع‌های پوش با عدد enum یکسان نبود؛ برای نمونه شناسهٔ `PushClinicReserveApprovalRequired` در دیتابیس ۱۰۱۱۱ و مقدار منطقی آن در کد ۱۳۷ بود. انتخاب قالب و رفتار ارسال در کد به نام نوع اعلان وابسته شد؛ کلیدهای واقعی دیتابیس حفظ می‌شوند. این اصلاح نیز هنوز روی سرور اجرا یا با ارسال واقعی آزمایش نشده است.

«—» یعنی در مسیر بررسی‌شده فراخوانی مستقیمی برای آن گیرنده/کانال وجود ندارد. «پوش ادمین» با «اعلان زنگ پنل» دو مسیر جدا هستند. پیامک‌ها با **نام قالب** و پوش‌ها با **نام enum** نوشته شده‌اند؛ متن نهایی از تنظیمات/قالب فعال خوانده می‌شود.

## ۱. ثبت اولیه و پرداخت

| رویداد واقعی | مشتری | مرکز / ارائه‌دهنده | ادمین | منبع |
| --- | --- | --- | --- | --- |
| ساخت سفارش محصولِ پرداخت‌نشده | — | — | — | `ProductOrderService.InsertAsyncDto`؛ اعلان ثبت در callback پرداخت است. [۱] |
| پرداخت موفق سفارش، شامل پرداخت کیف پول | پیامک `UserRegisterOrder`؛ پوش عمومی ثبت سفارش ندارد | پیامک `StoreRegisterOrder` به موبایل متمایز فروشگاه‌ها؛ پوش `PushRegisterOrderStore` به کاربران همان فروشگاه‌ها که حذف/قفل نشده‌اند | پیامک `AdminNewProductOrder`؛ پوش `PushRegisterOrderAdmin`؛ اعلان `ProductOrderRegistered` | `ProductOrderService.ProductPaymentCallback` → `ProductOrderRegisteredNotifier.NotifyAsync`؛ در تراکنش، پس از Commit در scope جدا. [۱،۲] |
| سفارش با ارسال زمان‌دار | — در اعلان اولیهٔ این نوع ارسال | پوش `PushShipmentAwaitingSeller` و پیامک `ProductOrderSlotStore` | — در این شاخه؛ اعلان عمومی پرداخت سطر بالا برقرار است | `ShipmentService.CreateForPaidOrderAsync` و ایجاد shipment زمان‌دار؛ وابسته به شیوهٔ حمل. [۳] |
| سفارش با ارسال فوری | پوش `PushOrderExpressUser` و پیامک `ProductOrderExpressUser` | پوش `PushShipmentExpressAwaitingSeller` و پیامک `ProductOrderExpressStore` | — در این شاخه؛ اعلان عمومی پرداخت برقرار است | ایجاد shipment فوری در `ShipmentService`. [۳] |
| ساخت رزرو پرداخت‌نشدهٔ کلینیک / مربی / آرایشگاه | — | — | — | اعلان ثبت در callback پرداخت است. [۴–۶] |
| پرداخت موفق کلینیک | پیامک `ServiceReserveForUser` | پوش `PushClinicReserveApprovalRequired` به مالک؛ پیامک `ServiceReserveForProvider` به موبایل مالک | پیامک `AdminNewClinicReserve`؛ پوش `PushRegisterReserveAdmin`؛ اعلان `ClinicReserve.Registered` | `ClinicReserveService.ClinicReservePaymentCallback` → `ClinicNotifier.ReservePaidAsync`. [۴] |
| پرداخت موفق مربی | پیامک `ServiceReserveForUser` | پوش `PushCoachReserveApprovalRequired` به مالک؛ پیامک `ServiceReserveForProvider` به موبایل مالک | پیامک `AdminNewCoachReserve`؛ پوش `PushRegisterReserveAdmin`؛ اعلان `CoachReserve.Registered` | `CoachReserveService.CoachReservePaymentCallback` → `CoachNotifier.ReservePaidAsync`. [۵] |
| پرداخت موفق آرایشگاه | پیامک `GroomerReserveForUser` | پوش `PushGroomerReserveApprovalRequired` به مالک؛ پیامک `GroomerReserveForGroomer` | پیامک `AdminNewGroomerReserve`؛ پوش `PushRegisterReserveAdmin`؛ اعلان `GroomerReserve.Registered` | `GroomerReserveService.GroomerReservePaymentCallback` → `GroomerNotifier.ReservePaidAsync`. [۶] |
| **ساخت رزرو پانسیون / مهد پت، پیش از پرداخت** | پیامک `PansionReserveForUser`؛ پوش `PushRegisterPansionUser` | پیامک `PansionReserveForPansion` و پوش `PushRegisterPansionProvider` به `Pansion.Provider.User` | پیامک `AdminNewPansionReserve`؛ پوش `PushRegisterPansionAdmin`؛ اعلان `PansionReserveRegistered` | `PansionReserveService.InsertAsyncDto` پس از Commit → `SendCreatedNotificationsAsync`. اگر مشتری/مالک موجود نباشد این متد بازمی‌گردد. [۷] |
| پرداخت موفق پانسیون / مهد پت | اعلان ثبت دوباره ارسال نمی‌شود | پوش `PushPansionReserveApprovalRequired` به مالک ارائه‌دهنده؛ ورود به انتظار تأیید مرکز | اعلان ثبت دوباره ارسال نمی‌شود | `PansionReserveService.PansionReservePaymentCallback`. پانسیون روزانه و مهد ساعتی همین جریان را دارند. [۷] |
| ساخت ثبت‌نام پرداخت‌نشدهٔ مدرسه | — | — | — | `SchoolReserveService.InsertAsyncDto`. [۸] |
| پرداخت موفق مدرسه | **پوش/پیامک ثبت مستقیم ندارد** | **پوش/پیامک ثبت مستقیم ندارد** | پیامک `AdminNewSchoolReserve`؛ پوش `PushRegisterReserveAdmin`؛ اعلان `SchoolReserve.Registered` | `SchoolReservePaymentCallbackCoreAsync`، با جلوگیری از اجرای دوباره برای `IsReserved`. [۸] |
| ساخت خرید مشاورهٔ پرداخت‌نشده | — | — | — | `ConsultationPurchaseService.PurchaseAsync`؛ فعال‌سازی جداست. [۹] |
| پرداخت مشاورهٔ فوری | پوش `PushConsultationPurchasedUser`؛ پیامک ندارد | پوش `PushConsultationPurchasedAgent` به همهٔ عاملان مجاز؛ پیامک ندارد | **پوش/پیامک/اعلان ثبت ادمین در این مسیر ندارد** | `ConsultationPurchaseActivator` → `NotifyPurchasedAsync` با ۳ ثانیه تأخیر؛ job جبرانی هر دقیقه. [۹،۱۰] |
| پرداخت مشاورهٔ ساعت‌دار | پوش `PushConsultationBookedUser`؛ پیامک ندارد | پوش `PushConsultationBookedAgent` به عاملان مجاز؛ پیامک ندارد | — | همان متد، شاخهٔ `ScheduledStart`. [۱۰] |

عاملان مجاز مشاوره: مالک کلینیک/مربی به‌علاوهٔ اعضای فعال، حذف‌نشده و پذیرفته‌شدهٔ همان تیم؛ برای مالک مستقل `ProviderId` فعلاً فقط کاربر مالک ارائه‌دهنده. مرجع: `ConsultationOwners.AgentUserIdsAsync` و `MemberUserIdsAsync` در [۱۱].

## ۲. تأیید، لغو، تغییر زمان و تکمیل

| رویداد | مشتری | مرکز / همکار | ادمین و شرط مهم | منبع |
| --- | --- | --- | --- | --- |
| تأیید / رد / انقضای مهلت تأیید کلینیک و مربی | پوش‌های `Push{Clinic/Coach}ReserveApproved/Rejected/Expired`؛ پیامک ندارد | — | درخواست بازپرداختِ لازم جداگانه بررسی می‌شود | `*ReserveApprovalService` → notifier مربوطه. [۴،۵] |
| همان رویدادها در آرایشگاه | پوش‌های `PushGroomerReserveApproved/Rejected/Expired` + پیامک‌های `GroomerReserveApprovedForUser/RejectedForUser/ExpiredForUser` | — | همان جداسازی بازپرداخت | [۶] |
| لغو مشتری در کلینیک / مربی / آرایشگاه | اعلان مستقل تأیید لغو به خود مشتری ندارد | پوش `Push{Kind}ReserveCancelledByBooker` به مالک؛ **فقط آرایشگاه** پیامک `GroomerReserveCancelledForGroomer` نیز دارد | — در notifier | [۴–۶] |
| لغو ادمین در کلینیک / مربی / آرایشگاه | پوش `Push{Kind}ReserveCancelledByAdmin`؛ **فقط آرایشگاه** پیامک `GroomerReserveCancelledByAdminForUser` نیز دارد | — | خود اقدام ادمین اعلان ثبت جدید نمی‌سازد | [۴–۶] |
| تأیید / رد / انقضای پانسیون و مهد | پوش `PushPansionReserveApproved/Rejected/Expired`؛ پیامک ندارد؛ لغو مالک نیز `Rejected` می‌فرستد | — | رد/انقضا/لغوِ مستلزم پول، درخواست بازپرداخت می‌سازد؛ متن موفقیت به معنی واریز فوری نیست | `PansionReserveApprovalService`. [۱۲] |
| لغو ثبت‌نام مدرسه | پوش/پیامک لغو مستقیم ندارد | پوش ثبت لغو به مدرسه ندارد | درخواست بازپرداخت در صورت مبلغ مثبت؛ پس از بازشدن ظرفیت به افراد صف پوش `PushSchoolWaitlistSeatOpen` می‌رود | `SchoolReserveService.UpdateCancelDto` و `SchoolWaitlistNotifier.NotifySeatOpenAsync`. [۸،۱۳] |
| پیشنهاد تغییر زمانِ پنج رزرو مستقل، شامل مهد | پوش `PushReserveTimeChange` با حالت `offer` | — تا پاسخ مشتری | زمان قبلی تا پذیرش معتبر است؛ پیشنهاد منقضی/بسته ارسال نمی‌شود | `ReservationTimeChanges.RecordAsync` و `IsOfferCurrentAsync`. [۱۴] |
| پذیرش / رد پیشنهاد زمان | برای کلینیک/مربی پس از پذیرش پوش `Push{Kind}ReserveRescheduled` + پیامک `ServiceReserveRescheduledUser`؛ آرایشگاه پوش + پیامک `GroomerReserveRescheduledForUser`؛ پانسیون/مدرسه اعلان ثانویهٔ مشابه ندارند | پوش `PushReserveTimeChange` حالت `decision` به پیشنهاددهنده؛ در مسیرهایی که `byOwner=false` است notifier کلینیک/مربی پوش مالک و آرایشگاه پوش+پیامک مالک نیز دارد | کلینیکِ دارای سفر پیوندخورده می‌تواند پیامک `ServiceReserveRescheduledDriver` و پوش `PushServiceReserveRescheduledDriver` به راننده بدهد | `RespondAsync`، `VenueRescheduleWorkflow.DecideAsync/WithBookingAsync` و notifierها؛ فقط **پذیرش** موجب `NotifyMovedAsync` است. [۴–۶،۱۴] |
| سپردن رزرو کلینیک / مربی / آرایشگاه به همکار | — | پوش `PushVenueReserveAssigned` به `AssigneeUserId` | — | `Assign...` در سرویس رزرو → `ReserveAssignedAsync`. [۴–۶] |
| تکمیل کلینیک / مربی / آرایشگاه | پوش/پیامک تکمیل مستقیم در `CompleteAsync` ندارد | — | ثبت امتیاز باشگاه، اعلان مستقل تکمیل نیست | `*ReserveService.CompleteAsync`. [۴–۶] |
| تکمیل پانسیون / مهد | پوش `PushPansionReserveReviewReminder` برای **۱۲ ساعت بعد** در مسیر `UpdatePansionReserveStatusDto` | — | خود `StaySchoolReserveCompletion.CompleteAsync` این یادآور را نمی‌سازد؛ مسیر فراخوانی مهم است | [۷،۱۵] |
| تکمیل مدرسه / حضور و گواهی | تکمیل مستقیم پوش/پیامک عمومی ندارد؛ ثبت غیبت `PushSchoolSessionMissed` و صدور گواهی `PushSchoolCertificateIssued` دارد | — | فقط هنگام اجرای عملیات حضور/صدور مربوطه | `SchoolTeachingService` و تکمیل رزرو. [۸،۱۶] |
| مشاوره: تخصیص و برداشتن | شروع چت: `PushOnlineSessionChatInvite`؛ شروع تلفنی: `PushOnlineSessionPhoneCallStarted` | تخصیص به دیگری: `PushConsultationAssigned`؛ پس از شروع، بقیهٔ عاملان `PushConsultationTakenByColleague` | تماس صوتی/تصویری با ورود عامل به `CallHub` زنگ می‌خورد: `PushOnlineSessionCallStarted/VideoCallStarted`؛ صرف Start زنگ تماس ایجاد نمی‌کند | `ConsultationSessionService.AssignAsync/StartAsync/NotifyUserAsync`، `CallHub.JoinSessionCall`. [۱۷] |
| مشاوره: لغو دستی مشتری / ادمین و تکمیل | در `CancelAsync/AdminCancelAsync/AdminCompleteAsync/CompleteExpiredAsync` پوش/پیامک پایان یا لغو مستقل ندارد | — | پایان خودکار جلسه و ثبت وضعیت، جایگزین اعلان نیست | [۹،۱۷] |
| مشاوره: انقضای مهلت شروع و بازپرداخت | پوش `PushConsultationExpiredRefund` پس از بازپرداخت موفق به کیف پول | — | مسیر `ExpireOverdueAsync`؛ با لغو دستی متفاوت است | [۹،۱۰] |
| درخواست بازپرداخت رزروهای پنج‌گانه | اعلان مستقیم این job به مشتری ندارد | — | اعلان پنل `ReservationRefund.Pending` برای ردیف pending اعلام‌نشده؛ پس از موفقیت علامت می‌خورد | `ReservationRefundNoticeJob.RunAsync`. [۱۸] |

## ۳. یادآورها و پیگیری

| موقعیت | گیرنده و کانال | زمان / شرط | منبع |
| --- | --- | --- | --- |
| رزرو آنلاین مستقل کلینیک یا مربی، نه خرید Consultation | پوش `Push{Clinic/Coach}OnlineReserveReminderBefore/AtTime` به همکار تخصیص‌یافته، وگرنه مالک | هنگام پرداخت برای ۱۰ دقیقه قبل و سر ساعت صف می‌شود؛ تغییر زمان یادآورهای نرفته را جابه‌جا و لغو آن‌ها را حذف می‌کند؛ مشتری این دو یادآور را نمی‌گیرد | `ClinicNotifier/CoachNotifier.ReservePaidAsync` و `*ReserveReminders.ShiftAsync/RemoveAsync`. [۴،۵] |
| مدرسه: فردا کلاس دارید | مشتریان پرداخت‌شده/شروع‌شده و لغونشده؛ `PushSchoolClassReminderDayBefore` | جلسهٔ فعال در بازهٔ ۲۰ تا ۲۸ ساعت آینده؛ job ساعتی در دقیقهٔ ۱۵ | `SchoolTeachingService.SendDayBeforeRemindersAsync`. [۱۶،۲۳] |
| مدرسه: نزدیک شروع | مشتریان ثبت‌نامِ پرداخت‌شده و لغونشده؛ `PushSchoolClassStarting` | جلسات غیر ویدئویی در ۱۰ دقیقهٔ آینده؛ job هر ۵ دقیقه، یک‌بار برای هر جلسه | `SchoolReserveService.SendClassStartingPushesAsync`. [۸،۲۳] |
| مدرسه: زنده، ۵ دقیقه قبل | مشتریان ثبت‌نام فعال؛ `PushSchoolClassReminder5Min` | فقط نوع Live، پنجرهٔ ۵ دقیقه؛ job هر دقیقه، علامت جدا از شروع کلاس | `SchoolCourseLiveService.SendClassReminderPushesAsync`. [۱۹،۲۳] |
| مشاورهٔ ساعت‌دار | مشتری و عاملان: `PushConsultationBookingReminder` | ۳۰ دقیقهٔ پیش از شروع؛ اگر تخصیص دارد: همکار مشخص+مالک، وگرنه همهٔ عاملان | `NotifyBookingRemindersAsync`. [۱۰،۱۱] |
| مشاورهٔ پرداخت‌شده که شروع نشده | عاملان: `PushConsultationUnclaimed` | حداقل ۵ دقیقه از پرداخت، پیش از پایان مهلت؛ برای ساعت‌دار فقط از ۱۰ دقیقه پیش از ساعت رزرو؛ تخصیص‌دار به همکار+مالک | `NotifyUnclaimedAsync`؛ برای هر کاربر/نوع/خرید یک‌بار. [۱۰] |
| پنج دقیقه تا پایان مشاوره | مشتری و عامل شروع‌کننده: `PushConsultationEndingSoon` | وضعیت Active و انقضا در ۵ دقیقهٔ آینده | `NotifyEndingSoonAsync`. [۱۰] |
| پرداخت شکست‌خورده / درگاه بی‌پاسخ | فقط مشتری: پوش `PushPaymentFailed`؛ سپس پیامک `PaymentFailedReminder` | شکست: ۵ دقیقه؛ بی‌پاسخی: ۲۰ دقیقه؛ پیامک حداقل ۱ ساعت بعد از پوش؛ تا ۲۴ ساعت و نبود پرداخت موفق بعدی | `PaymentReminderService.SendFailedPaymentRemindersAsync` و قواعد. [۲۰] |
| رزرو پرداخت‌نشدهٔ پنج‌گانه و مشاوره | فقط مشتری: پوش `PushUnpaidReserve`؛ پیامک `UnpaidReserveReminder` | پوش بعد ۳۰ دقیقه؛ پیامک بعد ۳ ساعت از ثبت و حداقل ۲ ساعت پس از پوش؛ تا ۲۴ ساعت، ضدتکرار و نبود پرداخت موفق/یادآور شکست بعدی | `SendUnpaidReserveRemindersAsync/LoadUnpaidAsync`. [۲۰] |
| بدهی مبلغ نهاییِ رزرو مستقل | فقط مشتری: `PushReserveDebtReminder` و پس از برداشت خودکار `PushReserveDebtCollected` | job برداشت هر ۵ دقیقه و یادآور هر ۱۵ دقیقه با پنجره/کلید ضدتکرار؛ پیامک ندارد | `ReserveDebtService.CollectForUserAsync/SendDebtRemindersAsync` و `ReserveDebtRules`. [۲۱،۲۳] |
| سفارش: پردازش/ارسال/لغو | مشتری: پردازش `PushProccessOrderUser`، پیامک `ProductOrderChangeStatus`؛ پاسخ لغو `ProductOrderCancelAnswer` (ایمیل نیز با گیرندهٔ موجود)؛ ارسال پست `ProductOrderShippedPost`؛ میاره `ProductOrderShippedMiare` + `PushShipmentShippedUser` | وابسته به انتقال وضعیت و شیوهٔ حمل | `ProductOrderService.ChangeStatusAsync/AnswerCancelRequestAsync/TrySendPostShippedAsync` و `ShipmentService`. [۱،۳] |
| سفارش: عدم آمادگی فروشنده/تأخیر/تحویل | فروشگاه: `PushShipmentSellerReminder` + `ProductOrderSellerReminderStore` و پوش/پیامک آماده‌سازی؛ مشتری: `PushShipmentSellerExpiredUser/PushShipmentDelayedUser/PushOrderAskReceived`؛ ادمین: `PushShipmentSellerNotReadyAdmin/PushShipmentLateAdmin` | jobهای shipment و شرایط مهلت؛ تأیید دریافت مشتری به فروشگاه پیامک `ProductOrderReceivedStore` و پوش `PushOrderReceivedStore` و به ادمین `PushOrderReceivedAdmin`؛ عدم دریافت پوش‌های پیگیری دارد؛ هشدار/تأیید خودکار `PushProductOrderAutoDeliveryWarning/AutoDelivered` | `ShipmentService.ProcessUnconfirmedAsync` و پیگیری حمل؛ `ProductOrderService.ConfirmDeliveryAsync/AutoConfirmDeliveriesAsync/Notify...`. [۱،۳] |

## ۴. شرط رسیدن پیام و موارد نیازمند تصمیم محصول

- **پوش عمومی:** `PushPattern.IsActive` باید برقرار باشد؛ نبود `PushSetting` مجاز است و وجود آن با `IsEnabled=false` ارسال را متوقف می‌کند. FCM/WebPush فقط اشتراک فعال همان کاربر با `Platform != panel` را می‌گیرد. SignalR زنده مستقل تلاش می‌شود؛ نبود اشتراک دستگاه می‌تواند ردیف ارسال را ناموفق ثبت کند، حتی اگر SignalR رسیده باشد. ردیف زمان‌دار را dispatcher job می‌فرستد؛ داخل تراکنش پرداخت، ارسال فوریِ پشتیبانی‌شده بعد از Commit موکول می‌شود. مرجع [۲۲].
- **پیامک:** موبایل و `SmsSetting` با Label همان `MessageTypeEnum` لازم است؛ تنظیم نبودن باعث ارسال‌نشدن می‌شود. شماره/درگاه و قالب کاوه‌نگار نیز باید معتبر باشند. پیامک ثبت ادمین در صف مستقل قرار می‌گیرد، با شمارهٔ عادی‌شده ضدتکرار دارد و ادمین‌های فعال/قفل‌نشده و نقش‌های دارای مجوز Admin را هدف می‌گیرد؛ job هر دقیقه صف را تخلیه می‌کند. **پوش عمومی ادمین** فقط `RoleEnum.Admin` را می‌گیرد؛ این دو فهرست گیرندگان یکسان نیستند. مرجع [۲،۲۲،۲۳].
- **زنگ و پوش پنل:** NoticeType فعال لازم است؛ کلید رویداد ضدتکرار است. `SendPush=true` مسیر سیستم‌عامل پنل را فعال می‌کند و اشتراک فعال WebPush با `Platform=panel` و کلیدهای VAPID لازم دارد. این مسیر از پوش عمومی ادمین مستقل است؛ ساخت اعلان از درخواست Admin عمداً در `NoticeEventService.IsAdminEndpoint` کنار گذاشته می‌شود. مرجع [۲۴].
- **ساعت سکوت:** یادآورهای پرداخت/رزرو تابع `MarketingQuietHours` هستند: پوش ۹ تا ۲۱:۳۰، پیامک ۹ تا ۲۱، جمعه پیامک از ۱۱. این قاعدهٔ یادآوری به معنی توقف همهٔ پیام‌های تراکنشی نیست. مرجع [۲۰].
- **فقدان‌های مشاهده‌شده:** پرداخت مدرسه به مشتری و مدرسه پیام ثبت مستقیم ندارد؛ خرید مشاوره پیامک و اعلان ثبت ادمین ندارد؛ کلینیک/مربی SMS تأیید/رد/لغو ندارند؛ تکمیل اکثر رزروها و لغو دستی مشاوره اعلان مستقیم ندارند. اعلان پانسیون پیش از پرداخت ارسال می‌شود و می‌تواند رزروی را خبر دهد که بعداً پرداخت نمی‌شود. یادآور نظر پانسیون به مسیر خاص تغییر وضعیت وابسته است. این‌ها توصیف کد فعلی‌اند؛ اعلان جدیدی در این بررسی اضافه نشده است.
- سند [قدیمی تخصیص مشاوره](../../docs/ai/CONSULTATION_ASSIGNMENT_AND_NOTIFICATIONS.md) برای منطق تخصیص قابل استفاده است، اما مسیرهای Companion و شرط قدیمی «کارکنان خدمت ۱۵» آن منسوخ‌اند؛ قرارداد فعلی `/api/Provider` و مالک/اعضای مستقل [۱۱] مبناست.

## ۵. ارجاع کد

مسیرها از ریشهٔ `backend` هستند؛ نام متد در سطرهای ماتریس آمده است.

| شماره | فایل |
| --- | --- |
| ۱ | [ProductOrderService](../Application/Services/Order/ProductOrderSrv/ProductOrderService.cs) |
| ۲ | [ProductOrderRegisteredNotifier](../Application/Services/Order/ProductOrderSrv/ProductOrderRegisteredNotifier.cs)، [AdminRegistrationSms](../Application/Services/Setting/SmsSrv/AdminRegistrationSms.cs) |
| ۳ | [ShipmentService](../Application/Services/Order/ShippingSrv/ShipmentService.cs) |
| ۴ | [ClinicNotifier](../Application/Services/ClinicSrvs/ClinicNotifier.cs)، [ClinicReserveService](../Application/Services/ClinicSrvs/ClinicReserveSrv/ClinicReserveService.cs)، [ClinicReserveApprovalService](../Application/Services/ClinicSrvs/ClinicReserveSrv/ClinicReserveApprovalService.cs)، [ClinicReserveReminders](../Application/Services/ClinicSrvs/ClinicReserveReminders.cs) |
| ۵ | [CoachNotifier](../Application/Services/CoachSrvs/CoachNotifier.cs)، [CoachReserveService](../Application/Services/CoachSrvs/CoachReserveSrv/CoachReserveService.cs)، [CoachReserveApprovalService](../Application/Services/CoachSrvs/CoachReserveSrv/CoachReserveApprovalService.cs)، [CoachReserveReminders](../Application/Services/CoachSrvs/CoachReserveReminders.cs) |
| ۶ | [GroomerNotifier](../Application/Services/GroomerSrvs/GroomerNotifier.cs)، [GroomerReserveService](../Application/Services/GroomerSrvs/GroomerReserveSrv/GroomerReserveService.cs)، [GroomerReserveApprovalService](../Application/Services/GroomerSrvs/GroomerReserveSrv/GroomerReserveApprovalService.cs) |
| ۷ | [PansionReserveService](../Application/Services/PansionSrvs/PansionReserveSrv/PansionReserveService.cs) |
| ۸ | [SchoolReserveService](../Application/Services/SchoolSrvs/SchoolReserveSrv/SchoolReserveService.cs) |
| ۹ | [ConsultationPurchaseService](../Application/Services/ConsultationSrvs/ConsultationPurchaseSrv/ConsultationPurchaseService.cs)، [ConsultationPurchaseActivator](../Application/Services/ConsultationSrvs/ConsultationPurchaseSrv/ConsultationPurchaseActivator.cs) |
| ۱۰ | [ConsultationNotificationService](../Application/Services/ConsultationSrvs/ConsultationNotificationSrv/ConsultationNotificationService.cs)، [ConsultationRules](../Application/Common/Enumerable/ConsultationEnums.cs) |
| ۱۱ | [ConsultationOwner و ConsultationOwners](../Application/Services/ConsultationSrvs/ConsultationOwnerSrv/ConsultationOwner.cs) |
| ۱۲ | [PansionReserveApprovalService](../Application/Services/PansionSrvs/PansionReserveSrv/PansionReserveApprovalService.cs) |
| ۱۳ | [SchoolWaitlistNotifier](../Application/Services/SchoolSrvs/SchoolWaitlistSrv/SchoolWaitlistService.cs) |
| ۱۴ | [ReservationTimeChanges](../Application/Services/ReserveRescheduleSrv/ReservationTimeChanges.cs)، [VenueRescheduleWorkflow](../Application/Services/ReserveRescheduleSrv/VenueRescheduleWorkflow.cs) |
| ۱۵ | [StaySchoolReserveCompletion](../Application/Services/ReserveCompleteSrv/StaySchoolReserveCompletion.cs) |
| ۱۶ | [SchoolTeachingService](../Application/Services/SchoolSrvs/SchoolTeachingSrv/SchoolTeachingService.cs) |
| ۱۷ | [ConsultationSessionService](../Application/Services/ConsultationSrvs/ConsultationSessionSrv/ConsultationSessionService.cs)، [CallHub](../Api/Hubs/CallHub.cs) |
| ۱۸ | [ReservationRefundNoticeJob](../Application/Services/ReservationReviewSrv/ReservationRefundNoticeJob.cs) |
| ۱۹ | [SchoolCourseLiveService](../Application/Services/SchoolSrvs/SchoolCourseLiveSrv/SchoolCourseLiveService.cs) |
| ۲۰ | [PaymentReminderService](../Application/Services/MarketingSrv/PaymentReminderService.cs)، [PaymentReminderRules](../Application/Services/MarketingSrv/PaymentReminderRules.cs)، [MarketingQuietHours](../Application/Services/MarketingSrv/MarketingQuietHours.cs) |
| ۲۱ | [ReserveDebtService](../Application/Services/ReserveDebtSrv/ReserveDebtService.cs)، [ReserveDebtRules](../Application/Services/ReserveDebtSrv/ReserveDebtRules.cs) |
| ۲۲ | [PushNotificationService](../Application/Services/CommonSrv/PushNotificationSrv/PushNotificationService.cs)، [ReservationAdminPush](../Application/Services/CommonSrv/PushNotificationSrv/ReservationAdminPush.cs)، [SmsService](../Application/Services/Setting/SmsSrv/SmsService.cs)، [MessageSenderService](../Application/Services/Setting/MessageSenderSrv/MessageSenderService.cs) |
| ۲۳ | [Program و ثبت jobها](../Api/Program.cs) |
| ۲۴ | [NoticeEventService](../Application/Services/Setting/NoticeSrv/NoticeEventService.cs)، [PanelNoticePushService](../Application/Services/Setting/NoticeSrv/PanelNoticePushService.cs)، [VenueReserveAdminNotice](../Application/Services/Setting/NoticeSrv/VenueReserveAdminNotice.cs) |
