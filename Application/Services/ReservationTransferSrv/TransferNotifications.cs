using Application.Common.Enumerable.Code;
using Application.Common.Helpers;
using Application.Common.Enumerable.Message;
using Application.Common.Security;
using Application.Services.Setting.SmsSrv;
using Application.Services.ReserveRescheduleSrv;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationTransferSrv;

public sealed partial class ReservationTransferService
{
    private async Task NotifyAsync(string kind, long id, Source source, Destination venue, TransferPreview preview, string serviceName, DateTime now, CancellationToken ct)
    {
        if (kind is "clinic" or "coach")
            await TransferOnlineReminders.RemoveAsync(_db, kind, id, ct);
        var label = nameof(PushTypeEnum.PushReservationTransferred);
        var pattern = await _db.PushPatterns.AsNoTracking().FirstOrDefaultAsync(p => p.PushType.Label == label, ct);
        if (pattern == null) throw new TransferException("الگوی اعلان انتقال رزرو نصب نشده است.");
        var code = await ReservationPublicCode.ForDisplayAsync(_db, kind, id, ct);
        var time = preview.Start.HasValue ? ReservationTimeChanges.DisplayTime(preview.Start.Value) : "طبق برنامهٔ دوره";
        var title = "انتقال رزرو " + code;
        var message = $"رزرو {code} از {source.VenueName} به {venue.Name} منتقل شد. زمان خدمت {time} است.";
        var bookerUrl = kind is "clinic" or "coach" ? $"/{kind}/reserve-center-{id}" : $"/{kind}/reserve-{id}";
        var providerUrl = $"/center-reservation/{kind}/{id}";
        // Inbox rows and the transfer commit together. The normal delivery worker sends after commit.
        void Queue(long user, string notificationTitle, string body, string url) => _db.PushNotifications.Add(new PushNotification
        {
            UserId = user, PushPatternId = pattern.Id, CreateDate = now, Title = notificationTitle, Body = body, Url = url,
            Token1 = notificationTitle, Token2 = body, Token3 = url, Token4 = $"{kind}:{id}"
        });
        Queue(source.Row.BookerId, title, message + $" رزرو منتظر تأیید مرکز جدید است. مبلغ نهایی خدمت {preview.Price:N0} تومان است.", bookerUrl);
        var providerTitle = "درخواست جدید رزرو " + code;
        var providerMessage = $"درخواست رزرو {code} توسط ادمین برای {venue.Name} ثبت شد. زمان خدمت {time} است. برای تأیید یا درخواست لغو، جزئیات رزرو را باز کنید.";
        Queue(venue.OwnerId.Value, providerTitle, providerMessage, providerUrl);
        await QueueDestinationSmsAsync(source, venue, serviceName, now, ct);
    }

    private async Task QueueDestinationSmsAsync(Source source, Destination venue, string serviceName, DateTime now, CancellationToken ct)
    {
        var ownerMobile = await _db.Users.AsNoTracking().Where(u => u.Id == venue.OwnerId.Value)
            .Select(u => u.Mobile).SingleOrDefaultAsync(ct);
        var mobile = SuperAdminIdentity.NormalizeMobile(ownerMobile);
        if (mobile.Length != 11 || !mobile.StartsWith("09"))
            throw new TransferException("شمارهٔ همراه مسئول مرکز مقصد برای ارسال درخواست معتبر نیست.");
        var smsTypeId = await _db.SmsSettings.AsNoTracking()
            .Where(s => s.SmsType.Label == nameof(MessageTypeEnum.ServiceReserveForProvider))
            .Select(s => (long?)s.SmsTypeId).FirstOrDefaultAsync(ct);
        if (!smsTypeId.HasValue)
            throw new TransferException("تنظیمات پیامک درخواست جدید مرکز کامل نیست.");
        var customerName = await _db.Users.AsNoTracking().Where(u => u.Id == source.Row.BookerId)
            .Select(u => u.FirstName).SingleOrDefaultAsync(ct);
        // Persist with the transfer. The SMS worker dispatches only after commit.
        _db.Smses.Add(new Sms
        {
            SmsTypeId = smsTypeId.Value, Receptor = mobile, CreateDate = now, SendDate = now,
            Token1 = KavenegarLookupToken.Normalize(serviceName) ?? "خدمت",
            Token2 = KavenegarLookupToken.Normalize(customerName) ?? "مشتری",
            IsSend = false
        });
    }
}
