# قرارداد اپ نماینده برای مالیات، ریز فاکتور و فایل اکسل

نسخهٔ ۲۰۲۶/۱۱/۲۲. مسیرهای زیر برای `clinic`، `coach`، `groomer`، `pansion` و `school` یکسان‌اند. `companion` برای نمایندگی قدیمی نیز پشتیبانی می‌شود. برای نمایش قیمت ردیف، تطبیق دستی، انتقال به کارت‌های رزرو و تحلیل پیوست با یک بار ارسال فایل، [راهنمای پیاده‌سازی اپ ارائه‌دهنده](PROVIDER_INVOICE_MATCHING_FLUTTER_FA.md) را ببینید.

## پیش‌نیاز انتشار

ابتدا migration مربوط به اطلاعات مالی `ReserveInvoices` و افزایش طول `ContentType` به ۱۲۰ کاراکتر اجرا شود، سپس همین نسخهٔ API deploy شود. MIME فایل XLSX بیشتر از طول قدیمی ۴۰ کاراکتر است. اپ نباید پشتیبانی اکسل یا ذخیرهٔ مالیات را با API قدیمی فعال کند. صرف اجرای migration، رفتار API در حال اجرا را عوض نمی‌کند.

## معنای ثبت و تأیید

پیوست فاکتور اختیاری است. تحلیل تصویر یا اکسل فقط پیشنهاد تولید می‌کند؛ هیچ فایل، پکیج، مبلغ رزرو، کیف پول یا وضعیت تکمیل را تغییر نمی‌دهد. ارائه‌دهنده باید تصویر/اکسل، واحد پول، ردیف‌ها، مالیات و مبلغ نهایی را ببیند و تأیید کند.

بارگذاری فایل، ذخیرهٔ اطلاعات مالی تأییدشده و تکمیل خدمت سه عمل جدا هستند. `PUT .../financials` فقط اطلاعات همان پیوست را ثبت می‌کند. برای اعمال مبلغ نهایی یا پکیج‌ها به رزرو، درخواست تکمیل موجود با تأیید جداگانهٔ ارائه‌دهنده لازم است. اپ نباید با ذخیرهٔ فاکتور، تکمیل را خودکار صدا بزند. سهم پاستیل در مرحلهٔ تکمیل طبق مبلغ نهایی تأییدشدهٔ رزرو محاسبه می‌شود.

## دسترسی و شرایط

تمام درخواست‌ها `Authorization: Bearer ...` می‌خواهند. فایل عمومی نیست. مالک مرکز، ادمین و مسئول فعال و پذیرفته‌شدهٔ همان رزرو، مطابق کنترل دسترسی موجود می‌توانند فایل را بخوانند؛ مدرسه و پانسیون از مالکیت مرکز استفاده می‌کنند. برای نوشتن، رزرو باید پرداخت‌شده، لغونشده و تکمیل‌نشده و در زمان مجاز تکمیل باشد. زمان دقیق آمادهٔ تکمیل هر نوع از قرارداد اصلی می‌آید. بعد از تکمیل، فایل و اطلاعات مالی فقط خواندنی‌اند.

## واحدها و فیلدها

| فیلد | قرارداد |
| --- | --- |
| `invoiceCurrency` | واحد اصل فاکتور: `IRR` ریال یا `IRT` تومان |
| `amountsCurrency` | واحد اعداد همین payload؛ در خروجی همیشه `IRT`؛ در ورودی تأیید، اگر نفرستید برابر `invoiceCurrency` فرض می‌شود |
| `currency` | نام سازگار قدیمی واحد خروجی، همیشه `IRT` |
| `subtotal` | جمع قبل از مالیات، nullable |
| `taxAmount` | مبلغ مالیات، nullable؛ صفر فقط وقتی واقعاً صفر است |
| `taxPercent` | درصد بین صفر تا صد، nullable؛ درصد تبدیل ارزی نمی‌شود |
| `discountAmount` | تخفیف، nullable |
| `finalAmount` | مبلغ نهایی مستقل فاکتور؛ در تحلیل nullable، برای ذخیرهٔ تأییدشده الزامی |
| `items` | حداکثر ۱۰۰ ردیف ساختاریافته |
| `requiresConfirmation` | در خروجی تحلیل همیشه `true`؛ این نتیجه هنوز ثبت و تأیید نشده است |
| `warnings` | آرایهٔ کد هشدار، مانند `SPREADSHEET_CACHED_FORMULAS` |
| `contentSha256` | هش بایت‌های تحلیل‌شده، برای اتصال پیش‌نویس به همان پیوست |

