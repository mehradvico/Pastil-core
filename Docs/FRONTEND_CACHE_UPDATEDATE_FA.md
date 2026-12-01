# قرارداد UpdateDate برای کش محتوای فرانت

تاریخ تهیه: ۲۰۲۶-۱۱-۲۸ — وضعیت: مایگریشن نهایی شد؛ ۷۹ ستون و ۷۹ trigger فعال در دیتابیس تأیید شدند و تاریخچه EF ثبت شده است. بیلد و تست توسط عامل اجرا نشده‌اند.

این نسخه نهایی برای تحویل به تیم فرانت است. فهرست ۱۱۰ مسیر GET در بخش ۱۱، نگاشت ۷۹ موجودیت و ۱۷۰ نام DTO در بخش ۱۰ و مثال پیاده‌سازی کش در بخش ۶ آمده است. جستجوی ترکیبی `POST /api/Search` هم در بخش ۱۱ توضیح داده شده است.

### شروع سریع برای فرانت

1. مقدار `updateDate` را از خود رکورد بخوانید و رشته کامل آن را ذخیره کنید.
2. کش را بر اساس مسیر، query، زبان و در صورت نیاز محدوده کاربر/فروشگاه جدا کنید.
3. پاسخ تازه را بر اساس سیاست تازگی دریافت کنید؛ این قرارداد endpoint سبک نسخه یا پاسخ `304` ندارد.
4. داده تازه، ترتیب اعضا، حذف‌ها و `totalCount` را اعمال کنید. تاریخ مساوی فقط برای پردازش فیلدهای خود همان رکورد قابل استفاده است.
5. قیمت و موجودی را با تاریخ آیتم محصول بررسی کنید؛ تاریخ محصول جای تاریخ آیتم را نمی‌گیرد. برای خدمات هم تاریخ خدمت، بسته و نوع قیمت‌گذاری مستقل است.
6. در اولین انتشار فرانت، نسخه namespace کش را افزایش دهید تا داده‌های قدیمی بدون تاریخ دوباره دریافت شوند.

## ۱. دامنه و معنی تغییر

این قرارداد برای محتوای نمایشی، تنظیمات، محصول، آیتم قابل فروش محصول، تنوع‌ها، کاتالوگ خدمات، بسته‌ها و حالت‌های قیمت‌گذاری، مراکز و داده‌های مرجع است. سفارش، سبد، کیف پول، چت و وضعیت رزرو در این تغییر قرار ندارند. ظرفیت لحظه‌ای، امکان ثبت‌نام و نوبت آزاد، با وجود حضور در بعضی خروجی‌های کاتالوگ، همچنان داده پویا هستند.

نام property در C# برابر `UpdateDate` و نام آن در JSON برابر **`updateDate`** است. فرانت باید همین نام با حروف کوچک ابتدای کلمه را بخواند؛ `Updatedate` و `updatedAt` نام این قرارداد نیستند.

تاریخ از دیتابیس می‌آید و هنگام درج و تغییر رکورد تعیین می‌شود. تاریخِ زمان ارسال پاسخ، ساعت دستگاه کاربر، یا `DateTime.Now` در GET جایگزین آن نمی‌شود. خواندن مجدد یک رکورد بدون تغییر محتوا تاریخ تازه ایجاد نمی‌کند؛ استثنای شمارنده‌های بازدید در بخش ۷ توضیح داده شده است.

ذخیره مجدد همان مقادیر نیز نسخه تازه ایجاد نمی‌کند؛ این موضوع برای مسیرهایی مهم است که EF همراه یک رکورد، گراف مرتبط را هم برای UPDATE علامت می‌زند. مقایسه متن‌ها دقیق است و تغییر حروف، اعراب یا فاصله انتهایی را هم تشخیص می‌دهد. برای مقادیر مکانی هم مختصات و SRID بررسی می‌شوند.

ساختار قبلی پاسخ حفظ شده است. `updateDate` داخل خود رکورد است، نه یک فیلد جدید روی همه envelopeها. این تغییر به‌تنهایی `ETag`، `Last-Modified`، پاسخ `304`، پارامتر `updatedSince` یا endpoint نسخه ماژول ایجاد نمی‌کند و حجم دانلود پاسخ را کم نمی‌کند. کاربرد آن شناسایی تغییر رکورد و جلوگیری از پردازش، ذخیره‌سازی و رندر غیرضروری پس از دریافت پاسخ است.

## ۲. نوع، فرمت و مقایسه

نوع C# برای ستون‌های جدید `DateTime` و نوع TypeScript در شبکه `string` است. تاریخ‌های موجود با نوع nullable حفظ شده‌اند؛ برای نمونه بسته مشاوره ممکن است برای داده‌های قدیمی `null` داشته باشد. هنگام مهاجرت تدریجی، نبود فیلد، `null`، رشته خالی یا تاریخ حداقل دات‌نت را نسخه معتبر تلقی نکنید.

```ts
type CacheDated = {
  updateDate?: string | null;
};

function validRevision(value: unknown): value is string {
  return typeof value === 'string' &&
    value.length > 0 &&
    !value.startsWith('0001-01-01');
}

function sameOwnRevision(a: CacheDated, b: CacheDated): boolean {
  return validRevision(a.updateDate) &&
    validRevision(b.updateDate) &&
    a.updateDate === b.updateDate;
}
```

مقادیر ISO 8601 هستند؛ نمونه صرفاً نمایشی: `2026-11-28T14:10:32.1234567`. قرارداد فعلی این پروژه برای این تاریخ‌ها زمان محلی سرور است و دیتابیس `SYSDATETIME()` تولید می‌کند؛ این تغییر آن را به UTC تبدیل نمی‌کند. نبود `Z` را UTC فرض نکنید، `Z` به انتهای مقدار نچسبانید و مقدار را برای کلید نسخه با timezone مرورگر بازنویسی نکنید. timezone محیط استقرار باید ثابت باشد.

