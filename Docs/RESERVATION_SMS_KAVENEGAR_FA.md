# فقط پیامک‌های جدید رزرو برای کاوه‌نگار

31 قالب جدید پس از مقایسه با کاتالوگ دیتابیس، MESSAGE_MAP_TEMPLATES.json و مسیرهای ارسال قبلی. قالب‌های هم‌کاربرد اولیه/یادآوری ادغام شده‌اند؛ ۱۴ متن یکسان جانشین فقط یک قالب دارند. پوشِ موجود به‌تنهایی دلیل حذف SMS نیست.

توکن‌ها: %token شماره رزرو؛ %token2 نام خدمت؛ %token3 ساعت؛ %token10 کد پرونده؛ %token20 لینک کامل مقصد. در API به‌ترتیب Token1 تا Token5. فقط توکن‌های مصرف‌شده در متن لازم‌اند. نام قالب دقیقاً برابر Label است.

این فایل صرفاً قالب است و زمان‌بندی یا پرونده‌سازی را فعال نمی‌کند. تکرار ارسال باید با کلید رویداد کنترل شود. قالب‌های قبلی قرارداد توکن خودشان را دارند؛ نگاشت زیر مجوز استفاده از توکن‌های جدید برای قالب قدیمی نیست. در ثبت/تأیید/لغو، قالب اختصاصی نوع خدمت و علت لغو انتخاب شود؛ نام‌های نمونه در گزارش معادل برای همه خدمات نیستند.

## رزرو جدید؛ وندور تأیید نکرده / admin

قالب: `ReserveFlowProviderAcceptAdmin` — گیرنده: admin

```text
هشدار پاستیل: رزرو %token تا پایان مهلت توسط ارائه‌دهنده تأیید نشده است. پرونده %token10 نیازمند رسیدگی شماست: %token20
```

## رزرو جدید؛ وندور تأیید نکرده / backup

قالب: `ReserveFlowProviderAcceptBackup` — گیرنده: admin

```text
هشدار پاستیل: پرونده %token10 مرتبط با رزرو %token هنوز توسط ادمین کشیک پذیرفته نشده است. لطفاً رسیدگی کنید: %token20
```

## وندور پذیرفته اما ساعت تعیین نکرده / initial

قالب: `ReserveFlowTimeMissingInitial` — گیرنده: provider

```text
پاستیل: لطفاً ساعت مراجعه رزرو %token را مشخص کنید: %token20
```

## وندور پذیرفته اما ساعت تعیین نکرده / admin

قالب: `ReserveFlowTimeMissingAdmin` — گیرنده: admin

```text
هشدار: زمان رزرو %token هنوز مشخص نشده. پرونده %token10 برای ادمین ایجاد شد: %token20
```

## مشتری زمان پیشنهادی را تأیید نکرده / initial

قالب: `ReserveFlowCustomerTimeInitial` — گیرنده: customer

```text
پاستیل: برای رزرو %token ساعت %token3 پیشنهاد شده است. لطفاً تأیید یا درخواست تغییر ثبت کنید: %token20
```

## مشتری زمان پیشنهادی را تأیید نکرده / admin

قالب: `ReserveFlowCustomerTimeAdmin` — گیرنده: admin

```text
پاستیل / پشتیبانی: مشتری هنوز زمان رزرو %token را تأیید نکرده است. پرونده %token10 را بررسی کنید: %token20
```

## مشتری پرداخت لازم را انجام نداده / admin

قالب: `ReserveFlowPaymentAdmin` — گیرنده: admin

```text
هشدار عملیات: پرداخت رزرو %token تکمیل نشده است. پرونده %token10 را بررسی کنید: %token20
```

## ارائه‌دهنده آمادگی پیش از خدمت را تأیید نکرده / initial

قالب: `ReserveFlowProviderReadyInitial` — گیرنده: provider

```text
پاستیل: لطفاً آمادگی حضور برای رزرو %token در ساعت %token3 را تأیید کنید: %token20
```

## ارائه‌دهنده آمادگی پیش از خدمت را تأیید نکرده / admin

قالب: `ReserveFlowProviderReadyAdmin` — گیرنده: admin

```text
هشدار عملیات: وندور آمادگی رزرو %token را تأیید نکرده. پرونده %token10: %token20
```

## زمان شروع گذشته؛ وندور شروع را ثبت نکرده / initial

قالب: `ReserveFlowProviderStartInitial` — گیرنده: provider

```text
پاستیل: شروع خدمت رزرو %token ثبت نشده است. لطفاً وضعیت حضور را اعلام کنید: %token20
```

## زمان شروع گذشته؛ وندور شروع را ثبت نکرده / admin

قالب: `ReserveFlowProviderStartAdmin` — گیرنده: admin

```text
هشدار: شروع خدمت رزرو %token ثبت نشده است. پرونده %token10 نیاز به بررسی دارد: %token20
```

## پایان زمان خدمت؛ وندور اتمام را ثبت نکرده / admin

قالب: `ReserveFlowProviderCompleteAdmin` — گیرنده: admin

```text
هشدار: خدمت رزرو %token پس از موعد هنوز تکمیل نشده. پرونده %token10 را بررسی کنید: %token20
```

## وندور پایان را ثبت کرده؛ مشتری تأیید نکرده / initial

برای رسید اولیهٔ رزرو مربی، قالب `CoachReserveFinalAmount` را در کاوه‌نگار ثبت کنید. توکن اول شمارهٔ عمومی رزرو، توکن دوم مبلغ نهایی به تومان و توکن بیستم لینک جزئیات همان رزرو است. مایگریشن `20261201160000_CoachCompletionReceipt` تنظیمات داخلی پیامک و پوش را اضافه می‌کند.

