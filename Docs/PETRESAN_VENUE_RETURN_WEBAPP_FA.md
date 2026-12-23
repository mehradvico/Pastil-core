# اعلان شروع مسیر برگشت پت‌رسان در وب‌اپ

پس از ثبت تحویل گرفتن پت توسط راننده، سرور برای صاحب پت اعلان «پت شما در راه برگشت است» می‌فرستد. متن اعلان نوع مرکز را دارد و لینک آن جزئیات همان سفر را باز می‌کند. مسیر پوش وب‌اپ و نمایش مراحل در `app/service-worker/sw.js`، `app/pages/trip/[id].vue` و `app/utils/tripStages.ts` موجود است. پاسخ جزئیات سفر اکنون `venueHandoff` را مستقیم برمی‌گرداند تا وضعیت برگشت از همان پاسخ اولیه خوانده شود.

## برآورد زمان و کرایه قبل از درخواست پت‌رسان

هنگام فعال‌کردن رفت‌وبرگشت در فرم `ReservePetResanReservation`، از پراکسی وب‌اپ بخواهید مسیر زیر را با توکن صاحب رزرو فراخوانی کند. مقدار `venue` برای آرایشگاه `groomer`، برای کلینیک `clinic` و برای مربی `coach` است. شناسه از رزرو همان صفحه خوانده می‌شود. برای درخواست یک‌طرفه `roundTrip: false` بفرستید.

```http
POST /api/EndUser/PriceCalculation/venue/groomer/71
Authorization: Bearer <user-token>
Content-Type: application/json
```

```json
{
  "origin": { "x": 51.38, "y": 35.72 },
  "destination": { "x": 51.43, "y": 35.75 },
  "fromAddress": "نشانی صاحب پت",
  "toAddress": "نشانی آرایشگاه",
  "scheduledLeadMinutes": 60,
  "roundTrip": true,
  "ownerRidesAlong": false,
  "tripOptionIds": []
}
```

```json
{
  "isSuccess": true,
  "code": 0,
  "messages": [],
  "data": {
    "price": 1485000,
    "paymentPrice": 0,
    "roundTrip": true,
    "platformFunded": true,
    "scheduledDepartureAt": "2026-12-24T10:00:00",
    "estimatedWaitingMinutes": 180,
    "waitingUnitPrice": 15000,
    "estimatedWaitingPrice": 540000
  }
}
```

۱. `estimatedWaitingMinutes` را با عنوان «انتظار تقریبی راننده» نمایش دهید. آرایشگاه ۱۸۰ دقیقه و کلینیک و جلسهٔ مربی هرکدام ۶۰ دقیقه هستند. در خدمات اقامتیِ مربی زمان برگشت از خود رزرو می‌آید و فیلد برآورد انتظار خالی است.
۲. `price` کرایهٔ کل با برآورد انتظار است. `estimatedWaitingPrice` سهم انتظار در همان مبلغ و `paymentPrice` سهم پرداختی مشتری است. در حالت رایگان `platformFunded = true` و سهم مشتری صفر است. مبلغ‌ها به تومان‌اند.
۳. با تغییر مسیر، گزینه‌های سفر یا نوع رفت‌وبرگشت برآورد را تازه کنید. با `isSuccess: false` پیام سرور را از `messages[0].item1` بخوانید. نوع مرکز خارج از این مسیر پاسخ HTTP ۴۰۴ دارد. رزرو ناموجود یا متعلق به کاربر دیگر، درخواست نامعتبر و محدودیت‌های محدوده و ساعت درخواست با ساختار خطای سرور برمی‌گردند.
۴. با ثبت تحویل واقعی در مرکز، `venueHandoff.plannedPickupAt` زمان تقریبی گرفتن پت را می‌دهد. راننده می‌تواند پس از تحویل گرفتن واقعی، زودتر یا دیرتر به سمت مشتری حرکت کند. مرحلهٔ برگشت را از `venueHandoff.stage` بخوانید.

## باز کردن سفر از اعلان

۱. سرویس‌ورکر وب‌اپ عنوان و متن اعلان را نمایش می‌دهد و با کلیک روی آن مسیر هم‌مبدأ `/trip/{id}` را باز می‌کند.
۲. صفحهٔ جزئیات با `GET /api/trip/tripItem?id={id}` سفر را می‌خواند. واسط وب‌اپ کوکی `token` را به صورت `Authorization: Bearer` به `GET /api/EndUser/Trip/{id}` می‌فرستد. هر درخواست فقط جزئیات سفر همان کاربر را برمی‌گرداند.
۳. وضعیت را از پاسخ سفر نمایش دهید. مثلا `waitingForVenuePickup` یعنی پت در مرکز است. `returningToCustomer` یعنی پت از مرکز تحویل گرفته شده و به سمت صاحبش در حرکت است. اگر کاربر اعلان قدیمی را پس از تحویل نهایی باز کند، صفحه باید وضعیت تازهٔ سفر را نشان دهد.
۴. برای پیگیری سفر فعال از سازوکار فعلی `/transportation` استفاده کنید. واسط `GET /api/petresan/live/{id}` به `GET /api/EndUser/TripLive/{id}` وصل است و مرحله، وضعیت تحویل و آخرین موقعیت راننده را می‌دهد. اگر قرار است صفحهٔ جزئیات بازمانده نیز بلافاصله به‌روز شود، در بازگشت فوکوس، جزئیات همان شناسه را تازه کنید.

نمونهٔ محتوای پوش:

```json
{
  "title": "پت شما در راه برگشت است",
  "body": "راننده پت شما را از آرایشگاه تحویل گرفت و به سمت نشانی شما در حرکت است.",
  "url": "/trip/4821",
  "tag": "trip-venue-return-4821"
}
```

نمونهٔ درخواست جزئیات:

```http
GET /api/EndUser/Trip/4821
Authorization: Bearer <user-token>
```

نمونهٔ خلاصه‌شدهٔ پاسخ:

```json
{
  "isSuccess": true,
  "code": 0,
  "messages": [],
  "data": {
    "id": 4821,
    "tripStatusId": 76,
    "progressStageId": 3,
    "roundTrip": true,
    "isReturnLeg": true,
    "fromAddress": "نشانی آرایشگاه",
    "toAddress": "نشانی صاحب پت",
    "platformFunded": true,
    "price": 1020000,
    "paymentPrice": 0,
    "venueHandoff": {
      "venueType": "groomer",
      "stage": "returningToCustomer",
      "waitingStartedAt": "2026-12-09T08:00:00+00:00",
      "estimatedWaitingMinutes": 180,
      "plannedPickupAt": "2026-12-09T11:00:00+00:00",
      "estimatedWaitingPrice": 540000,
      "estimatedTripPrice": 1485000,
      "waitingEndedAt": "2026-12-09T08:23:00+00:00",
      "waitingUnitPrice": 15000,
      "waitingPrice": 75000,
      "waitingPriceDifference": -465000
    }
  }
}
```

## نمایش وضعیت و مبلغ

| فیلد | کاربرد در وب‌اپ |
| --- | --- |
| `tripStatusId` | `76` سفر پذیرفته‌شده، `77` لغوشده، `78` تکمیل‌شده. وضعیت نهایی را قبل از نمایش پیام برگشت بررسی کنید. |
| `venueHandoff.venueType` | `clinic` کلینیک، `groomer` آرایشگاه، `coach` مرکز مربی. |
| `venueHandoff.stage` | `outbound` مسیر رفت، `waitingForVenuePickup` انتظار در مرکز، `returningToCustomer` در مسیر بازگشت، `deliveredToCustomer` تحویل نهایی توسط پت‌رسان، `completed` تکمیل دستی، `canceled` لغو. |
| `isReturnLeg` و `progressStageId` | برای سفر قدیمیِ متصل به مرکز که `venueHandoff` ندارد، گرفتن پت برای برگشت از ترکیب `tripStatusId = 76`، `roundTrip = true`، `isReturnLeg = true` و `progressStageId = 3` مشخص می‌شود. نوع مرکز از `clinicReserveId`، `groomerReserveId` یا `coachReserveId` قابل تشخیص است. |
| `waitingStartedAt` و `waitingEndedAt` | زمان UTC ثبت‌شده. پایان انتظار پس از تحویل گرفتن ثبت می‌شود. |
| `price` و `paymentPrice` | `price` کرایهٔ کل است و `paymentPrice` مبلغ قابل پرداخت صاحب پت. در سفر تحت پوشش پاستیل، مبلغ قابل پرداخت صفر می‌ماند. |

بک‌اند هزینهٔ انتظار را به تعداد بازه‌های پنج‌دقیقه‌ای با گرد کردن رو به بالا محاسبه می‌کند. تعرفهٔ برآورد هنگام ثبت سفر ذخیره می‌شود. پس از گرفتن پت از مرکز، `price` مجموع کرایهٔ مسیر و هزینهٔ واقعی انتظار است و `waitingPriceDifference` اختلاف هزینهٔ واقعی با برآورد را نشان می‌دهد. در نمونهٔ بالا انتظار واقعی ۲۳ دقیقه و هزینهٔ آن ۷۵٬۰۰۰ تومان است. در حالت رایگان تسویهٔ این اختلاف بر عهدهٔ پاستیل است و سهم مشتری صفر است.

## خطا و پذیرش

- درخواست جزئیاتِ سفر شخص دیگری با `isSuccess = false` و `data = null` رد می‌شود. خطای دسترسی ممکن است با HTTP `200` برگردد. با نشست منقضی یا خطای شبکه، جریان جاری ورود یا تلاش مجدد وب‌اپ را به‌کار بگیرید.
- API زنده برای سفر پذیرفته‌شدهٔ دارای راننده است. اگر `isSuccess = false` و سفر دیگر فعال نبود، وضعیت نهایی را از API جزئیات بخوانید. برای دریافت‌نشدن موقعیت، زمان و وضعیت برگشت را از دادهٔ سفر نمایش دهید.
- با حساب صاحب پت دارای اشتراک پوش فعال، نخست تحویل پت به کلینیک یا آرایشگاه را ثبت کنید. پیام انتظار باید در صفحهٔ سفر نمایش داده شود. پس از ثبت تحویل گرفتن از مرکز، اعلان «پت شما در راه برگشت است» باید یک بار برسد و با کلیک روی آن پیام برگشت برای همان سفر دیده شود.
- درخواست تحویل گرفتن را تکرار کنید. کرایه و تعداد اعلان‌ها باید ثابت بمانند. پس از تحویل نهایی، باز کردن اعلان قبلی باید وضعیت تکمیل همان سفر را نشان دهد.
- پوش به الگوی فعال `PushTripVenueReturnStarted` وابسته است. این الگو با مایگریشن `20261222100000_SeedTripVenueReturnStartedPush` اضافه می‌شود.