مقادیر پولی ذخیره‌شده در دیتابیس همیشه تومان‌اند، با حداکثر دو رقم اعشار. اعداد `IRR` یک بار بر ۱۰ تقسیم می‌شوند. برای فرستادن مجدد خروجی تحلیل به تأیید، حتماً `amountsCurrency:"IRT"` را همراه `invoiceCurrency` اصل فاکتور نگه دارید؛ در غیر این صورت فاکتور ریالی دوباره تقسیم می‌شود. اعداد مالی منفی یا بیش از ۱٬۰۰۰٬۰۰۰٬۰۰۰٬۰۰۰ در واحد ورودی رد می‌شوند. مقدار غایب `null` است و به صفر تبدیل نشود.

هر ردیف این ساختار را دارد؛ همهٔ اعداد پولی از همان `amountsCurrency` پیروی می‌کنند:

```json
{
  "name": "ویزیت",
  "quantity": 1,
  "unitPrice": 960000,
  "netAmount": 960000,
  "taxAmount": 96000,
  "taxPercent": 10,
  "discountAmount": 0,
  "totalAmount": 1056000,
  "matchedPackageId": 165
}
```

`name` الزامی و حداکثر ۳۰۰ کاراکتر است. `quantity` می‌تواند null باشد؛ اگر وارد شود باید بزرگ‌تر از صفر و حداکثر یک میلیون باشد. سایر مبالغ ردیف و درصد مالیات می‌توانند null باشند. `netAmount` مبلغ ردیف قبل از مالیات و `totalAmount` مبلغ آن پس از مالیات است. `matchedPackageId` شناسهٔ واقعی پکیج کاتالوگ همان نوع و مرکز یا null است؛ شناسهٔ ردیف رزرو نیست. در خروجی، `packageId` نام قدیمی همین مقدار و `price` نام قدیمی `totalAmount` است. جمع ردیف‌ها یا قیمت کاتالوگ نباید جای مبلغ نهایی مستقل را بگیرد. سرور از جمع قیمت پکیج‌ها، مالیات یا نرخ فرضی نمی‌سازد.

## ۱. بارگذاری یا جایگزینی فایل

```http
POST /api/Companion/ReserveInvoice/clinic/54
Authorization: Bearer ...
Content-Type: multipart/form-data

file=<invoice.xlsx>
```

دقیقاً یکی از `file` یا فیلد قدیمی `image` ارسال شود. تصویر JPEG، PNG یا WebP با امضای واقعی فایل و فایل `.xlsx` پذیرفته می‌شود؛ PDF، XLS و XLSM پشتیبانی نمی‌شوند. سقف فایل ۸ MiB و کل درخواست ۱۰ MiB است. MIME اعلامی مرورگر مبنای اعتماد نیست.

پاسخ موفق `BaseResultDto<object>` با `isSuccess=true` و `data` حاوی موارد زیر است:

```json
{
  "id": 9,
  "fileName": "invoice.xlsx",
  "contentType": "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
  "createdAt": "2026-11-21T20:00:00Z",
  "size": 12000,
  "contentSha256": "64_HEXADECIMAL_CHARACTERS_FROM_SERVER",
  "currency": "IRT",
  "amountsCurrency": "IRT",
  "invoiceCurrency": null,
  "subtotal": null,
  "taxAmount": null,
  "taxPercent": null,
  "discountAmount": null,
  "finalAmount": null,
  "items": [],
  "financialsConfirmedAt": null,
  "financialsConfirmedByUserId": null
}
```

`id` و `contentSha256` واقعی پاسخ را برای مرحلهٔ تأیید نگه دارید. هر POST فایل قبلی را جایگزین می‌کند و همهٔ مالیات، مبالغ، ردیف‌ها و تأیید مالی قبلی را پاک می‌کند. `createdAt` و زمان تأیید UTC هستند. آپلود بدون تکمیل مجاز است و انصراف از فرم فایل را خودکار حذف نمی‌کند.

## ۲. دریافت فایل و اطلاعات ذخیره‌شده