```text
رزرو مربی شما در پاستیل به شماره %token با مبلغ نهایی %token2 تومان تکمیل شد. مشاهده جزئیات رزرو %token20
```

قالب: `ReserveFlowCustomerCompleteInitial` — گیرنده: customer

```text
پاستیل: ارائه‌دهنده پایان خدمت رزرو %token را ثبت کرد. لطفاً نتیجه را تأیید یا مشکل را گزارش کنید: %token20
```

## وندور پایان را ثبت کرده؛ مشتری تأیید نکرده / admin

قالب: `ReserveFlowCustomerCompleteAdmin` — گیرنده: admin

```text
پاستیل / پشتیبانی: تأیید مشتری برای پایان رزرو %token ثبت نشده. پرونده %token10: %token20
```

## وندور رزرو را رد کرده؛ نیاز به جایگزین / initial

قالب: `ReserveFlowProviderDeclineInitial` — گیرنده: admin

```text
پاستیل / عملیات: رزرو %token توسط وندور رد شده است. لطفاً جایگزین بررسی شود: %token20
```

## عدم حضور مشتری یا عدم پاسخ در محل / initial

قالب: `ReserveFlowCustomerNoShowInitial` — گیرنده: customer

```text
پاستیل: ارائه‌دهنده برای رزرو %token اعلام حضور کرده است. لطفاً وضعیت حضور خود را مشخص کنید: %token20
```

## عدم حضور مشتری یا عدم پاسخ در محل / admin

قالب: `ReserveFlowCustomerNoShowAdmin` — گیرنده: admin

```text
پاستیل / عملیات: احتمال عدم حضور مشتری در رزرو %token ثبت شده است. پرونده %token10: %token20
```

## لغو رزرو؛ بررسی وجه یا ظرفیت باقی مانده / initial

قالب: `ReserveFlowCancelReviewInitial` — گیرنده: admin

```text
پاستیل / پشتیبانی: رزرو %token لغو شده و نیازمند تعیین تکلیف وجه/ظرفیت است: %token20
```

## بازپرداخت تأییدشده اجرا نشده / initial

قالب: `ReserveFlowRefundInitial` — گیرنده: admin

```text
پاستیل / مالی: بازپرداخت رزرو %token نیازمند اقدام است: %token20
```

## گزارش اختلاف یا مشکل خدمت / initial

قالب: `ReserveFlowDisputeInitial` — گیرنده: admin

```text
پاستیل / پشتیبانی: برای رزرو %token گزارش مشکل ثبت شد. پرونده %token10 را بررسی کنید: %token20
```

## پانسیون؛ تحویل نهایی حیوان تأیید نشده / initial

قالب: `ReserveFlowBoardingHandoverInitial` — گیرنده: provider

```text
پاستیل: لطفاً وضعیت تحویل حیوان برای رزرو %token را ثبت کنید: %token20
```

## پانسیون؛ تحویل نهایی حیوان تأیید نشده / admin

قالب: `ReserveFlowBoardingHandoverAdmin` — گیرنده: admin

```text
هشدار: تحویل در رزرو %token ثبت نشده. پرونده %token10: %token20
```

## تأیید قطعی ساعت — وندور

قالب: `ReserveFlowNoticeTimeConfirmedProvider` — گیرنده: provider

```text
پاستیل: ساعت رزرو %token برای %token3 قطعی شد. جزئیات: %token20
```

## تأیید قطعی ساعت — مشتری

قالب: `ReserveFlowNoticeTimeConfirmedCustomer` — گیرنده: customer

```text
پاستیل: زمان رزرو %token برای %token3 ثبت نهایی شد. جزئیات: %token20
```

## یادآوری ۲۴ ساعت قبل — وندور

قالب: `ReserveFlowNoticeDayBeforeProvider` — گیرنده: provider

```text
یادآوری پاستیل: کمتر از ۲۴ ساعت تا خدمت رزرو %token در %token3 باقی مانده است. %token20
```

## یادآوری ۲ ساعت قبل — وندور

قالب: `ReserveFlowNoticeTwoHoursProvider` — گیرنده: provider

```text
پاستیل: حدود ۲ ساعت تا شروع خدمت رزرو %token باقی مانده است. لطفاً آماده باشید. %token20
```

## یادآوری ۲ ساعت قبل — مشتری

قالب: `ReserveFlowNoticeTwoHoursCustomer` — گیرنده: customer

```text
پاستیل: نوبت رزرو %token حدود ۲ ساعت دیگر است. جزئیات: %token20
```

## پرداخت موفق — مشتری

قالب: `ReserveFlowNoticePaymentSuccess` — گیرنده: customer

```text
پاستیل: پرداخت رزرو %token با موفقیت ثبت شد. رسید را از اینجا ببینید: %token20
```

## شروع خدمت — مشتری

قالب: `ReserveFlowNoticeServiceStarted` — گیرنده: customer

```text
پاستیل: شروع خدمت رزرو %token توسط ارائه‌دهنده ثبت شد. وضعیت: %token20
```

## ثبت شکایت — مشتری

قالب: `ReserveFlowNoticeDisputeReceived` — گیرنده: customer

```text
پاستیل: گزارش شما درباره رزرو %token دریافت شد. کد پیگیری %token10. وضعیت: %token20
```

## نتیجه رسیدگی — مشتری

قالب: `ReserveFlowNoticeResolvedCustomer` — گیرنده: customer

```text
پاستیل: پرونده مرتبط با رزرو %token بررسی شد. نتیجه را در حساب خود مشاهده کنید: %token20
```
