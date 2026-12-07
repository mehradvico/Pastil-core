# قرارداد نشست اپ ارائه‌دهندگان، نسخهٔ dpop-v1

قرارداد عمومی نشست و رفتار فعلی اپ در [راهنمای اپ نماینده](PROVIDER_APP_AUTH_SESSION_FA.md) آمده است.

این قرارداد برای نصب‌هایی فعال می‌شود که هنگام ورود با کلید خصوصی خود امضا می‌کنند. هدف آن بازیابی پاسخ موفقی است که بعد از ثبت چرخش در SQL به گوشی نرسیده است. پنجرهٔ بازیابی **۲۴ ساعت از چرخش موفق** است. زمان‌ها UTC هستند. مهاجرت روی دیتابیس تنظیم‌شدهٔ API (`pastil_db`) اعمال شد. در ۲۰۲۶-۱۲-۰۲ ساعت ۰۷:۱۲ UTC، یک اتصال مستقل پس از commit، ردیف تاریخچه، شش ستون و چهار ایندکس `UserTokens` و ساختار و ایندکس‌های `UsedInstallationProofs` را تأیید کرد. بیلد، تست اجرایی و انتشار API در این مرحله انجام نشد.

## مسیرها

| روش و مسیر | هدر و بدنه | پاسخ موفق |
|---|---|---|
| `GET /api/Account/session-capabilities` | بدون توکن و بدنه | `{"refreshRecovery":true,"protocol":"dpop-v1","algorithm":"ES256","recoveryWindowHours":24}` روی سرور فعال |
| `POST /api/Account/otp` | `Content-Type: application/json`، نمونهٔ `{"mobile":"09120000000"}` | قرارداد موجود ارسال پیامک |
| `POST /api/Account/CheckOtp` | همان نوع محتوا، نمونهٔ `{"mobile":"09120000000","code":"1234"}` | تأیید کد طبق قرارداد موجود. ثبت کلید و صدور توکن در `signin` است. |
| `POST /api/Account/signin` | JSON و `DPoP: <proof>`، نمونهٔ `{"mobile":"09120000000","code":"1234","isAdmin":false,"isSiteAdmin":false,"rememberMe":true}` | جفت توکن و `data.refreshProtocol = "dpop-v1"` |
| `POST /api/Account/refreshtoken` | JSON، `Idempotency-Key: <uuid>` و `DPoP: <proof>`، نمونهٔ `{"token":"access-old-demo","refreshToken":"p1.refresh-old-demo"}` | اولین چرخش و بازیابی هر دو HTTP 200 و محتوای یکسان دارند. |
| `GET /api/EndUser/CurrentUser` | `Authorization: Bearer <access-token>`، بدون بدنه | HTTP 200 و اطلاعات کاربر در `data` |
| `POST /api/Account/signout` برای نشست متصل به کلید | JSON همان جفت مثل تمدید و `DPoP` مخصوص مسیر `signout`، بدون شناسهٔ عملیات | HTTP 200 و `isSuccess:true`. خروج با جفت ذخیره‌شدهٔ قبل از قطع پاسخ نیز خانوادهٔ همان نشست را می‌بندد. |

در ورود با رمز، `password` به بدنهٔ `signin` افزوده می‌شود. حساب دومرحله‌ای به هر دو `password` و `code` نیاز دارد. برای ورود، تمدید و خروج امضاشده، هدر Authorization لازم نیست. `deviceId` و `isAdmin` در بدنهٔ تمدید و خروج اختیاری هستند. پیش‌فرض اپ ارائه‌دهنده به‌ترتیب null و false است. فیلد `token` حاوی access token خام و بدون پیشوند Bearer است. در تمدید می‌توان `token` را حذف یا خالی ارسال کرد. در محاسبهٔ `rqh`، مقدار حذف‌شده، null یا فقط فاصله معادل رشتهٔ خالی است. در خروج امضاشده، ارسال هر دو توکن الزامی است.