**نسخه را به‌صورت رشته کامل مقایسه و ذخیره کنید.** تبدیل به `new Date(...).getTime()`، بریدن میلی‌ثانیه‌ها، نمایش شمسی یا گرد کردن ممکن است دو تغییر نزدیک را یکسان کند. مقایسه `!==` برای تشخیص تغییر کافی است؛ از مقایسه ساعت کلاینت با تاریخ سرور استفاده نکنید. یکنواخت بودن افزایش تاریخ برای همان رکورد در UPDATEهای دیتابیس رعایت می‌شود، نه میان دو رکورد مستقل.

`sameOwnRevision` فقط درباره فیلدهای همان رکورد صحبت می‌کند. برابر بودن تاریخ والد به معنی یکسان بودن عکس، فرزند، قیمت مشتق‌شده، شمارنده یا کل payload نیست.

## ۳. محل فیلد در پاسخ

| شکل پاسخ | مسیر تاریخ |
|---|---|
| `BaseResultDto<T>` برای یک رکورد | `data.updateDate` |
| جستجوی صفحه‌بندی‌شده | `list[i].updateDate` |
| `BaseResultDto<List<T>>` | `data[i].updateDate` |
| آرایه مستقیم | `[i].updateDate` |
| منوی دسته‌بندی | `data.updateDate` و بازگشتی `data.children[i].updateDate` |
| خانه استوری | `data[i].group.updateDate` و `data[i].firstItem.updateDate` |
| پیشنهادهای فروش محصول | `data.productItems[i].updateDate` و `data.offers[i].updateDate` |
| خدمات یک مرکز | `data[i].updateDate`، `data[i].packages[j].updateDate` و برای کلینیک/مربی `packages[j].types[k].updateDate` |
| عکس یا فایل داخل یک رکورد | `picture.updateDate` / `file.updateDate` در همان مسیر قبلی |

نمونه جزئیات؛ فیلدهای تجاری دیگر حذف شده‌اند و مقدار تاریخ نمونه است:

```json
{
  "isSuccess": true,
  "code": 0,
  "messages": [],
  "data": {
    "id": 125,
    "name": "نمونه محصول",
    "updateDate": "2026-11-28T14:10:32.1234567"
  }
}
```

نمونه جستجو:

```json
{
  "pageIndex": 1,
  "pageSize": 20,
  "totalCount": 1,
  "list": [
    { "id": 125, "name": "نمونه", "updateDate": "2026-11-28T14:10:32.1234567" }
  ]
}
```

## ۴. محصول، آیتم و قیمت

`Product.updateDate` تاریخ اطلاعات خود محصول است. هر `ProductItem` تاریخ مستقل دارد؛ تغییر قیمت، موجودی، تخفیف ذخیره‌شده، فعال بودن و حذف منطقی آیتم، تاریخ همان آیتم را تغییر می‌دهد. عملیات انجام‌شده با EF، `ExecuteUpdate`، stored procedure یا SQL عادی هم از trigger عبور می‌کنند.

در `GET /api/ProductItem/{id}`، **id شناسه محصول است**. خروجی واقعی `BaseResultDto<ProductItemForProductDto>` است، نه آرایه مستقیم آیتم‌ها. `storeId` در query بر فروشگاه ترجیحی اثر دارد و بخشی از کلید کش است:

```text
data.productItems[]       آیتم‌های قابل فروش؛ هرکدام updateDate مستقل
data.offers[]             بهترین پیشنهاد هر فروشگاه؛ updateDate از آیتم منتخب
data.preferredStoreId     انتخاب وابسته به storeId
data.variety1 / variety2  اطلاعات تنوع با تاریخ مستقل
```

تاریخ `offers[i]` متعلق به `productItemId` آن پیشنهاد است. تغییر آیتم منتخب، تغییر لیست فروشگاه‌ها یا حذف یک پیشنهاد را با جایگزینی کل لیستِ تازه اعمال کنید. خود `offers[]` نسخه سراسری ندارد.

در خروجی جستجوی کوتاه محصول (`SearchProductDto`) فیلد `updateDate` متعلق به محصول و `productItemUpdateDate` متعلق به آیتم منتخب قیمت است. برابر بودن اولی، مجوز نگه داشتن قیمت قدیمی نیست. در کارت‌های `ProductVDto` نیز قیمت ممکن است از آیتم‌های فروشگاه انتخابی محاسبه شده باشد؛ تاریخ محصول به‌تنهایی validator قیمت کارت نیست.

تخفیف زمان‌دار، قیمت نهایی سبد، امکان فروش و موجودی معتبر را هنگام انتخاب فروشگاه، افزودن به سبد و پرداخت مجدداً از مسیرهای جاری دریافت کنید. تاریخ کاتالوگ جای بررسی نهایی تجاری سرور را نمی‌گیرد. خود رسیدن ساعت به پایان تخفیف بدون نوشتن در دیتابیس لزوماً تاریخ را عوض نمی‌کند.

## ۵. خدمات، بسته و وابستگی‌ها

برای کلینیک، مربی و آرایشگاه، خدمت و بسته هرکدام تاریخ مستقل دارند. در کلینیک و مربی، رکوردهای `types[]` که حالت و قیمت ارائه را مشخص می‌کنند نیز تاریخ مستقل دارند. تغییر نوع بسته نباید فقط با تاریخ مرکز یا تاریخ خدمت مقایسه شود.

برای یک کامپوننت ترکیبی، خروجی جدید را دریافت کنید، عضویت و ترتیب مجموعه‌ها را جایگزین کنید و تاریخ رکوردهای خودِ اجزا را جداگانه بررسی کنید. این تغییر تاریخ فرزندان را در والد تجمیع نمی‌کند. مواردی مثل نام خدمت از `Assistance`، کمیسیون مؤثر از مرکز، نام نقش، نام شهر، نام کارمند و ترجمه ممکن است بدون تغییر تاریخ رکورد نمایش‌دهنده تغییر کنند. اگر نسخه همه وابستگی‌ها را در پاسخ ندارید، برای تصمیم به حفظ کل آبجکت از مقایسه payload یا جایگزینی داده تازه استفاده کنید.

