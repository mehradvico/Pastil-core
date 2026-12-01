// Imports data only. Never executes the HTML's browser code or sends notifications.
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const root = path.resolve(__dirname, '..');
const source = fs.readFileSync(process.argv[2], 'utf8');
const start = source.indexOf('const SCENARIOS=');
const end = source.indexOf('const SERVICE_OVERRIDES=', start);
if (start < 0 || end < 0) throw new Error('Unsupported specification');
const data = vm.runInNewContext(source.slice(start, end) + '\n({SCENARIOS,TEXTS,NOTICE_META})', Object.create(null), {timeout:1000});
const pascal = s => s.split(/[._]/).map(x=>x[0].toUpperCase()+x.slice(1)).join('');
const variables = ['booking_id','service_name','start_time','case_id','url'];
const smsTokens = ['%token','%token2','%token3','%token10','%token20'];
const replace = (text, push) => text.replace(/\{\{([a-z_]+)\}\}/g, (_,key) => {
  const i = variables.indexOf(key === 'admin_url' ? 'url' : key);
  if(i<0) throw new Error('Unknown variable: '+key);
  return push ? '{'+i+'}' : smsTokens[i];
});
const entries = Object.entries(data.TEXTS).map(([key,text],i)=>{
  const [scenario,stage] = key.split('.');
  const sc = data.SCENARIOS.find(s=>s.id===scenario);
  return {key,label:'ReserveFlow'+pascal(key),title:data.NOTICE_META[key]?.title || sc.name+' / '+stage,
    role:data.NOTICE_META[key]?.role || (['admin','backup'].includes(stage)?'admin':sc.actor),
    sms:replace(text,false),push:replace(text,true), enumId:1000+i};
});
// Reviewed semantic matches. Repository-only templates were already delivered in the prior message map.
const smsExisting = {
 'provider_accept.initial':'ServiceReserveForProvider',
 'provider_accept.reminder':'ProviderReserveDecisionReminder',
 'payment.initial':'UnpaidReserveReminder', 'payment.reminder':'UnpaidReserveReminder',
 'provider_complete.initial':'ProviderReserveCompletionReminder', 'provider_complete.reminder':'ProviderReserveCompletionReminder',
 'notice.received_customer':'ServiceReserveForUser',
 'notice.accepted_customer':'GroomerReserveApprovedForUser',
 'notice.day_before_customer':'UserReserveDayBefore',
 'notice.booking_cancelled_provider':'GroomerReserveCancelledForGroomer',
 'notice.booking_cancelled_customer':'GroomerReserveCancelledByAdminForUser'
};
const pushExisting = {
 'provider_accept.initial':'PushClinicReserveApprovalRequired',
 'provider_accept.reminder':'PushAutomationPRV1',
 'payment.initial':'PushUnpaidReserve', 'payment.reminder':'PushUnpaidReserve',
 'provider_complete.initial':'PushAutomationPRV4', 'provider_complete.reminder':'PushAutomationPRV4',
 'notice.received_customer':'PushRegisterReserveUser',
 'notice.accepted_customer':'PushClinicReserveApproved',
 'notice.day_before_customer':'PushAutomationRES4DayBefore',
 'notice.two_hours_customer':'PushAutomationRES4',
 'notice.booking_cancelled_provider':'PushClinicReserveCancelledByBooker',
 'notice.booking_cancelled_customer':'PushCancelReserveUser'
};
const catalog = JSON.parse(fs.readFileSync(process.argv[3], 'utf8'));
const previous = JSON.parse(fs.readFileSync(path.join(root,'Docs/MESSAGE_MAP_TEMPLATES.json'),'utf8'));
const knownSms = new Set([...catalog.sms.filter(e=>!e.Label.startsWith('ReserveFlow')).map(e=>e.Label),...previous.sms.map(e=>e.label)]);
const knownPush = new Set([...catalog.push.filter(e=>!e.Label.startsWith('PushReserveFlow')).map(e=>e.Label),...previous.pushes.map(e=>e.label)]);
function canonical(key, channel) {
 const existing = channel==='sms'?smsExisting:pushExisting;
 if(existing[key]) return existing[key];
 const [scenario,stage]=key.split('.');
 const sc=data.SCENARIOS.find(s=>s.id===scenario);
 if(stage==='backup') return (channel==='push'?'Push':'')+'ReserveFlowProviderAcceptBackup';
 if(channel==='push' && (stage==='admin' || sc?.actor==='admin')) return 'PushAutomationAdminEscalation';
 // Same action and recipient: one wording serves both initial contact and reminder.
 if(stage==='reminder' || (stage==='admin' && sc?.actor==='admin')) return canonical(scenario+'.initial',channel);
 return (channel==='push'?'Push':'')+'ReserveFlow'+pascal(key);
}
for(const e of entries) {
 e.smsTarget=canonical(e.key,'sms'); e.pushTarget=canonical(e.key,'push');
 for(const [target,known,prefix] of [[e.smsTarget,knownSms,'ReserveFlow'],[e.pushTarget,knownPush,'PushReserveFlow']])
  if(!target.startsWith(prefix) && !known.has(target)) throw new Error('Missing prior template '+target);
}
const newSms=entries.filter(e=>e.label===e.smsTarget);
const newPush=entries.filter(e=>'Push'+e.label===e.pushTarget);
const quote=s=>"N'"+s.replaceAll("'","''")+"'";
const values=rows=>rows.map(row=>'('+row.map(quote).join(',')+')').join(',\n');
const removedSms=entries.filter(e=>e.label!==e.smsTarget).map(e=>e.label);
const removedPush=entries.filter(e=>'Push'+e.label!==e.pushTarget).map(e=>'Push'+e.label);
let sql=`-- Reviewed catalog reconciliation; touches only exact labels from our original import. No sends.\nSET NOCOUNT ON; SET XACT_ABORT ON;\nBEGIN TRY\nBEGIN TRANSACTION;\nDECLARE @lock int; EXEC @lock=sp_getapplock @Resource=N'ReservationSmsSpec',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=15000;\nIF @lock<0 THROW 51000,'Catalog lock unavailable',1;\nDECLARE @removeSms TABLE(Label nvarchar(150)); INSERT INTO @removeSms VALUES ${values(removedSms.map(x=>[x]))};\nDECLARE @removePush TABLE(Label nvarchar(150)); INSERT INTO @removePush VALUES ${values(removedPush.map(x=>[x]))};\nIF EXISTS(SELECT 1 FROM Smses s JOIN MessageTypes m ON m.Id=s.SmsTypeId JOIN @removeSms r ON r.Label=m.Label) THROW 51000,'A duplicate SMS template has history; cleanup stopped',1;\nIF EXISTS(SELECT 1 FROM PushNotifications n JOIN PushPatterns p ON p.Id=n.PushPatternId JOIN PushTypes t ON t.Id=p.PushTypeId JOIN @removePush r ON r.Label=t.Label) THROW 51000,'A duplicate push template has history; cleanup stopped',1;\nDELETE s FROM SmsSettings s JOIN MessageTypes m ON m.Id=s.SmsTypeId JOIN @removeSms r ON r.Label=m.Label;\nDELETE m FROM MessageTypes m JOIN @removeSms r ON r.Label=m.Label;\nDELETE s FROM PushSettings s JOIN PushPatterns p ON p.Id=s.PushPatternId JOIN PushTypes t ON t.Id=p.PushTypeId JOIN @removePush r ON r.Label=t.Label;\nDELETE p FROM PushPatterns p JOIN PushTypes t ON t.Id=p.PushTypeId JOIN @removePush r ON r.Label=t.Label;\nDELETE t FROM PushTypes t JOIN @removePush r ON r.Label=t.Label;\nDECLARE @sms TABLE(Label nvarchar(150),Name nvarchar(300),Body nvarchar(max));\nINSERT INTO @sms VALUES ${values(newSms.map(e=>[e.label,e.title,e.sms]))};\nDECLARE @push TABLE(Label nvarchar(150),Name nvarchar(300),Body nvarchar(max));\nINSERT INTO @push VALUES ${values(newPush.map(e=>['Push'+e.label,e.title,e.push]))};\nDECLARE @number bigint=(SELECT TOP(1) n.Id FROM SmsNumbers n JOIN SmsProviders p ON p.Id=n.SmsProviderId WHERE p.Label=N'KavenegarLookup' ORDER BY n.Id);\nIF @number IS NULL THROW 51000,'Lookup number missing',1;\nINSERT INTO MessageTypes(Name,Label,Body,Description,Pattern) SELECT Name,Label,Body,Name,Body FROM @sms t WHERE NOT EXISTS(SELECT 1 FROM MessageTypes m WHERE m.Label=t.Label);\nINSERT INTO SmsSettings(SmsNumberId,SmsTypeId) SELECT @number,m.Id FROM MessageTypes m JOIN @sms t ON t.Label=m.Label WHERE NOT EXISTS(SELECT 1 FROM SmsSettings s WHERE s.SmsTypeId=m.Id);\nINSERT INTO PushTypes(Name,Label) SELECT Name,Label FROM @push t WHERE NOT EXISTS(SELECT 1 FROM PushTypes p WHERE p.Label=t.Label);\nINSERT INTO PushPatterns(PushTypeId,Title,Body,Url,Icon,Tag,IsActive) SELECT p.Id,t.Name,t.Body,N'{4}',NULL,t.Label,1 FROM @push t JOIN PushTypes p ON p.Label=t.Label WHERE NOT EXISTS(SELECT 1 FROM PushPatterns x WHERE x.PushTypeId=p.Id);\nINSERT INTO PushSettings(PushPatternId,IsEnabled) SELECT p.Id,1 FROM PushPatterns p JOIN PushTypes pt ON pt.Id=p.PushTypeId JOIN @push t ON pt.Label=t.Label WHERE NOT EXISTS(SELECT 1 FROM PushSettings s WHERE s.PushPatternId=p.Id);\nCOMMIT;\nEND TRY\nBEGIN CATCH\nIF @@TRANCOUNT>0 ROLLBACK;\nTHROW;\nEND CATCH;\n`;
fs.writeFileSync(path.join(__dirname,'ReservationSmsSpec.sql'),sql);
const report={sourceCount:entries.length,newSmsCount:newSms.length,newPushCount:newPush.length,entries:entries.map(e=>({scenarioKey:e.key,sms:e.smsTarget,push:e.pushTarget,
 smsPreviouslyRegistered:catalog.sms.some(s=>s.Label===e.smsTarget&&!s.Label.startsWith('ReserveFlow')),
 pushPreviouslyRegistered:catalog.push.some(p=>p.Label===e.pushTarget&&!p.Label.startsWith('PushReserveFlow'))}))};