## ثبت نصب و ساخت امضا

۱. برای هر نصب یک کلید EC روی منحنی P-256 بسازید و همان کلید را در Android Keystore یا iOS Keychain/Secure Enclave نگه دارید. هنگام هر راه‌اندازی دوباره، همان کلید قبلی را باز کنید. حذف کلید یا نصب مجدد برای ثبت کلید جدید به ورود مجدد نیاز دارد.

۲. هدر `DPoP` یک JWS Compact با سه بخش base64url بدون padding است. سرآیند دقیقاً سه عضو دارد. نمونهٔ شکل آن `{"typ":"dpop+jwt","alg":"ES256","jwk":{"kty":"EC","crv":"P-256","x":"…","y":"…"}}` است. مختصات x و y هر کدام ۳۲ بایت big-endian هستند. کلید خصوصی هرگز در JWK فرستاده نمی‌شود. سرور پس از احراز هویت، اثرانگشت SHA-256 کلید عمومی را روی نشست ثبت و به جانشین‌ها منتقل می‌کند. این پروفایل اثبات را روی عملیات حساب اعمال می‌کند. API منابع مثل CurrentUser همچنان Bearer می‌پذیرند. [RFC 9449](https://www.rfc-editor.org/rfc/rfc9449.html) و [RFC 7638](https://www.rfc-editor.org/rfc/rfc7638.html)

۳. payload شامل `htm:"POST"`، `htu` برابر URL عمومی HTTPS دقیق مسیر در جدول، `iat` عدد صحیح ثانیهٔ یونیکس و `jti` یک UUID تصادفی جدید برای **هر تلاش** است. حروف مسیر مطابق جدول، بدون query و fragment باشند. سرور تا ۶۰ ثانیه در گذشته و ۱۵ ثانیه در آینده را قبول می‌کند. هر `jti` بین همهٔ نمونه‌های سرور یک‌بار مصرف است. ساعت دستگاه و سرورها باید تنظیم باشند.

۴. دو claim اختصاصی پاستیل درخواست را به امضا متصل می‌کنند. تابع `H(s)` یعنی SHA-256 روی UTF-8 رشته و سپس base64url بدون padding. در ورود، `rqh = H(mobile)` با همان رشتهٔ JSON، پیش از تبدیل ارقام. در تمدید و خروج، `rqh = H(H(token) + LF + H(refreshToken) + LF + flag + LF + device)`. هر `LF` یک بایت 0x0A، `flag` برای isAdmin مقدار متنی `1` یا `0` و `device` برای deviceId حذف‌شده یا null مقدار متنی `-` و برای رشته مقدار `H(deviceId)` است. ترتیب فیلدها و فاصله‌های JSON اهمیتی ندارند. در تمدید، claim رشته‌ای `op` برابر UUID هدر Idempotency-Key در قالب استاندارد خط‌تیره‌دار و با حروف کوچک است. در ورود و خروج `op` را حذف کنید.

۵. با ES256 روی بایت‌های ASCII رشتهٔ `encodedHeader.encodedPayload` امضا کنید. خروجی JWS به ۶۴ بایت `R || S` نیاز دارد. اگر API بومی امضای DER می‌دهد، از تبدیل DER به JOSE در کتابخانهٔ JOSE استفاده کنید.

### نمونهٔ مرجع امضا

این نمونهٔ Node.js با API داخلی crypto، همان wire format موردنیاز تیم موبایل را تولید می‌کند. در اپ، عملیات sign باید با کلید پایدار همان نصب انجام شود.

```js
import { createHash, createPublicKey, generateKeyPairSync, randomUUID, sign } from 'node:crypto';

const origin = 'https://api.pastil.pet'; // در staging با origin همان محیط جایگزین شود
const encode = value => Buffer.from(JSON.stringify(value), 'utf8').toString('base64url');
const H = value => createHash('sha256').update(value, 'utf8').digest('base64url');

function sessionHeaders(privateKey, action, body, operation) {
  const { kty, crv, x, y } = createPublicKey(privateKey).export({ format: 'jwk' });
  const header = encode({ typ: 'dpop+jwt', alg: 'ES256', jwk: { kty, crv, x, y } });
  const rqh = action === 'signin' ? H(body.mobile) : H([
    H(body.token?.trim() ? body.token : ''), H(body.refreshToken), body.isAdmin ? '1' : '0',
    body.deviceId == null ? '-' : H(body.deviceId)
  ].join('\n'));
  const claims = {
    htm: 'POST', htu: origin + '/api/Account/' + action,
    iat: Math.floor(Date.now() / 1000), jti: randomUUID(), rqh
  };
  if (action === 'refreshtoken') claims.op = operation.toLowerCase();
  const signed = header + '.' + encode(claims);
  const signature = sign('sha256', Buffer.from(signed, 'ascii'),
    { key: privateKey, dsaEncoding: 'ieee-p1363' }).toString('base64url');
  return {
    'Content-Type': 'application/json',
    DPoP: signed + '.' + signature,
    ...(action === 'refreshtoken' ? { 'Idempotency-Key': claims.op } : {})
  };
}

// کلید موقتی فقط برای این مثال. در اپ با هر تلاش کلید تولید نکنید.
const { privateKey } = generateKeyPairSync('ec', { namedCurve: 'prime256v1' });
const login = { mobile: '09120000000', code: '1234', rememberMe: true };
const loginHeaders = sessionHeaders(privateKey, 'signin', login);
const pair = { token: 'access-old-demo', refreshToken: 'p1.refresh-old-demo' };
const operation = randomUUID(); // قبل از ارسال همراه جفت فعلی در مخزن امن ثبت شود
const firstHeaders = sessionHeaders(privateKey, 'refreshtoken', pair, operation);
const retryHeaders = sessionHeaders(privateKey, 'refreshtoken', pair, operation);
const logoutHeaders = sessionHeaders(privateKey, 'signout', pair);
```

## ذخیرهٔ نشست در اپ و نمونهٔ پاسخ‌ها

- اگر اعلام قابلیت مثبت بود، بعد از ورود، وجود `data.refreshProtocol:"dpop-v1"` را هم بررسی کنید. اگر پاسخ اعلام قابلیت 404 یا `refreshRecovery:false` بود، ورود قدیمی قابل‌استفاده است. خطای شبکه یا ۵xx هنگام تمدید یک نشست متصل به کلید، مجوز تنزل به مسیر قدیمی نیست.
- پیش از ارسال اولین درخواست، جفت فعلی و UUID عملیات معلق را **اتمی** در مخزن امن نصب ذخیره کنید. تمام درخواست‌های هم‌زمان همان نشست باید منتظر یک عملیات مشترک بمانند. پس از timeout، بسته‌شدن اپ یا ۵xx همان ورودی و همان UUID با امضای تازه ارسال شود.
- پس از HTTP 200، وجود هر دو توکن و هر دو انقضا را بررسی کنید. با مقایسهٔ نسل نشست و UUID، هر دو توکن و زمان‌ها را با هم جایگزین و عملیات معلق را در همان نوشتن پاک کنید. پاسخ دیررس پس از خروج یا ورود جدید نباید نشست را بازسازی کند. اگر access token بازیابی‌شده منقضی است، **ابتدا همان جفت را ذخیره کنید** و سپس با UUID تازه و همان جفت تمدید کنید.
- برای خروج، درخواست امضاشده را با جفت در دسترس ارسال کنید. موفقیت محلی در پاک‌کردن گوشی به‌تنهایی لغو سمت سرور را تأیید نمی‌کند. کلاینت باید پاسخ دیررس تمدید را نادیده بگیرد.

نمونهٔ موفق اولین تمدید در ساعت 08:00 UTC با توکن‌های ساختگی و مدت‌های نمونه

```json
{"isSuccess":true,"code":0,"messages":[],"data":{"id":0,"provider":null,"deviceName":null,"userId":42,"firstName":"کاربر","lastName":"نمونه","refreshProtocol":"dpop-v1","token":"access-new-demo","refreshToken":"p1.refresh-new-demo","tokenExp":"2026-12-02T09:00:00Z","refreshTokenExp":"2027-01-01T08:00:00Z"}}
```

نمونهٔ بازیابی همان عملیات در ساعت 07:00 UTC روز بعد، ۲۳ ساعت پس از چرخش

```json
{"isSuccess":true,"code":0,"messages":[],"data":{"id":0,"provider":null,"deviceName":null,"userId":42,"firstName":"کاربر","lastName":"نمونه","refreshProtocol":"dpop-v1","token":"access-new-demo","refreshToken":"p1.refresh-new-demo","tokenExp":"2026-12-02T09:00:00Z","refreshTokenExp":"2027-01-01T08:00:00Z"}}
```

نمونهٔ خطای تعارض HTTP 409؛ متن پیام به زبان فعال بستگی دارد

```json
{"isSuccess":false,"code":0,"errorCode":"idempotency_conflict","messages":[{"item1":"اطلاعات ورودی نامعتبر است","item2":""}]}
```

## HTTP و errorCode

| HTTP | errorCode | معنی و اقدام اپ |
|---|---|---|
| 200 | ندارد | چرخش یا بازیابی موفق؛ همان قرارداد جفت توکن. در ورود جدید، نشانگر پروتکل را هم بخوانید. |
| 400 | `invalid_request` | JSON یا جفت ناقص، اندازهٔ فیلد خارج از حد، یا شناسهٔ عملیات ناقص/نامعتبر. ورودی را اصلاح کنید. |
| 401 | `session_expired` | اعتبار refresh نشست پایان یافته؛ ورود مجدد. |
| 401 | `session_revoked` | نشست لغو یا طبق سیاست سرقت نشست‌های قدیمی باطل شده؛ ورود مجدد. |
| 401 | `account_unavailable` | حساب قفل یا حذف شده؛ درخواست خودکار تمدید را متوقف کنید. |
| 401 | `invalid_token` | جفت ناشناخته یا ناسازگار، access token نامعتبر یا هویت داخلی خالی در CurrentUser. برای خطای دسترسی ابتدا یک تمدید هماهنگ‌شده انجام دهید. |
| 401 | `access_token_expired` | access token منقضی یا از اعتبار افتاده است؛ ابتدا تمدید کنید. این کد از مسیر بررسی دسترسی می‌آید. |
| 401 | `invalid_device_proof` | امضا غایب، تکراری، قدیمی، از کلید دیگر یا برای ورودی/مسیر دیگری است. ساعت و کلید را بررسی کنید؛ تلاش بعدی با proof تازه. کلید گم‌شده به ورود مجدد نیاز دارد. |
| 401 | `invalid_credentials` | اعتبارنامهٔ ورود امضاشده پذیرفته نشد؛ فرم ورود را نمایش دهید. |
| 403 | `panel_access_denied` | مجوز پنل یا این اقدام وجود ندارد. توکن‌ها را حفظ کنید. |
| 409 | `idempotency_conflict` | این UUID قبلاً برای ورودی متفاوتِ همین کلید نصب ثبت شده. عملیات ذخیره‌شده را بازخوانی کنید. |
| 409 | `operation_superseded` | این جفت قبلاً با عملیات دیگری چرخیده یا جانشین آن مصرف شده. جفت جدیدتر ذخیره‌شده را بخوانید؛ در صورت نبود آن ورود مجدد لازم است. |
| 410 | `recovery_expired` | مهلت ۲۴ ساعته تمام شده. اگر جفت تازه در گوشی نیست، ورود مجدد لازم است. |
| 415 | `invalid_request` | نوع محتوای بدنه پشتیبانی نمی‌شود؛ از `application/json` استفاده کنید. |
| 429 | `rate_limited` | مخزن نشست و شناسهٔ معلق را حفظ کنید؛ طبق `Retry-After` در صورت وجود یا با تأخیر افزایشی تلاش کنید. |
| 503 | `temporarily_unavailable` | خطای موقت سرور، SQL، قفل، تنظیم یا رمزگشایی. نشست باقی بماند و همان عملیات با proof تازه تکرار شود. |

برای ۵xx تولیدشده توسط پراکسی، timeout و قطع ارتباط هم نشست را حفظ کنید؛ ممکن است اصلاً JSON نرسد. در قرارداد قدیمی ورود، برخی خطاهای اعتبارنامه همچنان در HTTP 200 با `isSuccess:false` می‌آیند. مسیرهای قدیمی ارسال و بررسی پیامک قرارداد قبلی خود را دارند.

## سازگاری، تنظیم و انتشار

1. نشست موجود بدون کلید و ورود بدون هدر DPoP، legacy است. تمدید آن با JSON قدیمی یا فقط با `refreshToken` و بدون دو هدر جدید کار می‌کند. برای تکرار refresh عادی، بک‌اند تا ۶۰ ثانیه همان جفت را در صورت جاری بودن جانشین برمی‌گرداند. خروج نشست عادی `POST /api/Account/signout` با `Authorization: Bearer ...` و بدنهٔ خالی، یا با JSON شامل `refreshToken` معتبر است. نشست‌های حاصل از signup یا تغییر/بازیابی رمز هم تا ورود امضاشده legacy هستند. جفت قدیمی امکان ثبت کلید از طریق refresh ندارد. برای ارتقا در **ورود احرازشدهٔ بعدی** کلید ثبت کنید.
2. مبدأ عمومی، کلیدهای رمزگذاری و SQL باید برای همهٔ replicaها مشترک باشند. در `pastil_db`، migration به نام `20261202120000_InstallationBoundRefresh` ثبت شده است. در محیط‌های دیگر همین migration باید پیش از انتشار اعمال شود. نسخهٔ جدید API و سایر سرویس‌هایی که UserTokens را می‌نویسند منتشر شود. ثبت نصب را تا تکمیل انتشار API خاموش نگه دارید.
3. تنظیمات ASP.NET Core برای نمونهٔ مقصد، `RefreshRecovery__PublicOrigin=https://api.pastil.pet`، `RefreshRecovery__ActiveKeyId=k1` و `RefreshRecovery__Keys__k1` حاوی Base64 استاندارد **۳۲ بایت تصادفی** در مخزن اسرار هستند. کلید مستقل از کلید JWT است. پس از بررسی staging، `RefreshRecovery__EnableEnrollment=true` روی همهٔ replicaها ورود جدید را فعال می‌کند. پیش‌فرض این گزینه false است. هنگام تعویض کلید، ابتدا کلید خواندن جدید را همه‌جا اضافه کنید و سپس شناسهٔ فعال را عوض کنید. کلید قدیمی برای تمام پاسخ‌های هنوز قابل‌بازیابی نگه داشته شود.
4. تراکنش SQL، قفل عملیات و حساب، و ایندکس یکتای (اثر انگشت نصب، UUID) از صدور مجدد جلوگیری می‌کنند. فقط نتیجهٔ رمزگذاری‌شده با AES-256-GCM و nonce تصادفی در ردیف ورودی ثبت می‌شود. در لحظهٔ پایان پنجره خواندن متوقف می‌شود. Hangfire هر دقیقه ciphertext منقضی را پاک می‌کند؛ خاموشی worker حذف فیزیکی را عقب می‌اندازد. با مصرف جانشین یا خروج، ciphertext مربوط نیز پاک می‌شود. شناسه و چکیدهٔ عملیات برای تشخیص تعارض، تا پاک‌سازی ردیف قدیمی می‌مانند.
5. با خاموش‌کردن ثبت نصب، تمدید و خروج نشست‌های متصل قبلی همچنان به سرور سازگار، origin و کلیدهای قبلی نیاز دارند. نسخهٔ قدیمی سرور نمی‌تواند refresh این نشست‌ها را پردازش کند. تأیید ساعت سرورها، کلیدهای مشترک، اجرای worker و پاسخ اعلام قابلیت روی مقصد پس از انتشار API باقی است.

## بررسی کد و پذیرش روی محیط واقعی

همهٔ ردیف‌های زیر از روی کد دنبال شده‌اند. ستون آخر کار اجرایی باقی‌مانده پیش از انتشار است؛ هیچ‌یک نتیجهٔ اجرای staging یا production محسوب نمی‌شود.

| سناریو | نتیجهٔ بررسی کد | بررسی محیط واقعی |
|---|---|---|
| قطع پاسخ پس از commit | ثبت چرخش و envelope در یک تراکنش است. تکرار معتبر به خواندن همان نتیجه می‌رسد. | روی حساب آزمایشی پاسخ اولین موفقیت را در پراکسی قطع کنید. تکرار به replica دیگر برسد؛ هر دو توکن و زمان‌ها را مقایسه کنید و فقط یک جانشین در SQL ببینید. |
| راه‌اندازی روز بعد | قبل از ۲۴ ساعت همان جفت، حتی با access منقضی، برمی‌گردد؛ از ۲۴ ساعت به بعد بازیابی رد می‌شود. | اپ را واقعاً ببندید. در دو سوی مرز زمانی، ذخیرهٔ عملیات و کلید سیستم‌عامل، تمدید پس از بازیابی و اجرای purge را بررسی کنید. |
| هم‌زمانی | دو proof تازه با UUID و ورودی یکسان یک نتیجه دارند؛ یک proof مشترک فقط یک بار پذیرفته می‌شود. | دو replica، چند درخواست موازی، تعارض ورودی، UUID دیگر برای همان ورودی و کلید نصب دیگر را امتحان کنید. نشست مستقل حساب باید قابل‌استفاده بماند. |
| مصرف جانشین یا خروج | وضعیت جانشین و خانوادهٔ نشست زیر قفل بررسی می‌شود. logout امضاشده با جفت قبلی هم خانواده را می‌بندد. | جانشین را مصرف و سپس عملیات اول را تکرار کنید؛ 409. در آزمونی جدا، خروج را با refresh هم‌زمان کنید؛ بعد از موفقیت خروج، بازیابی و دسترسی با جانشین باید رد شوند. |
| قطع سرویس و راه‌اندازی مجدد | شکست پیش از commit تراکنش را برمی‌گرداند. خطای خواندن کلید یا SQL به 503 می‌رسد. | وسط چرخش پردازه را متوقف کنید، سپس retry روی نمونهٔ دیگر. کلید موقتاً در staging در دسترس نباشد؛ اپ باید عملیات ذخیره‌شده را حفظ کند. |
| حساب و مجوز | حساب قفل/حذف‌شده در صدور و بازیابی کنترل می‌شود؛ هویت خالی در CurrentUser برابر 401 و نبود مجوز پنل برابر 403 است. | با حساب آزمایشی، بعد از چرخش حساب را قفل کنید. با عضو فاقد مجوز پنل نیز CurrentUser و مسیر محدودشده را جدا بخوانید. |
| اپ قدیمی و ارتقا | تمدید قدیمی هر دو توکن را می‌پذیرد و پاسخ تمدید را در مهلت ۶۰ ثانیه بازیابی می‌کند. بازیابی یک‌روزه به ورود امضاشده نیاز دارد. | نسخهٔ منتشرشدهٔ قدیمی را با نشست قبل از migration و سپس ورود جدید اجرا کنید. ورود پیامکی، تمدید عادی، CurrentUser و خروج را بررسی کنید؛ سپس اپ جدید را ارتقا دهید. |