`Times` و `Zones` مرکز نیز تاریخ مستقل دارند. ساعت کاری تعریف‌شده با نوبت آزاد و ظرفیت زنده متفاوت است. تغییر رزرو، ظرفیت باقی‌مانده را تغییر می‌دهد و داخل تاریخ محتوای مرکز یا دوره تجمیع نمی‌شود.

## ۶. الگوریتم کش لیست و کلید درخواست

کلید کش باید از روش HTTP، مسیر کامل، تمام queryهای مؤثر و زبان ساخته شود. برای داده‌های نیازمند ورود، هویت کاربر/نقش و محدوده مرکز یا فروشگاه هم در کلید قرار می‌گیرد. نام ماژول به‌تنهایی کلید کافی نیست. مرتب کردن نام پارامترهای query مجاز است؛ حذف پارامترهای مؤثر یا یکی کردن مقدار خالی و مقدار مشخص بدون شناخت API مجاز نیست.

نمونه تفاوت کلیدها:

```text
GET /api/Product?StoreId=10&PageIndex=1&PageSize=20&SortBy=...
GET /api/Product?StoreId=11&PageIndex=1&PageSize=20&SortBy=...
GET /api/ProductItem/125?storeId=10
GET /api/ProductItem/125?storeId=11
GET /api/Clinic/7/Services?petSize=XS
GET /api/Clinic/7/Services?petSize=L
GET /api/CategoryMenu/3?lang=fa
GET /api/CategoryMenu/3?lang=en
```

روند پیشنهادی فرانت:

1. کش مربوط به کلید دقیق را برای نمایش اولیه بخوانید؛ زمان دریافت (`fetchedAt`) را جدا از `updateDate` نگه دارید.
2. بر اساس سیاست تازگی محصول، درخواست همان کلید را بفرستید. این تغییر TTL جدیدی از سرور اعلام نمی‌کند.
3. خطای HTTP، خطای شبکه یا `isSuccess=false` را به‌عنوان داده معتبر در کش ثبت نکنید.
4. در پاسخ موفق، **عضویت، ترتیب، صفحه‌بندی و totalCount را از پاسخ جدید جایگزین کنید**؛ لیست خالیِ موفق باید لیست قبلی را خالی کند.
5. فقط برای بخش مستقل یک رکورد با تاریخ معتبر و مساوی، محاسبه مجدد سنگین را حذف کنید. اجزای تو‌در‌تو، فیلدهای محاسبه‌شده و شمارنده‌ها را جدا بررسی یا با داده تازه جایگزین کنید.
6. پس از mutation موفق، کلیدهای جزئیات و لیست‌های وابسته را invalid و دوباره دریافت کنید. `updateDate` رویداد push برای invalidation نیست.

**از `max(updateDate)` به‌عنوان نسخه لیست استفاده نکنید.** حذف یک رکورد، خروج از فیلتر، تغییر مرتب‌سازی، اضافه شدن به صفحه دیگر و حتی جابه‌جایی اعضا با بیشینه برابر ممکن است. برای تشخیص حذف، پاسخ موفق جدید باید مرجع عضویت همان صفحه باشد. لیست خالی تاریخ ساختگی لازم ندارد.

### نمونه امن برای ثبت پاسخ تازه

این نمونه پس از دریافت موفق پاسخ اجرا می‌شود. `key` باید کلید دقیق درخواست و محدوده دسترسی باشد. نسخه جدید payload همیشه ذخیره می‌شود؛ در نتیجه تغییر وابستگی‌ها، شمارنده‌ها، ترتیب و حذف‌ها با تاریخ مساوی والد از دست نمی‌روند. استفاده از تاریخ برای صرفه‌جویی در محاسبات مستقل، مرحله جداگانه‌ای است.

```ts
type CachedPage<T> = {
  fetchedAt: number;
  totalCount: number;
  list: T[];
};

type PageResponse<T> = {
  totalCount: number;
  list: T[];
};

function acceptFreshPage<T>(
  cache: Map<string, CachedPage<T>>,
  key: string,
  fresh: PageResponse<T>,
): CachedPage<T> {
  const next = {
    fetchedAt: Date.now(),
    totalCount: fresh.totalCount,
    list: fresh.list,
  };
  cache.set(key, next);
  return next;
}
```

`fetchedAt` زمان دریافت در کلاینت است و فقط برای TTL خود کش استفاده می‌شود. `updateDate` نسخه محتواست و برای محاسبه سن کش یا مقایسه با ساعت مرورگر استفاده نمی‌شود. نمونه بالا عمداً کل آبجکت قبلی را با تکیه بر تاریخ والد بازاستفاده نمی‌کند. برای حذف یک محاسبه سنگین روی فیلدهای مستقل، علاوه بر برابری تاریخ، شناسه و نوع رکورد هم باید یکسان باشند؛ برای خروجی چندوابستگی، نسخه تمام ورودی‌های آن محاسبه باید معلوم باشد.

خطای پاسخ را پیش از فراخوانی این تابع مدیریت کنید. پاسخ موفق با `list: []` معتبر است و باید کش همان صفحه را خالی کند. این نمونه فقط شکل پاسخ جستجو را نشان می‌دهد؛ پاسخ‌های `data`دار ابتدا طبق بخش ۳ باز می‌شوند.

## ۷. زمان‌بندی، شمارنده و کش موجود سرور

