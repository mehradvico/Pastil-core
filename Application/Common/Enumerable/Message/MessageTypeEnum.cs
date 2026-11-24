namespace Application.Common.Enumerable.Message
{
    public enum MessageTypeEnum
    {
        FreeText = 0,
        Otp = 1,
        ForgetPassword = 2,
        ChangeEmail = 3,
        ChangeMobile = 4,
        UserRegisterOrder = 5,
        AdminRegisterOrder = 6,
        StoreRegisterOrder = 7,
        AdminRegisterTicket = 8,
        UserRegisterTicket = 9,
        TicketAssignAdmin = 10,
        TicketAnswerd = 11,
        IncreaseWallet = 12,
        UserSignUp = 13,
        UserSignIn = 14,
        UserLikeProduct = 15,
        UserContactUs = 16,
        AdminContactUs = 17,
        TrackingCode = 18,
        ProductOrderCancelRequest = 19,
        ProductOrderCancelAnswer = 20,
        ProductOrderReserve = 21,
        UserChooseDriver = 23,
        DriverRequest = 24,
        DriverAccepted = 25,
        UserReminderOneDayAgo = 26,
        UserReminderOneWeekAgo = 27,
        UserReminderTomorrow = 28,
        CancelReserve = 29,
        ServiceReserveForProvider = 30,
        ServiceReserveForProviderUser = 31,
        ServiceReserveForUser = 32,
        UserAcceptOperatorChange = 34,
        AdminNotifyUserResponse = 35,
        AdminNotifyTrip = 36,
        CargoUser = 37,
        CargoAdmin = 38,
        RequestAllDrivers = 39,
        DriverNotAcceptedYet = 40,
        ProductOrderChangeStatus = 41,
        PansionReserveForUser = 42,
        PansionReserveForPansion = 43,
        PansionReserveForAdmin = 44,
        PansionReserveCancelForAdmin = 45,
        // اضافه‌شده به انتهای enum عمداً؛ این enum به‌صورت ordinal تلویحی است و مقادیر قبلی نباید جابه‌جا شوند.
        UserReminderToday = 46,
        // پیامک سبد خرید رها شده (الگوی کاوه‌نگار با همین نام: UserAbandonedCart)
        UserAbandonedCart = 47,
        // پیامک ارسال سفارش: میاره (با کد تحویل) و پست (با شماره پیگیری)
        ProductOrderShippedMiare = 48,
        ProductOrderShippedPost = 49,
        // مشتری «تحویل گرفتم» زد: پیامک به ادمین و فروشنده؛ «تحویل نگرفتم»: پیامک به ادمین
        ProductOrderReceivedAdmin = 50,
        ProductOrderReceivedStore = 51,
        ProductOrderNotReceivedAdmin = 52,
        // لغو کامل سفارش / کم یا حذف کردن کالا توسط ادمین یا فروشگاه (مبلغ به کیف پول مشتری برمی‌گردد)
        ProductOrderCancelledByAdminStore = 53,
        ProductOrderCancelledByAdminUser = 54,
        ProductOrderCancelledByStoreAdmin = 55,
        ProductOrderCancelledByStoreUser = 56,
        ProductOrderItemChangedByAdminStore = 57,
        ProductOrderItemChangedByAdminUser = 58,
        ProductOrderItemChangedByStoreUser = 59,
        // تغییر زمان رزرو (کلینیک/مربی/آرایشگاه) توسط نماینده یا ادمین: پیامک به کاربر و به راننده‌ی سفر پت‌رسانِ متصل
        ServiceReserveRescheduledUser = 60,
        ServiceReserveRescheduledDriver = 61,
        // ارسال اکسپرس (میاره + Boost): پیامک فوری به فروشگاه («همین الان پیک بگیرید») و پیامک ثبت به مشتری («۲ تا ۳ ساعت کاری»)
        ProductOrderExpressStore = 62,
        ProductOrderExpressUser = 63,
        // آرایشگاه (Groomer): تأیید/رد خود آرایشگاه، رزرو، تأیید/رد/لغو/تغییر زمان رزرو، دعوت پرسنل (متن‌ها: backend/Docs/GROOMER_FA.md)
        GroomerApprovedForOwner = 64,
        GroomerRejectedForOwner = 65,
        GroomerReserveForUser = 66,
        GroomerReserveForGroomer = 67,
        GroomerReserveApprovedForUser = 68,
        GroomerReserveRejectedForUser = 69,
        GroomerReserveExpiredForUser = 70,
        GroomerReserveCancelledForGroomer = 71,
        GroomerReserveCancelledByAdminForUser = 72,
        GroomerReserveRescheduledForUser = 73,
        GroomerReserveRescheduledForGroomer = 74,
        GroomerStaffInvite = 75,
        VenueRegisteredForOwner = 76,
        // پیامک پرداخت ناموفق، ۱ ساعت بعد (الگوی کاوه‌نگار PaymentFailedReminder؛ %token = نام کاربر)
        PaymentFailedReminder = 77,
        // پیامک رزرو پرداخت‌نشده، ۳ ساعت بعد (الگوی کاوه‌نگار UnpaidReserveReminder؛ %token = نام کاربر)
        UnpaidReserveReminder = 78,
        // ارسال با میاره (بازه‌ای/اکسپرس): پیامک رسمی به فروشگاه برای سفارش جدید در انتظار تأیید، و یادآوری مهلت پاسخ‌گویی
        // (%token = شماره سفارش، %token2 = مهلت مثل «ساعت 10:00» یا «فردا ساعت 10:00»؛ متن‌ها: backend/Docs/MIARE_SHIPPING_SLOTS_FA.md)
        ProductOrderSlotStore = 79,
        ProductOrderSellerReminderStore = 80,
        // سفارش بازه‌ای در حال آماده‌سازی: «موعد ارسال رسید؛ آماده کنید و تحویل پیک را بزنید» و ۳۰ دقیقه بعد «فقط تا … وقت دارید»
        // (%token = شماره سفارش، %token2 = مهلت «آماده تحویل به پیک»؛ متن‌ها: backend/Docs/MIARE_SHIPPING_SLOTS_FA.md)
        ProductOrderReadyNowStore = 81,
        ProductOrderReadyUrgentStore = 82,
        // تأیید درخواست ارائه‌دهندگی (پیش‌ثبت‌نام سایت) توسط ادمین؛ %token = نام متقاضی. لینک ورود به سایت داخل متن قالب است.
        ProviderOnboardingApprovedForUser = 83,
        // OTP شش‌رقمی پنل ادمین؛ مقدارهای قبلی enum نباید جابه‌جا شوند.
        AdminOtp = 84,
        AdminNewProductOrder = 85,
        AdminNewClinicReserve = 86,
        AdminNewPansionReserve = 87,
        AdminNewCoachReserve = 88,
        AdminNewSchoolReserve = 89,
        AdminNewGroomerReserve = 90,
        AdminNewPetResanTrip = 91,
    }
}