```http
GET /api/Companion/ReserveInvoice/clinic/54/metadata
GET /api/Companion/ReserveInvoice/clinic/54
```

مسیر metadata همان ساختار `data` پاسخ بارگذاری را برمی‌گرداند؛ `data=null` یعنی فاکتوری ذخیره نشده است. تاریخ `financialsConfirmedAt` غیرnull یعنی متادیتای موجود با اقدام انسانی ذخیره شده است. مسیر دوم بایت فایل را با MIME واقعی برمی‌گرداند؛ XLSX برای دانلود با نام فایل عرضه می‌شود. تصویر را با درخواست دارای توکن بگیرید و در اپ نمایش دهید؛ URL مستقیم بدون هدر احراز هویت کافی نیست.

## ۳. تحلیل تصویر یا اکسل

```http
POST /api/Companion/ReserveInvoiceAnalyze/clinic/54
Authorization: Bearer ...
Content-Type: multipart/form-data

file=<invoice.png or invoice.xlsx>
currency=IRR
```

`currency` واحد اعداد فایل است؛ `IRT` پیش‌فرض است. این مسیر فایل ارسالی را بررسی می‌کند و لازم نیست قبلاً آپلود شده باشد. بارگذاری و تحلیل باید به همان فایل انتخابی کاربر اشاره کنند. فیلد قدیمی `image` پشتیبانی می‌شود، ولی همراه `file` ارسال نشود. پاسخ موفق `BaseResultDto<ReserveInvoiceFinancials>` است:

```json
{
  "isSuccess": true,
  "data": {
    "invoiceCurrency": "IRR",
    "amountsCurrency": "IRT",
    "currency": "IRT",
    "subtotal": 5664000,
    "taxAmount": 566400,
    "taxPercent": 10,
    "discountAmount": null,
    "finalAmount": 6230400,
    "items": [],
    "requiresConfirmation": true,
    "warnings": []
  }
}
```

`items` در پاسخ واقعی ردیف‌های خوانده‌شده را دارد. برای پیوستی که قبلاً آپلود شده، همین مسیر `invoiceId` و `contentSha256` را به‌جای فیلد باینری می‌پذیرد. در پاسخ تحلیل، `items[].suggestion.displayAmount` با `amountSource` نوع مبلغ قابل نمایش را مشخص می‌کند. مبلغ ناخوانا در دادهٔ مالی `null` می‌ماند. سرور تطبیق و نامزدهای هر ردیف را در کاتالوگ همان رزرو بررسی می‌کند. هنگام تأیید، فقط فیلدهای مالی بازبینی‌شده و شناسهٔ انتخابی ثبت می‌شوند. [نمونهٔ ردیف، برچسب‌ها و بازیابی خطا](PROVIDER_INVOICE_MATCHING_FLUTTER_FA.md)

در XLSX مقدار ذخیره‌شدهٔ سلول خوانده می‌شود. فرمول‌ها اجرا یا دوباره محاسبه نمی‌شوند؛ اگر سلول فرمول داشته باشد فقط مقدار cacheشدهٔ فایل، در صورت وجود، استفاده می‌شود و `SPREADSHEET_CACHED_FORMULAS` در warnings می‌آید. مقدار cacheشده ممکن است قدیمی باشد یا وجود نداشته باشد؛ اپ هشدار «ارقام فرمولی اکسل را با فاکتور بررسی کنید» نشان دهد. نام فرمول برای اجرا به جایی ارسال نمی‌شود. فایل دارای بخش ماکرو، لینک خارجی یا فایل جاسازی‌شده رد می‌شود. محدودیت‌ها: ۱۰ برگه، ۱۰٬۰۰۰ سلول، ۱۰۰٬۰۰۰ کاراکتر متن قابل استخراج، ۲٬۰۰۰ کاراکتر در هر سلول و ۳۲ MiB حجم بازشدهٔ ZIP. فایل رمزدار یا خراب رد می‌شود.

## ۴. تأیید و ذخیرهٔ مالی فاکتور

پس از بازبینی کاربر، `id` و هش همان پیوست بازبینی‌شده را بفرستید. برای پیش‌نویس حاصل از تحلیل، هش باید با `data.contentSha256` پاسخ تحلیل برابر باشد. در صورت تفاوت، فایل فعلی نیاز به بازبینی دارد. نمونهٔ زیر مبالغ فاکتور را با واحد تومان ذخیره می‌کند.