- تغییر صرف `VisitCount`، `ViewCount` یا `ClickCount` تاریخ محتوای Product، Post، StoryItem و Banner را عوض نمی‌کند. شمارنده‌های تازه را از پاسخ جدید بگیرید؛ برابر بودن تاریخ به معنی برابر بودن این شمارنده‌ها نیست. محتوای واقعی، از جمله LikeCount در استوری، همچنان تاریخ را تغییر می‌دهد.
- تاریخ محصول و پست هنگام GETِ ثبت‌کننده بازدید به‌علت شمارنده به‌تنهایی تغییر نمی‌کند. GET هنوز رفتار قبلی ثبت بازدید را دارد.
- انقضای استوری، زمان انتشار پست، پایان تخفیف، باز شدن یا بسته شدن ثبت‌نام و ظرفیت با گذشت زمان یا تغییر رزرو ممکن است بدون تغییر تاریخ محتوا عوض شوند. از TTL مناسب و زمان‌های `expireDate`، `publishDate` و `discountEndDate` موجود استفاده کنید؛ این قرارداد TTL پیش‌فرض تعیین نمی‌کند.
- `StoryGroup/Home` از قبل کش حافظه پنج‌دقیقه‌ای دارد. سایر مسیرهای دارای `CustomOutputCache` هم از تنظیمات فعلی مدت کش استفاده می‌کنند. دریافت مجدد ممکن است تا پایان TTL موجود سرور همان تاریخ قبلی را بدهد. این تغییر آن کش‌ها را هنگام نوشتن invalid نمی‌کند.
- تاریخ عکس و فایل metadata همان رکورد رسانه است. تغییر بایت‌های فایل در storage با همان مسیر و بدون تغییر رکورد دیتابیس از این قرارداد قابل تشخیص نیست؛ برای فایل جایگزین، URL یا نسخه رسانه هم باید عوض شود.
- خطای شبکه می‌تواند باعث نمایش موقت داده قبلی شود؛ آن را تازه علامت نزنید. خروج از حساب باید کش خصوصی را از دسترس حساب بعدی خارج کند.

## ۸. استقرار و داده قدیمی

مایگریشن: `Persistence/Migrations/20261128120000_ContentCacheUpdateDates.cs`.

مدل، snapshot و مایگریشن با هم تغییر کرده‌اند. ستون‌های جدید غیرnullable هستند و default آن‌ها `SYSDATETIME()` است. رکوردهای موجود در جدول‌هایی که قبلاً این ستون را نداشتند در زمان اعمال مایگریشن یک **baseline استقرار** می‌گیرند؛ این مقدار تاریخ واقعی ویرایش تاریخی نیست. تاریخ‌های موجود پاک یا بازسازی نمی‌شوند. برای ستون‌های nullable قدیمی، `null` تاریخی می‌تواند تا اولین تغییر باقی بماند.

triggerهای اختصاصی هر جدول، تاریخ را در درج و ویرایش تعیین می‌کنند. تاریخ ورودی کلاینت در نوشتن معمول EF منبع اعتبار نیست و مقدار تولیدشده پس از ذخیره خوانده می‌شود. تنظیم EF برای جدول‌های triggerدار، استفاده از SQL Server OUTPUT را غیرفعال می‌کند. به همین دلیل کد تمام سرویس‌هایی که از `DataBaseContext` مشترک استفاده می‌کنند، از جمله File/Payment/RealTime در استقرار هماهنگ باید به نسخه سازگار برسد؛ اجرای نسخه قدیمیِ نویسنده روی جدول triggerدار ممکن است به خطای OUTPUT برسد.

**وضعیت فعلی: استقرار دیتابیس تکمیل شده است.** ابتدا schema آماده شد، سپس کاربر آپلود نسخه جدید سرویس‌ها را تأیید کرد و مرحله نهایی اجرا شد. در اتصال مجدد مستقل، هر ۷۹ ستون با نوع و default مورد انتظار، هر ۷۹ trigger فعال و دقیقاً یک رکورد مایگریشن در تاریخچه EF تأیید شدند. مرحله آماده‌سازی یا فعال‌سازی معوقی برای این تغییر باقی نمانده است و تیم فرانت می‌تواند قرارداد این مستند را استفاده کند.

رسید نهایی در `backups/content-cache-update-dates/20261128-104154-2868406/receipt.json` در ریشه workspace ذخیره شده است. دستور `scripts/Apply-ContentCacheUpdateDates.ps1` بدون گزینه فقط وضعیت را می‌خواند. اجرای بیلد، تست و سناریوهای کاربردی API توسط عامل انجام نشده است؛ تأیید فوق مربوط به schema، triggerها و تاریخچه مایگریشن است.

ثبت تاریخ شامل SQL عادی و stored procedureهایی است که `INSERT`/`UPDATE` عادی انجام می‌دهند. bulk ابزارهایی که triggerها را اجرا نمی‌کنند، غیرفعال کردن trigger و تغییر schema خارج از این تضمین هستند. حذف فیزیکی timestamp قابل‌بازگشتی روی رکورد حذف‌شده ندارد؛ فرانت باید قاعده جایگزینی لیست را رعایت کند.

فایل ماشین‌خوان `FRONTEND_CACHE_UPDATEDATE_INVENTORY.json` کنار این مستند، نگاشت موجودیت، جدول، DTO، nullable بودن و مسیرهای API بررسی‌شده را نگه می‌دارد. ماتریس پایین مرجع دقیق دامنه این تغییر است؛ صرف قرار گرفتن یک endpoint در مسیر عمومی به معنی قابل کش بودن آن با این قرارداد نیست.

## ۹. سناریوهای پذیرش دستی

مایگریشن اعمال شده است. تیم فرانت/QA هنگام اتصال نسخه جدید برنامه این سناریوها را بررسی کند؛ این سناریوهای کاربردی در این تحویل اجرا نشده‌اند:

1. بنر، تنظیمات پایه، دسته‌بندی، محصول، آیتم و بسته خدمت را دریافت کنید؛ فیلد در مسیر درست JSON وجود داشته باشد.
2. پاسخ یک رکورد را بدون تغییر محتوا دوباره بخوانید؛ تاریخ ثابت بماند. برای محصول/پست/استوری شمارنده می‌تواند تغییر کند.
3. عنوان یا وضعیت محتوای همان رکورد را ویرایش کنید؛ GET بعدی پس از انقضای کش سرور تاریخ متفاوت بدهد.
4. قیمت و موجودی آیتم را از مسیر عادی و مسیر گروهی موجود تغییر دهید؛ تاریخ آیتم عوض شود، حتی اگر تاریخ خود محصول ثابت مانده است.
5. قیمت یک type در بسته کلینیک/مربی را تغییر دهید؛ تاریخ همان type در پاسخ کاتالوگ تغییر کند.
6. رکورد جدید بسازید؛ پاسخ پس از SaveChanges مقدار واقعی دیتابیس داشته باشد. پاسخ ساخت بسته نیز برای typeها تاریخ داشته باشد.
7. یک عضو لیست را حذف/غیرفعال کنید؛ پاسخ موفق بعدی، با تاریخ‌های مساوی اعضای باقی‌مانده هم، آن عضو را از کش حذف کند.
8. لیست را کاملاً خالی کنید؛ لیست خالی موفق، کش قبلی را خالی کند.
9. دو فروشگاه، دو زبان و دو petSize را جابه‌جا کنید؛ کش آن‌ها مخلوط نشود.
10. فیلد غایب/null و تاریخ با دقت بیشتر از میلی‌ثانیه را در کلاینت بررسی کنید؛ تاریخ نامعتبر نسخه پایدار تلقی نشود و تغییر نزدیک از دست نرود.
11. انقضای استوری/تخفیف و تغییر ظرفیت رزرو را بررسی کنید؛ UI فقط به تاریخ محتوا تکیه نکرده باشد.
12. برای هر سرویس نویسنده، یک درج و ویرایش روی جدول تحت پوشش انجام دهید؛ خطای ناسازگاری OUTPUT و trigger رخ ندهد.

## ۱۰. ماتریس کامل موجودیت و خروجی

ماتریس و فهرست مسیرها در ادامه از declarationها و controllerهای همین checkout استخراج شده‌اند. نام DTOهای ارث‌بر هم آمده است؛ تاریخ از DTO پایه منتقل می‌شود. در wrapperهای ترکیبی بدون رکورد مستقل، تاریخ روی فرزندان است.