fs.writeFileSync(path.join(root,'Docs/RESERVATION_NOTIFICATION_MATCHES.json'),JSON.stringify(report,null,2)+'\n');
const header=`# فقط پیامک‌های جدید رزرو برای کاوه‌نگار\n\n${newSms.length} قالب جدید پس از مقایسه با کاتالوگ دیتابیس، MESSAGE_MAP_TEMPLATES.json و مسیرهای ارسال قبلی. قالب‌های هم‌کاربرد اولیه/یادآوری ادغام شده‌اند؛ ۱۴ متن یکسان جانشین فقط یک قالب دارند. پوشِ موجود به‌تنهایی دلیل حذف SMS نیست.\n\nتوکن‌ها: %token شماره رزرو؛ %token2 نام خدمت؛ %token3 ساعت؛ %token10 کد پرونده؛ %token20 لینک کامل مقصد. در API به‌ترتیب Token1 تا Token5. فقط توکن‌های مصرف‌شده در متن لازم‌اند. نام قالب دقیقاً برابر Label است.\n\nاین فایل صرفاً قالب است و زمان‌بندی یا پرونده‌سازی را فعال نمی‌کند. تکرار ارسال باید با کلید رویداد کنترل شود. قالب‌های قبلی قرارداد توکن خودشان را دارند؛ نگاشت زیر مجوز استفاده از توکن‌های جدید برای قالب قدیمی نیست. در ثبت/تأیید/لغو، قالب اختصاصی نوع خدمت و علت لغو انتخاب شود؛ نام‌های نمونه در گزارش معادل برای همه خدمات نیستند.\n\n`;
fs.writeFileSync(path.join(root,'Docs/RESERVATION_SMS_KAVENEGAR_FA.md'),header+newSms.map(e=>`## ${e.title}\n\nقالب: \`${e.label}\` — گیرنده: ${e.role}\n\n\`\`\`text\n${e.sms}\n\`\`\`\n`).join('\n'));
fs.writeFileSync(path.join(root,'Application/Common/Enumerable/Message/ReservationFlowMessageTypes.cs'),`// Canonical labels only. Old templates keep their own token contracts and venue-specific selection.\n// Repository-only prior templates must be registered before sending; no scheduler is wired here.\nnamespace Application.Common.Enumerable.Message\n{\n    public static class ReservationFlowMessageTypes\n    {\n${newSms.map(e=>`        public const MessageTypeEnum ${pascal(e.key)} = MessageTypeEnum.${e.label};`).join('\n')}\n    }\n}\n`);
const enumPath=path.join(root,'Application/Common/Enumerable/Message/MessageTypeEnum.cs');
let enumText=fs.readFileSync(enumPath,'utf8').replace(/^\s*\/\/ Reservation automation specification: catalog only\.\r?\n/m,'\n');
for(const e of entries) enumText=enumText.replace(new RegExp('^        '+e.label+' = '+e.enumId+',\\r?\\n','m'),'');
const offset=enumText.lastIndexOf('    }');
enumText=enumText.slice(0,offset)+'        // Only genuinely new reservation SMS templates; original IDs preserved.\n'+newSms.map(e=>`        ${e.label} = ${e.enumId},`).join('\n')+'\n'+enumText.slice(offset);
fs.writeFileSync(enumPath,enumText);
console.log(JSON.stringify({source:entries.length,newSms:newSms.length,newPush:newPush.length,removeSms:removedSms.length,removePush:removedPush.length}));