```http
PUT /api/Companion/ReserveInvoice/clinic/54/financials
Authorization: Bearer ...
Content-Type: application/json
```

```json
{
  "confirmed": true,
  "invoiceId": 9,
  "contentSha256": "REPLACE_WITH_ACTUAL_SERVER_HASH",
  "financials": {
    "invoiceCurrency": "IRR",
    "amountsCurrency": "IRT",
    "subtotal": 5664000,
    "taxAmount": 566400,
    "taxPercent": 10,
    "discountAmount": 0,
    "finalAmount": 6230400,
    "items": [
      {"name":"ویزیت","quantity":1,"unitPrice":960000,"netAmount":960000,"taxAmount":96000,"taxPercent":10,"discountAmount":0,"totalAmount":1056000,"matchedPackageId":165},
      {"name":"نمونه برداری خونگیری","quantity":1,"unitPrice":289000,"netAmount":289000,"taxAmount":28900,"taxPercent":10,"discountAmount":0,"totalAmount":317900,"matchedPackageId":212},
      {"name":"نمونه برداری تخصصی پوست و لام تماسی","quantity":1,"unitPrice":450000,"netAmount":450000,"taxAmount":45000,"taxPercent":10,"discountAmount":0,"totalAmount":495000,"matchedPackageId":667},
      {"name":"CBC","quantity":1,"unitPrice":700000,"netAmount":700000,"taxAmount":70000,"taxPercent":10,"discountAmount":0,"totalAmount":770000,"matchedPackageId":197},
      {"name":"سیتولوژی تماسی پوست","quantity":1,"unitPrice":1600000,"netAmount":1600000,"taxAmount":160000,"taxPercent":10,"discountAmount":0,"totalAmount":1760000,"matchedPackageId":669},
      {"name":"گسترش مستقیم","quantity":1,"unitPrice":665000,"netAmount":665000,"taxAmount":66500,"taxPercent":10,"discountAmount":0,"totalAmount":731500,"matchedPackageId":670},
      {"name":"سیتولوژی گوش","quantity":1,"unitPrice":1000000,"netAmount":1000000,"taxAmount":100000,"taxPercent":10,"discountAmount":0,"totalAmount":1100000,"matchedPackageId":671}
    ]
  }
}
```

شناسه‌ها فقط مثال مربوط به همین کلینیک‌اند و برای مراکز دیگر قابل استفاده نیستند. اصل فاکتور ۵۶٬۶۴۰٬۰۰۰ ریال جمع قبل مالیات، ۵٬۶۶۴٬۰۰۰ ریال مالیات و ۶۲٬۳۰۴٬۰۰۰ ریال نهایی دارد. درصد ۱۰ و مالیات ردیف‌های مثال با تقسیم مالیات کل و تخصیص متناسب محاسبه شده‌اند؛ روی تصویر مالیات هر ردیف جدا چاپ نشده است. نمونهٔ تأیید، بازبینی انسانی همین تخصیص و صفر بودن تخفیف را فرض می‌کند؛ خروجی مدل نباید دادهٔ چاپ‌نشده را قطعی فرض کند.

پاسخ موفق همان metadata است، با مبالغ، items و `financialsConfirmedAt`/`financialsConfirmedByUserId` پرشده. مبلغ نهایی الزامی است؛ جمع قیمت کاتالوگ یا جمع ردیف‌ها محدودیت برابری با آن ایجاد نمی‌کند. درخواست تأیید مبلغ رزرو را نمی‌نویسد و تکمیل یا کمیسیون ایجاد نمی‌کند. هش به فایل فعلی متصل است: جایگزینی فایل بین بررسی و تأیید خطای ۴۰۹ می‌دهد. در این حالت فایل جدید را دوباره نشان دهید و مجدداً تأیید انسانی بگیرید. برای ذخیرهٔ متادیتا وجود فایل بارگذاری‌شده الزامی است.

## ۵. حذف

```http
DELETE /api/Companion/ReserveInvoice/clinic/54
```

پیش از تکمیل، فایل و اطلاعات مالی وابستهٔ آن با هم حذف می‌شوند. پاسخ موفق `BaseResultDto` با `isSuccess=true` است. حذف فاکتور، پکیج‌ها یا مبلغ رزرو را تغییر نمی‌دهد.

## خطاها و رفتار اپ