| موجودیت / جدول | وضعیت ستون پیشین | DTOهای حامل تاریخ |
|---|---|---|
| `Assistance` / `Assistances` | جدید، غیرnullable | `AssistanceDto`، `AssistanceVDto`، `SearchAssistanceDto` |
| `AssistanceGroup` / `AssistanceGroups` | جدید، غیرnullable | `AssistanceGroupDto`، `AssistanceGroupVDto` |
| `AssistanceQuestionnaire` / `AssistanceQuestionnaires` | جدید، غیرnullable | `AssistanceQuestionnaireDto`، `AssistanceQuestionnaireVDto` |
| `Banner` / `Banners` | جدید، غیرnullable | `BannerDto`، `BannerVDto` |
| `BaseDetail` / `BaseDetails` | جدید، غیرnullable | `BaseDetailDto` |
| `Brand` / `Brands` | موجود | `BrandDto`، `BrandVDto`، `SearchBrandDto` |
| `Category` / `Categories` | موجود | `CategoryChildrenMinVDto`، `CategoryChildrenVDto`، `CategoryCompleteVDto`، `CategoryDto`، `CategoryParentVDto`، `CategoryVDto`، `SearchCategoryDto` |
| `City` / `Cities` | جدید، غیرnullable | `CityDto`، `CityStateVDto`، `CityVDto`، `LocationBoundaryVDto` |
| `Clinic` / `Clinics` | جدید، غیرnullable | `ClinicDto`، `ClinicMinVDto`، `ClinicVDto`، `SearchClinicDto`، `StoryTargetVDto` |
| `ClinicPicture` / `ClinicPictures` | جدید، غیرnullable | `ClinicPictureVDto` |
| `ClinicService` / `ClinicServices` | جدید، غیرnullable | `ClinicServiceVDto` |
| `ClinicServicePackage` / `ClinicServicePackages` | جدید، غیرnullable | `ClinicServicePackageVDto` |
| `ClinicServicePackagePicture` / `ClinicServicePackagePictures` | جدید، غیرnullable | خروجی مستقل ندارد؛ تاریخ در مدل ذخیره می‌شود |
| `ClinicServicePackageType` / `ClinicServicePackageTypes` | جدید، غیرnullable | `ClinicPackageTypeVDto` |
| `ClinicTime` / `ClinicTimes` | جدید، غیرnullable | `ClinicTimeVDto` |
| `ClinicType` / `ClinicTypes` | جدید، غیرnullable | خروجی مستقل ندارد؛ تاریخ در مدل ذخیره می‌شود |
| `ClinicZone` / `ClinicZones` | جدید، غیرnullable | `ClinicZoneVDto` |
| `Coach` / `Coaches` | جدید، غیرnullable | `CoachDto`، `CoachMinVDto`، `CoachVDto`، `SearchCoachDto`، `StoryTargetVDto` |
| `CoachPicture` / `CoachPictures` | جدید، غیرnullable | `CoachPictureVDto` |
| `CoachService` / `CoachServices` | جدید، غیرnullable | `CoachServiceVDto` |
| `CoachServicePackage` / `CoachServicePackages` | جدید، غیرnullable | `CoachServicePackageVDto` |
| `CoachServicePackagePicture` / `CoachServicePackagePictures` | جدید، غیرnullable | خروجی مستقل ندارد؛ تاریخ در مدل ذخیره می‌شود |
| `CoachServicePackageType` / `CoachServicePackageTypes` | جدید، غیرnullable | `CoachPackageTypeVDto` |
| `CoachTime` / `CoachTimes` | جدید، غیرnullable | `CoachTimeVDto` |
| `CoachZone` / `CoachZones` | جدید، غیرnullable | `CoachZoneVDto` |
| `Code` / `Codes` | جدید، غیرnullable | `CodeDto`، `CodeVDto` |
| `CodeGroup` / `CodeGroups` | جدید، غیرnullable | `CodeGroupDto` |
| `ConsultationPackage` / `ConsultationPackages` | موجود، nullable | `ConsultationPackageItemDto`، `ConsultationPackagePublicVDto`، `SearchConsultationPackageDto` |
| `ContactUsGroup` / `ContactUsGroups` | جدید، غیرnullable | `ContactUsGroupDto` |
| `Country` / `Countries` | جدید، غیرnullable | `CountryDto`، `CountryVDto` |
| `Detail` / `Details` | جدید، غیرnullable | `DetailDto`، `DetailVDto` |
| `Expertise` / `Expertises` | جدید، غیرnullable | `ExpertiseDto`، `ExpertiseGroupDto`، `ExpertiseVDto` |
| `Feature` / `Features` | جدید، غیرnullable | `FeatureDto`، `FeatureMinVDto`، `FeatureVDto`، `ProductFeatureVDto` |
| `FeatureItem` / `FeatureItems` | جدید، غیرnullable | `FeatureItemDto`، `FeatureItemVDto`، `SearchFeatureItemDto` |
| `File` / `Files` | جدید، غیرnullable | `FileDto`، `FileVDto` |
| `Gallery` / `Galleries` | جدید، غیرnullable | `GalleryDto`، `GalleryVDto` |
| `GalleryItem` / `GalleryItems` | جدید، غیرnullable | `GalleryItemDto`، `GalleryItemVDto` |
| `Groomer` / `Groomers` | جدید، غیرnullable | `GroomerDto`، `GroomerMinVDto`، `GroomerVDto`، `SearchGroomerDto`، `StoryTargetVDto` |
| `GroomerPicture` / `GroomerPictures` | جدید، غیرnullable | `GroomerPictureVDto` |
| `GroomerService` / `GroomerServices` | جدید، غیرnullable | `GroomerServiceVDto` |
| `GroomerServicePackage` / `GroomerServicePackages` | جدید، غیرnullable | `GroomerServicePackageVDto` |
| `GroomerServicePackagePicture` / `GroomerServicePackagePictures` | جدید، غیرnullable | خروجی مستقل ندارد؛ تاریخ در مدل ذخیره می‌شود |
| `GroomerTime` / `GroomerTimes` | جدید، غیرnullable | `GroomerTimeVDto` |
| `GroomerZone` / `GroomerZones` | جدید، غیرnullable | `GroomerZoneVDto` |
| `Neighborhood` / `Neighborhoods` | جدید، غیرnullable | `LocationBoundaryVDto`، `NeighborhoodDto`، `NeighborhoodVDto` |
| `Pansion` / `Pansions` | جدید، غیرnullable | `PansionDto`، `PansionFinanceVDto`، `PansionMinVDto`، `PansionVDto`، `SearchPansionDto` |
| `PansionPicture` / `PansionPictures` | جدید، غیرnullable | `PansionPictureDto`، `PansionPictureVDto` |
| `Park` / `Parks` | جدید، غیرnullable | `ParkDto`، `ParkVDto` |
| `ParkPicture` / `ParkPictures` | جدید، غیرnullable | `ParkPictureDto`، `ParkPictureVDto` |
| `Pet` / `Pets` | جدید، غیرnullable | `PetDto`، `PetVDto` |
| `PetBreed` / `PetBreeds` | جدید، غیرnullable | `PetBreedDto`، `PetBreedVDto` |
| `PetBreedCharacteristic` / `PetBreedCharacteristics` | جدید، غیرnullable | `PetBreedCharacteristicDto`، `PetBreedCharacteristicVDto` |
| `Picture` / `Pictures` | جدید، غیرnullable | `PictureDto`، `PictureVDto` |
| `Post` / `Posts` | موجود | `PostDto`، `PostVDto` |
| `PostFile` / `PostFiles` | جدید، غیرnullable | `PostFileDto`، `PostFileVDto` |
| `PostPicture` / `PostPictures` | جدید، غیرnullable | `PostPictureDto`، `PostPictureVDto` |
| `Product` / `Products` | موجود | `ProductDto`، `ProductGroupVDto`، `ProductMinVDto`، `ProductVDto`، `SearchProductDto` |
| `ProductFeatureValue` / `ProductFeatureValues` | جدید، غیرnullable | `ProductFeatureValueDto`، `ProductFeatureValueMinVDto`، `ProductFeatureValueVDto` |
| `ProductFile` / `ProductFiles` | جدید، غیرnullable | `ProductFileDto`، `ProductFileVDto` |
| `ProductItem` / `ProductItems` | جدید، غیرnullable | `ProductItemDto`، `ProductItemForProductVDto`، `ProductItemFullVDto`، `ProductItemShowVDto`، `ProductItemVDto`، `ProductStoreOfferVDto` |
| `ProductPicture` / `ProductPictures` | جدید، غیرnullable | `ProductPictureDto`، `ProductPictureVDto` |
| `Provider` / `Providers` | جدید، غیرnullable | `ProviderDto`، `ProviderMinVDto`، `ProviderVDto` |
| `ProviderRole` / `ProviderRoles` | جدید، غیرnullable | `ProviderRoleDto`، `ProviderRoleVDto` |
| `ReminderCycle` / `ReminderCycles` | جدید، غیرnullable | `ReminderCycleDto`، `ReminderCycleVDto` |
| `ReminderType` / `ReminderTypes` | جدید، غیرnullable | `ReminderTypeDto`، `ReminderTypeVDto` |
| `School` / `Schools` | جدید، غیرnullable | `SchoolDto`، `SchoolVDto`، `SearchSchoolDto`، `StoryTargetVDto` |
| `SchoolCourse` / `SchoolCourses` | جدید، غیرnullable | `SchoolCourseDto`، `SchoolCourseVDto`، `SearchSchoolCourseDto` |
| `SchoolCourseSession` / `SchoolCourseSessions` | جدید، غیرnullable | `SchoolCourseSessionDto` |
| `SchoolCourseVideo` / `SchoolCourseVideos` | جدید، غیرnullable | `SchoolCourseVideoDto` |
| `SchoolPicture` / `SchoolPictures` | جدید، غیرnullable | `SchoolPictureDto`، `SchoolPictureVDto` |
| `State` / `States` | جدید، غیرnullable | `LocationBoundaryVDto`، `StateDto`، `StateVDto` |
| `StaticPage` / `StaticPages` | جدید، غیرnullable | `StaticPageDto`، `StaticPageVDto` |
| `Store` / `Stores` | جدید، غیرnullable | `SearchStoreDto`، `StoreDto`، `StoreFinanceVDto`، `StoreMinVDto`، `StoreVDto` |
| `StoryGroup` / `StoryGroups` | جدید، غیرnullable | `StoryGroupDto`، `StoryGroupVDto` |
| `StoryItem` / `StoryItems` | جدید، غیرnullable | `StoryItemDto`، `StoryItemVDto` |
| `SubscriptionPlan` / `SubscriptionPlans` | جدید، غیرnullable | `SubscriptionPlanDto`، `SubscriptionPlanVDto` |
| `Variety` / `Varieties` | جدید، غیرnullable | `ProductVarietyDto`، `VarietyDto`، `VarietyShowVDto`، `VarietyVDto` |
| `VarietyItem` / `VarietyItems` | جدید، غیرnullable | `ProductVarietyValueDto`، `VarietyItemDto`، `VarietyItemMinVDto`، `VarietyItemVDto` |
| `WeekDay` / `WeekDays` | جدید، غیرnullable | `WeekDayDto`، `WeekDayVDto` |

