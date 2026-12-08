# معماری ارسال لحظه‌ای پاستیل

## ساختار

- `Entities/Entities/ShippingField`: Quote، Shipment و Enumهای دامنه
- `Application/Services/Order/ShippingSrv/Provider`: قرارداد Provider و تیپاکس برای روش آنلاین فروشگاه نرخ واقعی هر روش پرداخت را جداگانه می‌گیرد. راه‌اندازی حساب و وب‌هوک در [راهنمای راه‌اندازی تیپاکس](TIPAX_OPERATIONS_FA.md) و قرارداد کلاینت‌ها در [راهنمای اپ نماینده](TIPAX_REPRESENTATIVE_APP_FA.md) آمده است. الوپیک و اسنپ‌باکس همچنان از Adapter آزمایشی استفاده می‌کنند.

### میاره (Miare) — اولین Adapter زنده

Adapter میاره (`MiareShippingProvider.cs`) مستقیماً به API واقعی میاره وصل است:

- `GetQuoteAsync`: استعلام واقعی قیمت روی `GET /estimate/price/` (Base URL جدای Accounting:
  `Shipping:Miare:AccountingBaseUrl` / `.../api/accounting`، جدا از Base URL بالا که مخصوص Trip Management
  است). طبق قرارداد فعلی، عدد خام پاسخ میاره بدون تقسیم بر ۱۰ مبلغ تومانی Quote، سبد و وب‌اپ است؛
  `Shipping:Miare:AmountUnit` فقط برای سازگاری با تنظیمات قدیمی باقی مانده و عدد را تغییر نمی‌دهد.
  جزئیات تصمیم قدیمی: `PRE_LAUNCH_BACKEND_FIXES_FA.md` ← «واحد مبلغ‌های میاره». اگر `area_coverage` پاسخ `false` باشد، استعلام Fail می‌شود (پیام:
  `ShippingProviderAreaNotCoveredFormat`).
- `CreateShipmentAsync` / `CancelShipmentAsync`: واقعی، روی `POST /trips/` و `POST /trips/{id}/cancel/`.
- **Webhook**: `Api/Controllers/Shipping/MiareWebhookController.cs` روی `POST /api/webhooks/miare` رویدادهای میاره

  پیلود v2 میاره به شکل `{ "event": "assigned", "trip": { "id": "...", "state": "pickup" } }` است؛
  `id` و `state` باید از `trip` خوانده شوند. نسخه‌های قبلی این دو فیلد را از ریشه می‌خواندند و
  بنابراین همهٔ رویدادهای واقعی را بدون به‌روزرسانی مرسوله رد می‌کردند. خطای پردازش اکنون HTTP 500
  برمی‌گرداند تا میاره دوباره تلاش کند. Job `MiareTripReconcile` هر پنج دقیقه سفرهای فعال ۱۴ روز اخیر
  را از `GET /trips/{id}/` می‌خواند تا وضعیت رویدادهای ازدست‌رفته، از جمله سفارش‌های قبلی، جبران شود.
  (`state_changed`, `delivered`, `courier_assigned`, ...) را دریافت می‌کند. هدر `Authorization: Token <key>`
  با `Shipping:Miare:ApiKey` تطبیق داده می‌شود؛ همیشه سریع `200` برمی‌گرداند (طبق رفتار Retry میاره: تا ۵ بار
  با فاصله‌ی ۵ ثانیه روی غیر ۲XX) و خطاها فقط لاگ می‌شوند. پردازش واقعی در
  `ShipmentService.HandleMiareWebhookAsync` است: `state` سفر میاره به `ShipmentStatusEnum` نگاشت می‌شود
  (`assign_queue→Requested`, `pickup→Accepted`, `dropoff→PickedUp`, `delivered→Delivered`,
  `canceled_by_*→Cancelled`, `returning→Failed`).
  - مبلغ واقعی `delivery_cost` (هزینه‌ی سفر نزد میاره، به تومان — مبلغی متفاوت از `ChargedPrice`/`QuotedPrice`
    که مبلغ دریافتی از مشتری‌اند) روی رویداد `delivered` در ستون جدید `Shipment.ProviderCost` (ریال، بعد از
    ضرب‌در‌ده) ذخیره می‌شود. Migration: `AddShipmentProviderCost` (فقط تولید شده؛ هنوز روی دیتابیس اجرا نشده،
    طبق قانون شماره ۵ در CLAUDE.md اصلی پروژه اجرای آن نیاز به تایید و اقدام صریح کاربر دارد).
- توکن فعلی مربوط به محیط Staging میاره است (`ws.staging.miare.ir` / `www.staging.miare.ir`)، نه Production؛
  آدرس Webhook بالا هنوز باید نزد میاره ثبت شود (از طریق پنل یا پشتیبانی میاره).

## دیتابیس

Migrationها:

```text
AddLiveShippingProviders
AddShipmentProviderCost
```

`AddLiveShippingProviders`:

- جدول‌های `ShippingQuotes` و `Shipments` را ایجاد می‌کند.
- Snapshot ارسال را به `CartStores` و `ProductOrderStores` اضافه می‌کند.
- تنظیم Provider را به `Deliveries` اضافه می‌کند.
- وزن و ابعاد ارسال را به `Products` اضافه می‌کند.
- Codeهای الوپیک و اسنپ‌باکس را در گروه فعلی DeliveryType درج می‌کند.

`AddShipmentProviderCost`:

- ستون `ProviderCost` (`float`, nullable) را به `Shipments` اضافه می‌کند — هزینه‌ی واقعی سفر نزد میاره
  (از Webhook، رویداد `delivered`)، جدا از `ChargedPrice`/`QuotedPrice`.