خطاهای جدید validation معمولاً `{ "isSuccess": false, "errorCode": "...", "message": "..." }` هستند؛ بعضی خطاها message ندارند. احراز هویت و دسترسی ممکن است پاسخ استاندارد ۴۰۱/۴۰۳/۴۰۴ با بدنهٔ خالی داشته باشند. موفقیت را از HTTP و `isSuccess` با هم بخوانید. جزئیات خطای شبکه را با خالی کردن فرم کاربر پاسخ ندهید.

| HTTP / `errorCode` | معنی و اقدام |
| --- | --- |
| ۴۰۱ / ۴۰۳ | نشست یا دسترسی نامعتبر؛ فرم تأیید ارسال نشود |
| ۴۰۴ | رزرو وجود ندارد؛ یا فایل موجود نیست |
| ۴۰۰ `INVOICE_NOT_EDITABLE` | تحلیل خارج از مرحلهٔ مجاز؛ نوشتن فایل/تأیید در این وضعیت ۴۰۳ است |
| ۴۰۰ `INVOICE_SINGLE_FILE_REQUIRED` | هم image و هم file ارسال شده‌اند |
| ۴۰۰ `INVOICE_FILE_SIZE_INVALID` | فایل غایب، خالی یا بزرگ‌تر از ۸ MiB |
| ۴۱۳ | کل درخواست از سقف ۱۰ MiB عبور کرده است |
| ۴۰۰ `INVOICE_FILE_TYPE_INVALID` | فرمت پشتیبانی نمی‌شود |
| ۴۰۰ `INVOICE_WORKBOOK_INVALID` / `INVOICE_WORKBOOK_EMPTY` | XLSX خراب، رمزدار یا بدون دادهٔ خواندنی |
| ۴۰۰ `INVOICE_WORKBOOK_TOO_LARGE` | محدودیت برگه، سلول، متن یا حجم بازشده رد شده است |
| ۴۰۰ `INVOICE_WORKBOOK_ACTIVE_CONTENT` | ماکرو، لینک خارجی یا بخش جاسازی‌شدهٔ غیرمجاز |
| ۴۰۰ `INVOICE_CURRENCY_INVALID` | واحد باید IRR یا IRT باشد |
| ۴۰۰ `INVOICE_FINANCIALS_REQUIRED` | شیء financials ارسال نشده است |
| ۴۰۰ `INVOICE_AMOUNT_INVALID` / `INVOICE_TAX_PERCENT_INVALID` | مبلغ/درصد نامعتبر |
| ۴۰۰ `INVOICE_ROW_INVALID` / `INVOICE_TOO_MANY_ROWS` | ردیف نامعتبر یا بیشتر از ۱۰۰ ردیف |
| ۴۰۰ `INVOICE_CONFIRMATION_REQUIRED` | confirmed=true صریح ارسال نشده است |
| ۴۰۴ `INVOICE_FILE_REQUIRED` | ابتدا فایل را بارگذاری کنید |
| ۴۰۹ `INVOICE_FILE_CHANGED` | شناسه یا هش با فایل فعلی تطابق ندارد؛ بازبینی مجدد لازم است |
| ۴۰۰ `INVOICE_FINAL_AMOUNT_REQUIRED` | مبلغ نهایی برای تأیید غایب است |
| ۴۰۰ `INVOICE_PACKAGE_INVALID` | تطبیق به پکیج فعال همان مرکز معتبر نیست |
| ۴۲۹ `INVOICE_AI_BUSY` یا محدودکنندهٔ نرخ | تلاش مجدد با فاصله، ورود دستی حفظ شود |
| ۵۰۳ `INVOICE_AI_UNAVAILABLE` / `INVOICE_AI_FAILED` / `INVOICE_AI_RESULT_INVALID` | تحلیل ناموجود یا نامعتبر؛ اطلاعات دستی قابل ثبت بماند |

اپ پیش از تأیید، subtotal، taxAmount، taxPercent، discountAmount، finalAmount و تمام ردیف‌های خوانده‌شده را قابل اصلاح نشان دهد. حذف پکیج قبلی نیاز به تصمیم ارائه‌دهنده دارد. مالیات غایب به صورت `null` نمایش داده شود. پاسخ موفق تأیید شامل metadata تازه است. تکمیل خدمت همچنان اقدام مستقل ارائه‌دهنده است.
