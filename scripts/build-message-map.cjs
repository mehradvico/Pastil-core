// Build a reviewable HTML catalog and data-only SQL patch. No database/network access.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.resolve(__dirname, '..');
const source = process.argv[2];
if (!source) throw new Error('Usage: node scripts/build-message-map.cjs <source.html>');
let html = fs.readFileSync(source, 'utf8');
const begin = html.indexOf('const D = [');
const end = html.indexOf('// ---------- lifecycle tables', begin);
if (begin < 0 || end < 0) throw new Error('Unrecognized message-map format');
const D = vm.runInNewContext(html.slice(begin, end) + '\nJSON.parse(JSON.stringify(D))', Object.create(null), {timeout: 1000});
const enumText = fs.readFileSync(path.join(root,'Application/Common/Enumerable/Message/MessageTypeEnum.cs'),'utf8');
const current = [...enumText.replace(/\/\/[^\n]*/g,'').matchAll(/^\s*(\w+)\s*(?:=\s*\d+)?\s*,?\s*$/gm)].map(x=>x[1]).filter(x=>!['namespace','public'].includes(x));
const pushEnum = fs.readFileSync(path.join(root,'Application/Common/Enumerable/Code/PushTypeEnum.cs'),'utf8');
const ids = new Map([...pushEnum.matchAll(/(Push\w+)\s*=\s*(\d+)/g)].map(x=>[x[1],Number(x[2])]));
const sms = {
 'ONB-1':['UserSignUp','%token عزیز، به پاستیل خوش اومدی! پروفایل پتت رو کامل کن و هدیه‌ات رو در باشگاه ببین: https://app.pastil.pet/pet/add',['نام کاربر']],
 'ONB-2':['UserPetRegistrationReminder','%token عزیز، با ثبت پروفایل پتت هدیه پاستیل را ببین: https://app.pastil.pet/pet/add',['نام کاربر']],
 'ONB-3':['UserPetProfileIncomplete','%token، پروفایل %token2 هنوز کامل نیست. تکمیل پروفایل: https://app.pastil.pet/pet',['نام کاربر','نام پت']],
 'ONB-4':['UserPetGiftActivationReminder','%token، هدیه پروفایل پتت آماده فعال‌سازی است: https://app.pastil.pet/club',['نام کاربر']],
 'ONB-5':['UserFirstPurchaseReminder','%token، %token2 تومان اعتبار پاستیل داری. شرایط مصرف در باشگاه: https://app.pastil.pet/club',['نام کاربر','مانده اعتبار قابل مصرف']],
 'ONB-6':['UserGiftCreditExpiry','%token، %token2 تومان اعتبار هدیه تا %token3 اعتبار دارد: https://app.pastil.pet/club',['نام کاربر','مانده اعتبار','تاریخ انقضا']],
 'ONB-7':['UserIncompleteSignUp','ثبت‌نامت در پاستیل نیمه‌کاره مانده. ادامه ثبت‌نام: https://app.pastil.pet',['بدون توکن؛ تأیید کانال تبلیغاتی لازم است']],
 'STO-1':['UserAbandonedCart','%token، %token2 هنوز در سبد خریدته. تکمیل خرید: https://app.pastil.pet/store/basket',['نام کاربر','نام کوتاه محصول']],
 'STO-4':['UserReplenishmentReminder','%token، وقت خرید دوباره برای پتت رسیده؟ فروشگاه پاستیل: https://app.pastil.pet/store',['نام کاربر']],
 'RES-2':['UserIncompleteReserve','%token، رزروت کامل نشده. نوبت‌های موجود را ببین: https://app.pastil.pet/reserve',['نام کاربر']],
 'RES-3':['UnpaidReserveReminder','%token عزیز، نوبتت در پاستیل هنوز پرداخت نشده و قطعی نیست. پرداخت: https://app.pastil.pet/reserve',['نام کاربر']],
 'RES-4':['UserReserveDayBefore','یادآوری پاستیل: نوبت %token فردا ساعت %token2 در %token3. جزئیات: https://app.pastil.pet/reserve',['نام پت','ساعت نوبت','نام مرکز']],
 'RES-7':['UserGroomerReturnReminder','%token، وقت آرایش بعدی پتت رسیده؟ رزرو: https://app.pastil.pet/groomer',['نام کاربر']],
 'RES-9':['UserBoardingHolidayReminder','برای سفر بعدی، اقامت پتت را از قبل رزرو کن: https://app.pastil.pet/pansion',['بدون توکن؛ متن پیشنهادی تبلیغاتی']],
 'PAY-1':['PaymentFailedReminder','%token عزیز، پرداختت در پاستیل کامل نشد. برای تکمیل دوباره وارد شو: https://app.pastil.pet',['نام کاربر']],
 'PAY-2':['UserWalletBalanceReminder','%token، موجودی کیف پول پاستیل تو %token2 تومان است: https://app.pastil.pet/wallet',['نام کاربر','موجودی واقعی کیف پول']],
 'CLB-1':['UserClubRulesChanged','%token، قوانین باشگاه پاستیل از %token2 تغییر می‌کند. جزئیات: https://app.pastil.pet/club',['نام کاربر','تاریخ اجرای مصوب']],
 'CLB-5':['UserClubPointsExpiry','%token، %token2 امتیاز پاستیل تا %token3 اعتبار دارد: https://app.pastil.pet/club',['نام کاربر','امتیاز در حال انقضا','تاریخ انقضا']],
 'CLB-18':['UserClubCampaignEnding','%token، فرصت استفاده از پیشنهاد باشگاه تا %token2 است: https://app.pastil.pet/club',['نام کاربر','تاریخ پایان کمپین']],
 'WIN-2':['UserWinBack30Days','%token، خبرهای پاستیل و وضعیت باشگاهت را ببین: https://app.pastil.pet',['نام کاربر']],
 'WIN-3':['UserRepurchase60Days','%token، برای خرید بعدی پتت به پاستیل سر بزن: https://app.pastil.pet/store',['نام کاربر']],
 'WIN-4':['UserWinBack90Days','%token، هر وقت خواستی منتظر دیدارت در پاستیل هستیم: https://app.pastil.pet',['نام کاربر']],
 'AFT-13':['UserSchoolEnrollment','ثبت‌نام %token در دوره %token2 قطعی شد. جزئیات جلسه‌ها: https://app.pastil.pet/school',['نام پت','نام دوره']],
 'PRV-1':['ProviderReserveDecisionReminder','%token: رزرو %token2 تا %token3 منتظر تصمیم شماست: https://app.pastil.pet',['نام مرکز','شناسه رزرو','مهلت واقعی پاسخ']],
 'PRV-2':['StoreOrderPreparationReminder','%token: سفارش %token2 هنوز آماده نشده. وضعیت را ثبت کنید: https://app.pastil.pet',['نام فروشگاه','شماره سفارش']],
 'PRV-4':['ProviderReserveCompletionReminder','%token: وضعیت نهایی نوبت %token2 را ثبت کنید: https://app.pastil.pet',['نام مرکز','شناسه رزرو']],
 'PRV-5':['ProviderUnansweredMessageReminder','%token: یک مشتری در گفتگوی رزرو منتظر پاسخ شماست: https://app.pastil.pet',['نام مرکز']],
 'PRV-7':['ProviderSettlementPaid','%token: تسویه %token2 تومان برای دوره %token3 واریز شد. جزئیات: https://app.pastil.pet',['نام مرکز','مبلغ پرداخت‌شده','بازه تسویه']],
 'PRV-9':['ProviderProfileIncompleteReminder','%token: صفحه شما هنوز آماده دریافت سفارش یا رزرو نیست. تکمیل اطلاعات: https://app.pastil.pet',['نام مرکز یا فروشگاه']]
};
const existingPush = {
 'ONB-1': ['PushSignUpUser'], 'ONB-4':['PushClubPetProfileGift'],
 'STO-1':['PushAbandonedCart','PushAbandonedCartSecond'], 'STO-3':['PushProductStockAvailable'],
 'RES-3':['PushUnpaidReserve'], 'RES-10':['PushSchoolWaitlistSeatOpen'], 'PAY-1':['PushPaymentFailed'],
 'PAY-3':['PushCompanionDebtReminder','PushCompanionDebtCollected'],
 'CLB-15':['PushPetBirthdayUpcoming','PushPetBirthday'], 'CLB-16':['PushMemoryReminder'],
 'CAR-1':['PushReminderOneWeekBefore','PushReminderOneDayBefore','PushReminderOneDayAfter'], 'CAR-2':['PushReminderToday'],
 'AFT-6':['PushOrderAskReceived'], 'AFT-8':['PushProccessOrderUser']
};
// Existing tokens stay unchanged. Benefits are never asserted before the earning event exists.
const safeExisting = {
 PushSignUpUser:['به پاستیل خوش اومدی!','{0} عزیز، پروفایل پتت رو کامل کن و هدیه‌ات رو در باشگاه ببین.','/pet/add',['نام کاربر']],
 PushClubPetProfileGift:['هدیه‌ات آماده است','هدیه تکمیل پروفایل پتت در باشگاه آماده فعال‌سازی است. مبلغ و مهلت استفاده رو ببین.','/club',['شناسه پیشنهاد (در متن مصرف نمی‌شود)']],
 PushAbandonedCart:['سبدت منتظرته','خریدت رو کامل کن؛ مبلغ نهایی و اعتبار قابل استفاده رو در صفحه پرداخت ببین.','/store/basket',[]],
 PushAbandonedCartSecond:['خریدت رو ادامه می‌دی؟','هنوز کالا توی سبدته. سبدت رو بررسی کن و سفارش رو تکمیل کن.','/store/basket',[]],
 PushPaymentFailed:['پرداختت کامل نشد','وضعیت پرداخت رو بررسی کن و اگر هنوز پرداخت نشده، دوباره امتحان کن.','{0}',['مسیر معتبر ادامه پرداخت']],
 PushUnpaidReserve:['نوبتت هنوز قطعی نشده','رزرو «{0}» هنوز پرداخت نشده. جزئیات و امکان پرداخت رو بررسی کن.','{1}',['نام مرکز یا خدمت','مسیر رزرو','کلید رزرو']],
 PushPetBirthday:['تولد پتت مبارک!','تولد {0} مبارک! یک روز پر از بازی و حال خوب براش آرزو می‌کنیم.','/pet',['نام پت']],
 PushPetBirthdayUpcoming:['تولد پتت نزدیکه','تولد {0} نزدیکه؛ برای یک روز خوشحال‌کننده آماده‌ای؟','/pet',['نام پت']],
 PushMemoryReminder:['خاطره امروز رو بنویس','امروز پتت چه کار کرد؟ یک خاطره تازه ثبت کن.','/pet',[]]
};
// New templates deliberately use caller-provided values and a validated local target URL.
// These templates are staged inactive until their event and cancellation rules are implemented.
const textOverrides = {
 'RES-1':['نوبت‌های موجود مرکز رو ببین؛ زمان‌های آزاد ممکنه تغییر کرده باشن.'],
 'RES-2':['رزروت در {مرکز} نیمه‌کاره مونده. زمان‌های موجود رو برای ادامه بررسی کن.'],
 'RES-5':['رزرو تازه می‌خوای؟ مراکز و نوبت‌های موجود رو بررسی کن.'],
 'STO-5':['تجربه خرید {محصول} چطور بود؟ نظرت رو ثبت کن.'],
 'RES-6':['تجربه {پت} در {مرکز} چطور بود؟ نظرت رو ثبت کن.'],
 'CLB-2':['{امتیاز کسب‌شده} امتیاز قابل استفاده شد. موجودی باشگاهت: {موجودی امتیاز} امتیاز.'],
 'CLB-3':['به جایزه {عنوان جایزه} رسیدی. شرایط دریافتش رو در باشگاه ببین.'],
 'CLB-5':['{امتیاز در حال انقضا} امتیازت تا {تاریخ انقضا} اعتبار داره. باشگاهت رو ببین.'],
 'CLB-6':['فرصت استفاده از {عنوان اعتبار یا ووچر} تا {تاریخ انقضا} است.'],
 'CLB-8':['سطح باشگاهت به {سطح جدید} رسید. مزایای تازه‌ات رو ببین.'],
 'CLB-10':['{نام کوچک دوست} با کد تو عضو پاستیل شد. شرایط پاداش دعوت رو در باشگاه ببین.'],
 'CLB-12':['از پاستیل راضی بودی؟ کد {کد معرف} رو برای دوستت بفرست و شرایط دعوت رو ببین.'],
 'CLB-13':['تاریخ واکسن‌های {پت} رو ثبت کن تا یادآورها رو از دست ندی.'],
 'CLB-14':['پت دیگه‌ای هم داری؟ پروفایلش رو در پاستیل ثبت کن.'],
 'CLB-17':['تا سطح بعد باشگاهت یک قدم مونده. شرایط ارتقا رو ببین.'],
 'AFT-1':['خدمت {پت} در {مرکز} انجام شد. مبلغ نهایی: {مبلغ نهایی} تومان. جزئیات پرداخت و باشگاهت رو ببین.','{مبلغ کسرشده} تومان باقی‌مانده خدمت از کیف پولت کم شد.'],
 'AFT-7':['گزارش نرسیدن سفارش {کد سفارش} ثبت شد. نتیجه پیگیری رو در جزئیات سفارش ببین.','مشکل سفارش {کد سفارش} بررسی شد: {نتیجه}.'],
 'AFT-10':['ورود {پت} به {پانسیون} ثبت شد.','گزارش تازه اقامت {پت} در {پانسیون} آماده مشاهده است.'],
 'AFT-11':['مشاوره {پت} با {مشاور} چطور بود؟ نظرت رو ثبت کن.'],
 'PRV-10':['برای هفته بعد زمان قابل رزروی ثبت نشده. برنامه زمانی رو بررسی کنید.'],
 'CRS-3':['نسخه {پت} ثبت شده. دارو و غذای توصیه‌شده رو در نسخه بررسی کن.']
};
let nextId = Math.max(...ids.values()) + 1;
const pushes = [];
for(const [label,x] of Object.entries(safeExisting)) pushes.push({label,id:ids.get(label),title:x[0],body:x[1],url:x[2],tokens:x[3],existing:true});
for(const d of D){
 d.sms = sms[d.id] ? {label:sms[d.id][0],body:sms[d.id][1],tokens:sms[d.id][2],existing:current.includes(sms[d.id][0])} : null;
 const bodies = textOverrides[d.id] || d.m.filter(x=>x[0]==='push').map(x=>x[1]);
 d.pushLabels = existingPush[d.id] || [];
 if(d.steps.some(s=>s[1]==='push') && !d.pushLabels.length && d.id!=='STO-7'){
  // A few source entries name a push step but omit its copy.
  if(!bodies.length) bodies.push(d.id==='WIN-3'?'برای خرید بعدی پتت به فروشگاه پاستیل سر بزن.':d.t+'؛ جزئیات رو در پاستیل ببین.');
  bodies.forEach((body,i)=>{
   const tokens=[];
   const formatted=body.replace(/\{([^}]+)\}/g,(_,key)=>{if(!tokens.includes(key)) tokens.push(key); return '{'+tokens.indexOf(key)+'}';});
   if(tokens.length>4) throw new Error('Too many body tokens: '+d.id);
   const label='PushAutomation'+d.id.replace('-','')+(i?'Variant'+(i+1):'');
   d.pushLabels.push(label);
   pushes.push({label,id:nextId++,title:d.t,body:formatted,url:'{4}',tokens:[...tokens,...Array(4-tokens.length).fill('رزرو نشده'),'مسیر داخلی معتبر مقصد'],existing:false,journey:d.id});
  });
 }
 d.pushDetails=d.pushLabels.map(label=>pushes.find(p=>p.label===label)).filter(Boolean);
}
const untouchedSms = {'STO-7':['UserRegisterOrder','ProductOrderShippedMiare','ProductOrderShippedPost','TrackingCode','ProductOrderCancelledByAdminUser','ProductOrderCancelledByStoreUser'], 'CAR-1':['UserReminderOneWeekAgo','UserReminderTomorrow','UserReminderOneDayAgo','UserReminderToday']};
const runtimePath = path.join(__dirname,'message-map-runtime.json');
const runtime = fs.existsSync(runtimePath) ? JSON.parse(fs.readFileSync(runtimePath,'utf8')) : {implemented:[],marketing:[],overrides:{},extras:[]};
for(const extra of runtime.extras) {
 if(pushes.some(p=>p.id===extra.id || p.label===extra.label)) throw new Error('Runtime template collision: '+extra.label);
 pushes.push({...extra,url:'{4}',existing:false});
 const d=D.find(d=>d.id===extra.journey);
 if(d) {d.pushLabels.push(extra.label); d.pushDetails.push(pushes[pushes.length-1]);}
}
for(const p of pushes) {
 if(runtime.overrides[p.label]) Object.assign(p,runtime.overrides[p.label]);
 p.implemented=!!p.existing || runtime.implemented.includes(p.label);
 p.marketing=runtime.marketing.includes(p.label);
 p.coveredBy=runtime.coveredBy?.[p.label]||null;
 if(!p.existing) p.tokens=[...p.tokens.slice(0,4),...Array(Math.max(0,4-p.tokens.length)).fill('رزرو نشده'),'مسیر داخلی معتبر مقصد و کلید رویداد'];
}
for(const d of D) {
 d.otherSms=untouchedSms[d.id]||[];
 if(runtime.deferred?.[d.id]) d.dev='باقی‌مانده این نسخه: '+runtime.deferred[d.id]+' | یادداشت سند اولیه: '+(d.dev||'');
 if(runtime.completedSix?.[d.id]) d.dev='تکمیل‌شده در این نسخه: '+runtime.completedSix[d.id]+' | یادداشت سند اولیه: '+(d.dev||'');
 // The visible copy is the reviewed copy; keep original implementation notes separately.
 if(d.sms) d.m=d.m.filter(m=>m[0]!=='sms').concat([['sms',d.sms.body]]);
 if(d.pushDetails.length) d.m=d.m.filter(m=>m[0]!=='push').concat(d.pushDetails.map(p=>['push',p.body]));
}
const q=s=>"N'"+s.replaceAll("'","''")+"'";
let sql=`-- Generated by build-message-map.cjs. DATA ONLY: no schema changes, no sends.\n-- Implemented templates active; planned templates stay inactive. Deploy MessageAutomationJob with this patch.\nSET NOCOUNT ON;\nSET XACT_ABORT ON;\nBEGIN TRY\nBEGIN TRANSACTION;\n`;
for(const p of pushes){
 if(p.existing){
  // Preserve routes, tags, icons and settings for existing templates.
  sql+=`UPDATE p SET Title=${q(p.title)}, Body=${q(p.body)} FROM PushPatterns p JOIN PushTypes t ON t.Id=p.PushTypeId WHERE t.Label=${q(p.label)};\n`;
 }else{
  sql+=`IF EXISTS(SELECT 1 FROM PushTypes WHERE Id=${p.id} AND Label<>${q(p.label)}) OR EXISTS(SELECT 1 FROM PushTypes WHERE Label=${q(p.label)} AND Id<>${p.id}) THROW 51000, 'Push type collision: ${p.label}', 1;\n`;
  sql+=`IF NOT EXISTS(SELECT 1 FROM PushTypes WHERE Id=${p.id}) BEGIN SET IDENTITY_INSERT PushTypes ON; INSERT INTO PushTypes(Id,Name,Label) VALUES(${p.id},${q(p.title)},${q(p.label)}); SET IDENTITY_INSERT PushTypes OFF; END;\n`;
  const tag=(p.marketing?'automation-marketing-':'automation-')+p.journey.toLowerCase()+'-'+p.id;
  sql+=`IF NOT EXISTS(SELECT 1 FROM PushPatterns WHERE PushTypeId=${p.id}) INSERT INTO PushPatterns(PushTypeId,Title,Body,Url,Icon,Tag,IsActive) VALUES(${p.id},${q(p.title)},${q(p.body)},N'{4}',NULL,${q(tag)},${p.implemented?1:0});\n`;
  if(p.implemented) sql+=`UPDATE PushPatterns SET Title=${q(p.title)}, Body=${q(p.body)}, Url=N'{4}', Tag=${q(tag)}, IsActive=1 WHERE PushTypeId=${p.id};\nINSERT INTO PushSettings(PushPatternId,IsEnabled) SELECT p.Id,1 FROM PushPatterns p WHERE p.PushTypeId=${p.id} AND NOT EXISTS(SELECT 1 FROM PushSettings s WHERE s.PushPatternId=p.Id);\n`;
 }
}
sql+='COMMIT;\nEND TRY\nBEGIN CATCH\nIF @@TRANCOUNT > 0 ROLLBACK;\nTHROW;\nEND CATCH;\n';
fs.writeFileSync(path.join(__dirname,'MessageMapPushTemplates.sql'),sql);
const manifest={generatedFrom:path.basename(source),sms:Object.values(sms).map(([label,body,tokens])=>({label,body,tokens,existing:current.includes(label)})),pushes};
fs.writeFileSync(path.join(root,'Docs/MESSAGE_MAP_TEMPLATES.json'),JSON.stringify(manifest,null,2));
const esc=s=>String(s).replace(/[&<>\"]/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;'}[c]));
const row=d=>`<tr><td><a href="#${d.id}">${d.id}</a><br>${esc(d.t)}</td><td><code>${esc(d.sms.label)}</code><br>${d.sms.existing?'موجود در قرارداد کد؛ متن پیشنهادی اصلاحی':'جدید پیشنهادی؛ هنوز متصل به ارسال نیست'}</td><td>${esc(d.sms.body)}</td><td>${d.sms.tokens.map((t,i)=>`<code>${['token','token2','token3','token10','token20'][i]}</code>: ${esc(t)}`).join('<br>')}</td></tr>`;
const appendix=`<section id="kavenegar"><h2>کاوه‌نگار: labelهای فعلی و جدید</h2><div class="box"><p>نسخه ویرایش‌شده بر اساس کد محلی؛ ۲۷ آبان ۱۴۰۵. «موجود» یعنی نام در قرارداد بک‌اند هست؛ فعال بودن روی سرور و متن ثبت‌شده در پنل کاوه‌نگار بررسی نشده است. نام الگوی lookup با حذف زیرخط از Label ساخته می‌شود. UserSignUp خوش‌آمد ثبت‌نام است؛ Otp کد تأیید است.</p><p>متن‌های این جدول برای ثبت یا اصلاح در کاوه‌نگار پیشنهاد شده‌اند. موارد جدید به الگوی تأییدشده، MessageTypes، SmsSettings و اتصال رویداد نیاز دارند؛ ایجاد نام در این سند باعث ارسال نمی‌شود. Token1 تا Token5 به token، token2، token3، token10 و token20 تبدیل می‌شوند. برای متن بدون متغیر، مسیر ارسال و پذیرش قالب باید با کاوه‌نگار تعیین شود.</p><p>ارقام اعتبار، امتیاز، مهلت و ظرفیت باید واقعی باشند. اختلاف ۲۰۰/۲۵۰/۳۰۰ هزار تومان و ۳۰/۶۰ روز در سند اولیه هنوز سیاست قطعی پیاده‌سازی نیست؛ متن‌های اصلاحی از وعده ثابت پرهیز می‌کنند. لینک‌ها پیشنهاد محتوایی‌اند و مسیر نهایی هر سفر باید قبل از فعال‌سازی تأیید شود.</p></div><div class="box tbl"><table><thead><tr><th>رویداد</th><th>Label / وضعیت</th><th>متن آماده بررسی کاوه‌نگار</th><th>قرارداد توکن</th></tr></thead><tbody>${D.filter(d=>d.sms).map(row).join('')}</tbody></table></div><h3>همه labelهای فعلی در enum بک‌اند</h3><p>فهرست قراردادهای فعلی؛ شمار استفاده‌های کد کنار هر نام آمده است. وجود نام یا استفاده در کد به معنی فعال بودن تنظیمات سرور نیست.</p><div class="box tbl"><table><thead><tr><th>Label کاوه‌نگار</th><th>ارجاع در کد سرویس‌ها</th></tr></thead><tbody>__CURRENT_LABELS__</tbody></table></div></section>`;
const walk=dir=>fs.readdirSync(dir,{withFileTypes:true}).flatMap(e=>e.isDirectory()?walk(path.join(dir,e.name)):e.name.endsWith('.cs')?[path.join(dir,e.name)]:[]);
const sources=walk(path.join(root,'Application/Services')).map(f=>({file:path.relative(root,f).replaceAll('\\','/'),text:fs.readFileSync(f,'utf8')}));
const meanings={FreeText:'متن آزاد',Otp:'کد تأیید کاربر',ForgetPassword:'بازیابی رمز',ChangeEmail:'تأیید تغییر ایمیل',ChangeMobile:'تأیید تغییر شماره',UserRegisterOrder:'ثبت سفارش برای مشتری',AdminRegisterOrder:'سفارش تازه برای ادمین',StoreRegisterOrder:'سفارش تازه برای فروشگاه',AdminRegisterTicket:'تیکت تازه برای ادمین',UserRegisterTicket:'ثبت تیکت برای کاربر',TicketAssignAdmin:'واگذاری تیکت به ادمین',TicketAnswerd:'پاسخ به تیکت',IncreaseWallet:'افزایش موجودی کیف پول',UserSignUp:'خوش‌آمد پس از ثبت‌نام',UserSignIn:'اعلان ورود کاربر (با OTP متفاوت است)',UserLikeProduct:'پسندیدن محصول',UserContactUs:'ثبت درخواست تماس کاربر',AdminContactUs:'درخواست تماس تازه برای ادمین',TrackingCode:'کد رهگیری سفارش',ProductOrderCancelRequest:'درخواست لغو سفارش',ProductOrderCancelAnswer:'پاسخ به درخواست لغو سفارش',ProductOrderReserve:'رزرو سفارش',UserReserveCompanion:'ثبت رزرو همیار برای کاربر',UserChooseDriver:'انتخاب راننده',DriverRequest:'درخواست سفر برای راننده',DriverAccepted:'پذیرش سفر توسط راننده',UserReminderOneDayAgo:'یادآوری یک روز پس از موعد',UserReminderOneWeekAgo:'یادآوری یک هفته پیش از موعد',UserReminderTomorrow:'یادآوری موعد فردا',CancelReserve:'لغو رزرو',CompanionReserveForCompanion:'رزرو برای همیار',CompanionReserveForCompanionUser:'رزرو برای پرسنل همیار',CompanionReserveForUser:'رزرو برای مشتری',CompanionReserveForAdmin:'رزرو برای ادمین',UserAcceptOperatorChange:'پاسخ کاربر به تغییر اپراتور',AdminNotifyUserResponse:'پاسخ کاربر برای ادمین',AdminNotifyTrip:'اعلان سفر برای ادمین',CargoUser:'ارسال محموله برای کاربر',CargoAdmin:'ارسال محموله برای ادمین',RequestAllDrivers:'درخواست سفر برای رانندگان',DriverNotAcceptedYet:'سفر بدون پذیرش راننده',ProductOrderChangeStatus:'تغییر وضعیت سفارش',PansionReserveForUser:'رزرو پانسیون برای مشتری',PansionReserveForPansion:'رزرو برای پانسیون',PansionReserveForAdmin:'رزرو پانسیون برای ادمین',PansionReserveCancelForAdmin:'لغو رزرو پانسیون برای ادمین',UserReminderToday:'یادآوری موعد امروز',UserAbandonedCart:'سبد خرید رهاشده',ProductOrderShippedMiare:'ارسال با میاره و کد تحویل',ProductOrderShippedPost:'ارسال پستی و کد رهگیری',ProductOrderReceivedAdmin:'تأیید تحویل برای ادمین',ProductOrderReceivedStore:'تأیید تحویل برای فروشگاه',ProductOrderNotReceivedAdmin:'گزارش عدم تحویل برای ادمین',ProductOrderCancelledByAdminStore:'لغو سفارش توسط ادمین برای فروشگاه',ProductOrderCancelledByAdminUser:'لغو سفارش توسط ادمین برای مشتری',ProductOrderCancelledByStoreAdmin:'لغو سفارش توسط فروشگاه برای ادمین',ProductOrderCancelledByStoreUser:'لغو سفارش توسط فروشگاه برای مشتری',ProductOrderItemChangedByAdminStore:'تغییر کالا توسط ادمین برای فروشگاه',ProductOrderItemChangedByAdminUser:'تغییر کالا توسط ادمین برای مشتری',ProductOrderItemChangedByStoreUser:'تغییر کالا توسط فروشگاه برای مشتری',CompanionReserveRescheduledUser:'تغییر زمان رزرو برای مشتری',CompanionReserveRescheduledDriver:'تغییر زمان رزرو برای راننده متصل',ProductOrderExpressStore:'سفارش اکسپرس برای فروشگاه',ProductOrderExpressUser:'ثبت اکسپرس برای مشتری',GroomerApprovedForOwner:'تأیید آرایشگاه برای مالک',GroomerRejectedForOwner:'رد آرایشگاه برای مالک',GroomerReserveForUser:'ثبت رزرو آرایشگاه برای مشتری',GroomerReserveForGroomer:'ثبت رزرو برای آرایشگاه',GroomerReserveApprovedForUser:'تأیید رزرو آرایشگاه',GroomerReserveRejectedForUser:'رد رزرو آرایشگاه',GroomerReserveExpiredForUser:'انقضای مهلت تأیید آرایشگاه',GroomerReserveCancelledForGroomer:'لغو رزرو توسط مشتری برای آرایشگاه',GroomerReserveCancelledByAdminForUser:'لغو رزرو آرایشگاه توسط ادمین',GroomerReserveRescheduledForUser:'تغییر زمان آرایشگاه برای مشتری',GroomerReserveRescheduledForGroomer:'تغییر زمان برای آرایشگاه',GroomerStaffInvite:'دعوت پرسنل آرایشگاه',VenueRegisteredForOwner:'ثبت مرکز برای مالک',PaymentFailedReminder:'یادآوری پرداخت ناموفق',UnpaidReserveReminder:'یادآوری رزرو پرداخت‌نشده',ProductOrderSlotStore:'سفارش بازه‌ای برای فروشگاه',ProductOrderSellerReminderStore:'یادآوری مهلت تأیید فروشگاه',ProductOrderReadyNowStore:'موعد آماده‌سازی سفارش',ProductOrderReadyUrgentStore:'هشدار نزدیک شدن پایان مهلت آماده‌سازی',ProviderOnboardingApprovedForUser:'تأیید درخواست ارائه‌دهندگی',AdminOtp:'کد تأیید پنل ادمین'};
const inventory=current.map(label=>{const files=sources.filter(s=>new RegExp('MessageTypeEnum\\.'+label+'\\b').test(s.text));return `<tr><td><code>${label.replaceAll('_','')}</code><br>${esc(meanings[label]||label)}</td><td>${files.length?files.map(s=>`<code>${esc(s.file)}</code>`).join('<br>'):'ارجاع مستقیم در سرویس‌ها پیدا نشد؛ ممکن است از ورودی عمومی ارسال شود.'}</td></tr>`;}).join('');
html=html.slice(0,begin)+'const D = '+JSON.stringify(D,null,2)+';\n\n'+html.slice(end);
html=html.replace('<section id="catalog">',appendix.replace('__CURRENT_LABELS__',inventory)+'<section id="catalog">');
html=html.replace('${msgs}\n    ${d.dev', '${msgs}\n    <div class="dev">${d.sms ? `پیامک: <code>${esc(d.sms.label)}</code> — ${d.sms.existing ? "موجود در کد / متن اصلاحی در جدول کاوه‌نگار" : "جدید پیشنهادی / نیازمند اتصال رویداد"}` : ""}${d.otherSms.length ? ` پیامک‌های موجود: ${d.otherSms.map(x=>`<code>${esc(x)}</code>`).join("، ")}` : ""}${d.pushLabels.length ? `<br>پوش: ${d.pushLabels.map(x=>`<code>${esc(x)}</code>`).join("، ")}` : ""}${d.pushDetails.map(p=>`<br>${p.coveredBy?`این سناریو از ${p.coveredBy} پوشش داده می‌شود؛ این الگوی جایگزین فعال نیست`:p.existing?"متن اصلاحی الگوی موجود":p.implemented?"رویداد و job در کد پیاده‌سازی شده؛ نیازمند انتشار و اعمال اسکریپت":"نیازمند داده یا رویداد تکمیلی؛ غیرفعال"}: ${esc(p.title)} — ${esc(p.body)}<br>توکن‌ها: ${p.tokens.map((t,i)=>`Token${i+1}: ${esc(t)}`).join("؛ ")}`).join("")}</div>\n    ${d.dev');
html=html.replace('بدون تغییر در کد پروژه‌ها','نسخه ویرایش‌شده: قرارداد پیامک و اتصال پوش‌ها');
html=html.replace('و ۲ پوش بازاریابی در روز','و حداکثر ۱ پوش بازاریابی در ۲۴ ساعت و ۳ پوش در ۷ روز شناور');
html=html.replace('الان فقط فاصله‌ی ۲۴ ساعته برای هر نوع جداگانه هست، نه سقف کل.','در این نسخه سقف پوش به‌صورت مشترک اعمال می‌شود؛ سقف سراسری پیامک هنوز پیاده‌سازی نشده است.');
html=html.replace('نسخه ویرایش‌شده بر اساس کد محلی؛ ۲۷ آبان ۱۴۰۵.','نسخه ویرایش‌شده بر اساس کد محلی؛ ۲۸ آبان ۱۴۰۵.');
html=html.replace('اختلاف ۲۰۰/۲۵۰/۳۰۰ هزار تومان و ۳۰/۶۰ روز در سند اولیه هنوز سیاست قطعی پیاده‌سازی نیست؛ متن‌های اصلاحی از وعده ثابت پرهیز می‌کنند.','کلاب به‌روزرسانی شده است؛ مبلغ و انقضای هدیه در پوش از وضعیت واقعی کلاب خوانده می‌شود. عددهای ثابت سند اولیه مرجع ارسال نیستند.');
html=html.replace(/<section>\s*<h2>الان چه چیزی ساخته شده<\/h2>[\s\S]*?<\/section>/,`<section><h2>وضعیت این نسخه</h2><div class="box"><p>${pushes.filter(p=>!p.existing&&p.implemented).length} الگوی تازه به رویداد و job متصل شده‌اند. برای فعال شدن روی سرور، انتشار بک‌اند و اعمال اسکریپت داده الگوها لازم است. اسکریپت روی سرور اجرا نشده است.</p><p>پوش بازاریابی: حداکثر یک پیام در ۲۴ ساعت و سه پیام در هفت روز شناور؛ بدون ارسال برای کاربر فعال در نیم‌ساعت اخیر. یادآور آنلاین سر ساعت فقط جایگزین یادآور ازدست‌رفته است. هر رویداد ضدتکرار دارد؛ job هم‌زمان و retry پیاپی ندارد. پیام‌های تراکنشی ضروری از سقف بازاریابی جدا هستند.</p><p>ردیف‌های کلاب مطابق کار جداگانه کاربر در این تغییر دوباره پیاده‌سازی نشده‌اند. جدول و متن تشخیص اولیه سند، تاریخچه نیازمندی است؛ وضعیت اتصال واقعی کنار متن هر پوش مشخص است.</p></div><div class="box"><h3>موارد نیازمند داده یا رویداد تکمیلی</h3><ul>${Object.entries(runtime.deferred||{}).map(([id,reason])=>`<li><code>${id}</code>: ${esc(reason)}</li>`).join('')}</ul></div></section>`);
html=html.replace('هر پوش تازه یک ردیف <code>PushTypes</code>/<code>PushPatterns</code> از ۱۷۹ به بعد می‌خواهد.','شناسه‌های ۱۷۹ و ۱۸۰ در کد فعلی استفاده شده‌اند؛ الگوهای جدید این نسخه از ۱۸۱ شروع می‌شوند.');
html=html.replace('</head>',`<style>@media print { .filters,#life-tabs,#phases{display:none!important} .wrap{max-width:none;padding:0} .card{break-inside:avoid} .tbl{overflow:visible} code{overflow-wrap:anywhere} } #kavenegar table{table-layout:fixed} #kavenegar th:nth-child(1){width:18%} #kavenegar th:nth-child(2){width:27%} #kavenegar td{overflow-wrap:anywhere} @media(max-width:640px){#kavenegar table,#kavenegar tbody,#kavenegar tr,#kavenegar td{display:block;width:auto} #kavenegar thead{display:none} #kavenegar tr{padding:14px 0;border-bottom:1px solid var(--line)} #kavenegar td{border:0;padding:5px 0} #kavenegar td code{font-size:.85em} }</style></head>`);
html=html.replace('<h3>موارد نیازمند داده یا رویداد تکمیلی</h3><ul></ul>', `<h3>شش سناریوی تکمیل‌شده</h3><ul>${Object.entries(runtime.completedSix||{}).map(([id,reason])=>`<li><code>${id}</code>: ${esc(reason)}</li>`).join('')}</ul>`);
html=html.replace('برای فعال شدن روی سرور، انتشار بک‌اند و اعمال اسکریپت داده الگوها لازم است.', 'برای فعال شدن روی سرور ابتدا مایگریشن NotificationWorkflows، سپس اسکریپت الگوها و انتشار بک‌اند، پنل و وب‌اپ لازم است. کمپین‌ها پیش‌فرض غیرفعال و نیازمند تأیید ادمین‌اند.');
const out=path.resolve(root,'../output/نقشه-پیام‌های-پاستیل-ویرایش‌شده.html');
fs.mkdirSync(path.dirname(out),{recursive:true}); fs.writeFileSync(out,html);
console.log(JSON.stringify({output:out,events:D.length,currentLabels:current.length,smsTemplates:manifest.sms.length,newSms:manifest.sms.filter(x=>!x.existing).length,pushTemplates:pushes.length,newPush:pushes.filter(x=>!x.existing).length}));