## ۱۱. فهرست مسیرهای محتوایی بررسی‌شده

همه مسیرهای این جدول GET هستند. نام پارامترها و annotationهای query از امضای controller آمده‌اند؛ مقادیر default همان کد فعلی است. پارامترهای InputDto باز می‌شوند و همان فیلترهای موجود API هستند؛ این تغییر پارامتر تازه‌ای برای کش اضافه نکرده است. تمام آن فیلترها باید در کلید کش قرار بگیرند. در مسیرهایی که خروجی wrapper یا درخت است، جدول بخش ۳ و DTOهای بخش ۱۰ مسیر تاریخ را مشخص می‌کنند. مسیرهای `Site` همان خروجی‌های مشترک سرویس را مصرف می‌کنند؛ کلید کش آن‌ها با مسیر عمومی یکی نیست.

عبارت `{id:long}` در جدول، قید نوع route سمت سرور است؛ در درخواست واقعی فقط عدد جایگزین می‌شود، مثلاً `/api/Clinic/7/Services`. پارامترهای خارج از مسیر در query ارسال می‌شوند، مثلاً `/api/StaticPage?label=about` یا `/api/Brand/Id?id=12`. عبارت‌هایی مثل `[FromQuery]` و `ProductInputDto dto` نام پارامتر شبکه نیستند؛ تعریف ورودی action را نشان می‌دهند. base URL و قواعد ورود هر مسیر همان تنظیمات قبلی پروژه است؛ این تغییر سطح دسترسی را تغییر نداده است.

اسکالرهای ظرفیت و endpointهای اعضای مرکز در این جدول نیامده‌اند و نسخه تاریخ محتوایی برای آن‌ها اضافه نشده است. endpoint جستجوی تجمیعی `POST /api/Search` هم خروجی‌های مشترکِ تاریخ‌دار، از جمله SearchProductDto، را در بخش‌های خودش برمی‌گرداند؛ برای کش آن باید body کامل درخواست نیز جزو کلید باشد. تاریخ سراسری روی پاسخ جستجوی ترکیبی اضافه نشده است.

| مسیر | پارامترهای فعلی action |
|---|---|
| `/api/Assistance` | `[FromQuery] AssistanceInputDto dto` |
| `/api/Assistance/{id}` | `long id` |
| `/api/AssistanceGroup` | `[FromQuery] AssistanceGroupInputDto dto` |
| `/api/Banner` | `[FromQuery] BannerInputDto dto` |
| `/api/BaseDetail/{label}` | `string label` |
| `/api/Brand` | `[FromQuery] BrandInputDto dto` |
| `/api/Brand/category/{categoryLabel}` | `[FromQuery] string categoryLabel` |
| `/api/Brand/Id` | `long id` |
| `/api/Category` | `[FromQuery] CategoryInputDto dto` |
| `/api/Category/label/{label}` | `string label` |
| `/api/Category/{id}` | `long id` |
| `/api/CategoryMenu/{id}` | `long id, string lang = ""` |
| `/api/CategoryParent/{id}` | `long id` |
| `/api/CategorySiteMap/{label}` | `string label` |
| `/api/CategoryStore/id/{storeId}` | `long storeId` |
| `/api/Clinic` | `[FromQuery] ClinicInputDto dto` |
| `/api/Clinic/{id:long}` | `long id` |
| `/api/Clinic/{id:long}/ConsultationPackages` | `long id` |
| `/api/Clinic/{id:long}/Pictures` | `long id` |
| `/api/Clinic/{id:long}/Services` | `long id, string petSize = null` |
| `/api/Clinic/{id:long}/Times` | `long id` |
| `/api/Clinic/{id:long}/Zones` | `long id` |
| `/api/Coach` | `[FromQuery] CoachInputDto dto` |
| `/api/Coach/{id:long}` | `long id` |
| `/api/Coach/{id:long}/ConsultationPackages` | `long id` |
| `/api/Coach/{id:long}/Pictures` | `long id` |
| `/api/Coach/{id:long}/Services` | `long id, string petSize = null` |
| `/api/Coach/{id:long}/Times` | `long id` |
| `/api/Coach/{id:long}/Zones` | `long id` |
| `/api/Common/City` | `[FromQuery] CityInputDto dto` |
| `/api/Common/City/Boundary/{id:long}` | `long id` |
| `/api/Common/City/GetAll` | `بدون پارامتر` |
| `/api/Common/Country` | `[FromQuery] BaseInputDto dto` |
| `/api/Common/File/{id}` | `long id` |
| `/api/Common/Park` | `[FromQuery] ParkInputDto dto` |
| `/api/Common/Picture/{id}` | `long id` |
| `/api/Common/State` | `[FromQuery] StateInputDto dto` |
| `/api/Common/State/Boundary/{id:long}` | `long id` |
| `/api/ContactUsGroup` | `[FromQuery] BaseInputDto dto` |
| `/api/Detail` | `[FromQuery] DetailInputDto dto` |
| `/api/Detail/label/{label}` | `string label` |
| `/api/EndUser/Assistance` | `[FromQuery] AssistanceInputDto dto` |
| `/api/EndUser/AssistanceQuestionnaire` | `[FromQuery] AssistanceQuestionnaireInputDto dto` |
| `/api/EndUser/Code` | `[FromQuery] CodeInputDto dto` |
| `/api/EndUser/ConsultationPackage` | `[FromQuery] long? providerId, [FromQuery] long? clinicId, [FromQuery] long? coachId` |
| `/api/EndUser/Store` | `[FromQuery] StoreInputDto dto` |
| `/api/EndUser/Store/{id}` | `long id` |
| `/api/Expertise` | `[FromQuery] ExpertiseInputDto dto` |
| `/api/Expertise/groups` | `بدون پارامتر` |
| `/api/Feature` | `[FromQuery] FeatureInputDto dto` |
| `/api/Gallery` | `[FromQuery] GalleryInputDto dto` |
| `/api/Gallery/label/{label}` | `string label` |
| `/api/GalleryItem` | `[FromQuery] GalleryItemInputDto dto` |
| `/api/Groomer` | `[FromQuery] GroomerInputDto dto` |
| `/api/Groomer/{id:long}` | `long id` |
| `/api/Groomer/{id:long}/Pictures` | `long id` |
| `/api/Groomer/{id:long}/Services` | `long id, string petSize = null` |
| `/api/Groomer/{id:long}/Times` | `long id` |
| `/api/Groomer/{id:long}/Zones` | `long id` |
| `/api/Neighborhood` | `[FromQuery] NeighborhoodInputDto dto` |
| `/api/Neighborhood/Boundary/{id:long}` | `long id` |
| `/api/Pansion` | `[FromQuery] PansionInputDto dto` |
| `/api/Pansion/{id}` | `long id` |
| `/api/PansionSiteMap` | `بدون پارامتر` |
| `/api/ParkPicture` | `[FromQuery] ParkPictureInputDto dto` |
| `/api/ParkPicture/{id}` | `long id` |
| `/api/Pet` | `[FromQuery] PetInputDto dto` |
| `/api/PetBreed` | `[FromQuery] PetBreedInputDto dto` |
| `/api/Post` | `[FromQuery] PostInputDto dto` |
| `/api/Post/{id}` | `long id` |
| `/api/PostProduct/{id}` | `long id` |
| `/api/PostSiteMap` | `بدون پارامتر` |
| `/api/Product` | `[FromQuery] ProductInputDto dto` |
| `/api/Product/BoughtTogether` | `[FromQuery] long productId, [FromQuery] int take = 8` |
| `/api/Product/Similar` | `[FromQuery] long productId, [FromQuery] int take = 12` |
| `/api/Product/{id}` | `long id` |
| `/api/ProductFeatureValue` | `[FromQuery] ProductFeatureValueInputDto dto` |
| `/api/ProductFile` | `[FromQuery] ProductFileInputDto dto` |
| `/api/ProductItem/{id}` | `long id, [FromQuery] long? storeId = null` |
| `/api/ProductItem2/{id}` | `long id, long? varietyItem1Id, long? varietyItem2Id, [FromQuery] long? storeId = null` |
| `/api/ProductPicture` | `[FromQuery] ProductPictureInputDto dto` |
| `/api/ProductRelate` | `[FromQuery] ProductRelateDto dto` |
| `/api/ProductSiteMap` | `بدون پارامتر` |
| `/api/ReminderCycle` | `[FromQuery] ReminderCycleInputDto dto` |
| `/api/ReminderCycle/{id}` | `long id` |
| `/api/ReminderType` | `[FromQuery] ReminderTypeInputDto dto` |
| `/api/School` | `[FromQuery] SchoolInputDto dto` |
| `/api/School/{id}` | `long id` |
| `/api/SchoolCourse` | `[FromQuery] SchoolCourseInputDto dto` |
| `/api/SchoolCourse/{id}` | `long id` |
| `/api/Site/Assistance` | `[FromQuery] AssistanceInputDto dto` |
| `/api/Site/Assistance/{id:long}` | `long id` |
| `/api/Site/Banner` | `[FromQuery] BannerInputDto dto` |
| `/api/Site/Banner/{id:long}` | `long id` |
| `/api/Site/Gallery` | `[FromQuery] GalleryInputDto dto` |
| `/api/Site/Gallery/label/{label}` | `string label` |
| `/api/Site/Pansion` | `[FromQuery] PansionInputDto dto` |
| `/api/Site/Pansion/{id:long}` | `long id` |
| `/api/Site/Post` | `[FromQuery] PostInputDto dto` |
| `/api/Site/Post/{id:long}` | `long id` |
| `/api/Site/Store` | `[FromQuery] StoreInputDto dto` |
| `/api/Site/Store/{id:long}` | `long id` |
| `/api/StaticPage` | `string label` |
| `/api/Store` | `[FromQuery] StoreInputDto dto` |
| `/api/Store/{id}` | `long id` |
| `/api/StoryGroup` | `[FromQuery] StoryGroupInputDto dto` |
| `/api/StoryGroup/Home` | `بدون پارامتر` |
| `/api/StoryItem` | `[FromQuery] StoryItemInputDto dto` |
| `/api/StoryItem/{id}` | `long id` |
| `/api/WeekDay` | `بدون پارامتر` |

## ۱۲. تحویل به تیم فرانت

چک‌لیست پیاده‌سازی: نام `updateDate`، حفظ دقت کامل رشته، کلید دقیق درخواست، جایگزینی عضویت لیست، بررسی وابستگی‌ها، تفکیک قیمت/موجودی/ظرفیت و شمارنده‌ها، fallback برای تاریخ نامعتبر، invalidation پس از نوشتن و پاک‌سازی کش خصوصی هنگام خروج از حساب.

در نخستین انتشار فرانت پس از این تغییر، نسخه namespace کش را افزایش دهید تا داده‌های ذخیره‌شده پیش از وجود تاریخ دوباره دریافت شوند. نسخه schema کش کلاینت با تاریخ تغییر یک رکورد دو مفهوم متفاوت است.

مایگریشن `20261128120000_ContentCacheUpdateDates` ثبت شده و هر ۷۹ trigger فعال است. `updateDate` برای تغییرات تحت پوشش فعال است. سناریوهای پذیرش کاربردی، بیلد و تست توسط عامل اجرا نشده‌اند.
