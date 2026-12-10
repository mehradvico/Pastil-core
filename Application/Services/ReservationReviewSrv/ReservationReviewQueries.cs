using Application.Common.Dto.Result;
using Application.Services.ReserveRescheduleSrv;
using Application.Services.ReserveCompleteSrv;
using Application.Common.Helpers;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationReviewSrv
{
    public partial class ReservationRefundService
    {
        private async Task<object> LoadReserveAsync(string kind, long id, CancellationToken ct) => kind switch
        {
            "clinic" => await _context.ClinicReserves.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct),
            "coach" => await _context.CoachReserves.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct),
            "groomer" => await _context.GroomerReserves.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct),
            "pansion" => await _context.PansionReserves.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct),
            "school" => await _context.SchoolReserves.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct),
            _ => null
        };

        private static object Property(object reserve, string name) => reserve?.GetType().GetProperty(name)?.GetValue(reserve);
        public async Task<bool> ExistsAsync(string kind, long id, CancellationToken ct = default) =>
            await LoadReserveAsync(kind, id, ct) != null;

        public async Task<BaseResultDto<object>> PackageCatalogAsync(string kind, long id, CancellationToken ct)
        {
            if (!await ExistsAsync(kind, id, ct))
                return new BaseResultDto<object>(false, Resource.Notification.NothingFound, null);

            return new BaseResultDto<object>(true, await ReserveInvoiceCatalog.LoadAsync(_context, kind, id, ct));
        }

        public async Task<ReserveInvoice> FindInvoiceAsync(string kind, long id, CancellationToken ct, long? invoiceId = null)
        {
            if (!ValidKind(kind) || !await ExistsAsync(kind, id, ct))
                return null;

            return await _context.ReserveInvoices.AsNoTracking()
                .Where(i => i.Kind == kind && i.ReserveId == id &&
                    (invoiceId.HasValue ? i.Id == invoiceId.Value : i.ParentInvoiceId == null))
                .OrderBy(i => i.IsAdditional).ThenBy(i => i.Id).FirstOrDefaultAsync(ct);
        }

        public async Task<BaseResultDto<ReservationReviewVDto>> ReviewAsync(string kind, long id, CancellationToken ct = default)
        {
            var reserve = await LoadReserveAsync(kind, id, ct);
            if (reserve == null) return new(false, Resource.Notification.NothingFound, null);
            var events = new List<ReservationTimelineEntry>();
            void Event(string key, string type, string title, string detail, object time, double? amount = null)
            {
                if (time is DateTime date) events.Add(new(key, type, title, detail, date, amount));
            }
            Event("created", "created", "رزرو ثبت شد", Property(reserve, "BookerNote") as string, Property(reserve, "CreateDate"));
            Event("paid", "payment", "پیش‌پرداخت رزرو ثبت شد", null, Property(reserve, "PaidDate"), Property(reserve, "PaymentPrice") as double?);
            var decision = Property(reserve, "OwnerDecision") as int?;
            Event("decision", "decision", decision == 2 ? "رزرو توسط ارائه‌دهنده تأیید شد" : decision == 3 ? "رزرو توسط ارائه‌دهنده رد شد" : decision == 4 ? "مهلت پاسخ ارائه‌دهنده تمام شد" : "پاسخ ارائه‌دهنده ثبت شد", Property(reserve, "OwnerDecisionReason") as string,
                Property(reserve, "OwnerDecisionDate"));
            var cancellationRequests = await _context.ReservationCancellationRequests.AsNoTracking()
                .Where(r => r.Kind == kind && r.ReserveId == id).OrderBy(r => r.Id).ToListAsync(ct);
            foreach (var request in cancellationRequests)
            {
                Event($"cancellation-request-{request.Id}", "cancellation-request", "مرکز درخواست لغو ثبت کرد",
                    request.Reason, request.CreatedAt);
                var outcome = request.Status switch
                {
                    "approved" => "مدیر درخواست لغو را تأیید کرد",
                    "rejected" => "مدیر درخواست لغو را رد کرد",
                    "transferred" => "درخواست لغو با انتقال رزرو بسته شد",
                    "cancelled" => "درخواست مرکز با لغو رزرو بسته شد",
                    _ => null
                };
                if (outcome != null)
                    Event($"cancellation-decision-{request.Id}", "cancellation-decision", outcome,
                        request.DecisionReason, request.DecidedAt);
            }
            var changes = await _context.ReservationTimeChanges.AsNoTracking()
                .Where(c => c.Kind == kind && c.ReserveId == id).OrderBy(c => c.RequestedAt).ThenBy(c => c.Id).ToListAsync(ct);
            foreach (var extension in changes.Where(c => c.Status == DeadlineExtended))
                Event($"deadline-{extension.Id}", "deadline", "مهلت پاسخ ارائه‌دهنده تمدید شد",
                    $"مهلت جدید: {extension.ProposedStart.ToJalaliDateTime()}؛ ادمین #{extension.ProposedByUserId}؛ {extension.Reason}", extension.RequestedAt);
            changes = changes.Where(c => c.Status != DeadlineExtended).ToList();
            var previousChange = Property(reserve, "LastRescheduleDate") as DateTime?;
            var firstOffer = changes.FirstOrDefault();
            var originalStart = Property(reserve, "OriginalDoDate") as DateTime?;
            if (originalStart.HasValue && previousChange.HasValue &&
                !changes.Any(c => c.Status == ReservationTimeChanges.Accepted || c.Status == ReservationTimeChanges.Applied))
            {
                var current = firstOffer?.CurrentStart ?? Property(reserve, "DoDate") as DateTime?;
                if (current.HasValue)
                    Event("rescheduled", "reschedule", "زمان رزرو تغییر کرد", TimeChangeDetail(originalStart.Value, current.Value), previousChange);
            }
            foreach (var c in changes)
            {
                var detail = TimeChangeDetail(c.CurrentStart, c.ProposedStart);
                if (c.Status == ReservationTimeChanges.Applied)
                {
                    Event($"reschedule-applied-{c.Id}", "reschedule", "زمان رزرو تغییر کرد", detail, c.RequestedAt);
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(c.Reason)) detail += "، " + c.Reason;
                Event($"reschedule-offer-{c.Id}", "reschedule", "نمایندگی زمان جدیدی پیشنهاد داد", detail, c.RequestedAt);
                var outcome = ReservationTimeChanges.Outcome(c, DateTime.Now,
                    Property(reserve, "CancelDate") as DateTime? ?? Property(reserve, "DoneDate") as DateTime?);
                var title = outcome.Status switch
                {
                    ReservationTimeChanges.Accepted => "کاربر زمان پیشنهادی را تأیید کرد",
                    ReservationTimeChanges.Declined => "کاربر زمان پیشنهادی را رد کرد",
                    ReservationTimeChanges.Superseded => "نمایندگی پیشنهاد دیگری ثبت کرد",
                    ReservationTimeChanges.Expired => "پیشنهاد تغییر زمان از اعتبار افتاد",
                    _ => null
                };
                if (title != null) Event($"reschedule-result-{c.Id}", "reschedule", title, detail, outcome.At);
            }
            var noShow = await _context.Set<ReservationNoShow>().AsNoTracking()
                .SingleOrDefaultAsync(r => r.Kind == kind && r.ReserveId == id, ct);
            if (noShow == null)
                Event("cancelled", "cancel", "رزرو لغو شد", Property(reserve, "CancelDetail") as string, Property(reserve, "CancelDate"));
            else
                Event("cancelled", "cancel", "رزرو بابت عدم حضور مشتری لغو شد",
                    $"{noShow.Reason} · ثبت‌کننده: ادمین #{noShow.AdminUserId} · مبلغ نگه‌داشته‌شده در حساب پاستیل",
                    noShow.DecidedAt, noShow.RetainedAmount);
            Event("completed", "complete", "رزرو تکمیل شد", Property(reserve, "CompleteDetail") as string, Property(reserve, "DoneDate"), Property(reserve, "FinalAmount") as double?);
            Event("debt", "debt", "بدهی تسویه شد", null, Property(reserve, "DebtPaidDate"));
            var requests = await _context.ReservationRefundRequests.AsNoTracking().Where(r => r.Kind == kind && r.ReserveId == id)
                .OrderByDescending(r => r.CreatedAt).ToListAsync(ct);
            foreach (var request in requests)
            {
                Event($"refund-{request.Id}", "refund-pending", "بازپرداخت منتظر تأیید ادمین", request.Reason, request.CreatedAt, request.Amount);
                Event($"refund-decision-{request.Id}", "refund-" + request.Status,
                    request.Status == "approved" ? "بازپرداخت تأیید و به کیف پول واریز شد" : request.Status == "withdrawn" ? "درخواست بازپرداخت با بازگردانی رزرو برداشته شد" : "بازپرداخت رد شد",
                    request.DecisionNote, request.DecidedAt, request.Amount);
            }
            var label = char.ToUpperInvariant(kind[0]) + kind[1..] + "Reserve";
            var reference = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var payments = await _context.Payments.AsNoTracking().Where(p => p.CallBackTypeLabel == label && p.CallBackId == reference)
                .Select(p => new { p.Id, p.CreateDate, p.Amount, p.IsSuccess, p.GatewayStatus }).ToListAsync(ct);
            foreach (var p in payments) Event("payment-" + p.Id, "payment", p.IsSuccess == true ? "پرداخت موفق" : "تلاش پرداخت",
                p.GatewayStatus, p.CreateDate, p.Amount);
            var wallets = await _context.Wallets.AsNoTracking().Where(w => !w.Deleted &&
                (_context.ReservationRefundRequests.Any(r => r.Kind == kind && r.ReserveId == id && r.WalletId == w.Id) ||
                 (kind == "clinic" && w.ClinicReserveId == id) || (kind == "coach" && w.CoachReserveId == id) ||
                 (kind == "groomer" && w.GroomerReserveId == id) || (kind == "pansion" && w.PansionReserveId == id) ||
                 (kind == "school" && w.SchoolReserveId == id) || (kind == "clinic" && w.Name.StartsWith("ClinicDepositRestore:" + reference + ":"))))
                .Select(w => new { w.Id, w.Name, w.CreateDate, w.IsIncrease, w.Amount, w.Painding }).ToListAsync(ct);
            foreach (var w in wallets) Event("wallet-" + w.Id, "wallet", w.Painding ? "تراکنش معلق کیف پول" : w.IsIncrease ? "واریز به کیف پول" : "برداشت از کیف پول", w.Name, w.CreateDate, w.Amount);
            var adjustments = await _context.ReservePackageAdjustments.AsNoTracking().Where(a => a.Kind == kind && a.ReserveId == id).ToListAsync(ct);
            var transferReceipts = await _context.Set<ReservationTransferSettlement>().AsNoTracking().Where(s =>
                s.Kind == kind && s.ReserveId == id && s.ReceivedAt.HasValue)
                .Select(s => new { s.TransferId, s.PaymentId, s.CashVenueId, s.CashReceivedBy, s.ReceivedAt, s.ReceivedAmount,
                    FromWallet = _context.Payments.Any(p => p.Id == s.PaymentId && p.WalletAmount > 0) }).ToListAsync(ct);
            foreach (var receipt in transferReceipts)
                Event($"transfer-receipt-{receipt.TransferId}", "payment", receipt.FromWallet ? "کسری پیش‌پرداخت انتقال از کیف پول پرداخت شد" : receipt.PaymentId.HasValue
                    ? "کسری پیش‌پرداخت انتقال از درگاه پرداخت شد" : "مرکز کسری پیش‌پرداخت انتقال را حضوری دریافت کرد",
                    receipt.PaymentId.HasValue ? $"پرداخت #{receipt.PaymentId}" : $"مرکز #{receipt.CashVenueId}، ثبت‌کننده #{receipt.CashReceivedBy}",
                    receipt.ReceivedAt, receipt.ReceivedAmount);
            foreach (var a in adjustments) Event("package-" + a.Id, "package", a.Action == "add" ? "پکیج اضافه شد" : "پکیج حذف شد",
                a.PackageName + (a.Reason == null ? "" : "؛ " + a.Reason), a.CreatedAt, a.PackagePrice);
            if (kind == "coach")
            {
                var sessions = await _context.CoachTrainingSessions.AsNoTracking().Where(s => s.CoachReserveId == id).ToListAsync(ct);
                foreach (var s in sessions) Event("training-" + s.Id, "session",
                    s.Cancelled ? "جلسه مربی لغو شد" : s.CompletedAtUtc.HasValue ? "جلسه مربی انجام شد" : "جلسه مربی برنامه‌ریزی شد",
                    $"جلسه {s.SessionNumber}؛ زمان: {s.ScheduledAt.ToJalaliDateTime()}",
                    s.Cancelled ? s.UpdatedAtUtc : s.CompletedAtUtc ?? s.UpdatedAtUtc);
            }
            if (kind == "pansion")
            {
                var stays = await _context.PansionStayEvents.AsNoTracking().Where(s => s.PansionReserveId == id).ToListAsync(ct);
                foreach (var s in stays) Event("stay-" + s.Id, "stay",
                    s.Kind == Entities.Entities.NotificationWorkflowField.PansionStayEventKind.Arrival ? "ورود پت به پانسیون ثبت شد" : "گزارش روزانه پانسیون ثبت شد",
                    s.Text, s.CreatedAtUtc);
            }
            if (kind == "school")
            {
                var attendance = await _context.SchoolAttendances.AsNoTracking().Where(a => a.SchoolReserveId == id)
                    .Select(a => new { a.Id, a.Present, a.Note, a.CreateDate, a.UpdateDate, a.SchoolCourseSession.SessionDate }).ToListAsync(ct);
                foreach (var a in attendance) Event("attendance-" + a.Id, "attendance",
                    a.Present ? "حضور در جلسه مدرسه ثبت شد" : "غیبت از جلسه مدرسه ثبت شد",
                    $"جلسه {a.SessionDate.ToJalaliDate()}؛ {a.Note}", a.UpdateDate ?? a.CreateDate);
            }
            if (kind == "clinic")
            {
                var items = await _context.ClinicReserveItems.AsNoTracking().Where(i => i.ClinicReserveId == id).ToListAsync(ct);
                foreach (var i in items)
                {
                    Event("clinic-item-" + i.Id, "package", "خدمت ثبت شد", i.PackageName, i.CreateDate, i.PackagePrice);
                    Event("clinic-item-status-" + i.Id, "package", i.Status == 3 ? "خدمت لغو شد" : "خدمت تأیید شد", i.PackageName + "؛ " + i.StatusReason, i.StatusChangedDate);
                    Event("clinic-item-refund-" + i.Id, "wallet", "پیش‌پرداخت خدمت به کیف پول برگشت", i.PackageName, i.RefundDate, i.RefundAmount);
                }
            }
            var invoices = await _context.ReserveInvoices.AsNoTracking().Where(i => i.Kind == kind && i.ReserveId == id)
                .OrderBy(i => i.IsAdditional).ThenBy(i => i.Id)
                .Select(i => new { i.Id, i.ParentInvoiceId, i.InvoiceNumber, i.FileName, i.ContentType, i.CreatedAt, i.InvoiceCurrency, i.Subtotal, i.TaxAmount,
                    i.TaxPercent, i.DiscountAmount, i.FinalAmount, i.FinancialsConfirmedAt, i.LineItemsJson }).ToListAsync(ct);
            foreach (var i in invoices)
            {
                Event("invoice-" + i.Id, "invoice", i.ParentInvoiceId.HasValue ? "صفحهٔ فاکتور بارگذاری شد" : "فاکتور بارگذاری شد",
                    i.InvoiceNumber, i.CreatedAt);
                Event("invoice-confirmed-" + i.Id, "invoice-confirmed", "اطلاعات مالی فاکتور تأیید شد",
                    i.InvoiceNumber, i.FinancialsConfirmedAt, (double?)i.FinalAmount);
            }
            var filesByParent = invoices.ToLookup(i => i.ParentInvoiceId);
            var documents = filesByParent[null].Select(i => new ReservationInvoiceDocumentVDto(
                i.Id, i.FileName, i.ContentType, i.CreatedAt, i.InvoiceNumber, i.InvoiceCurrency, i.Subtotal, i.TaxAmount,
                i.TaxPercent, i.DiscountAmount, i.FinalAmount, i.FinancialsConfirmedAt,
                string.IsNullOrWhiteSpace(i.LineItemsJson) ? null : JsonSerializer.Deserialize<JsonElement>(i.LineItemsJson),
                filesByParent[i.Id].Select(page => new ReservationInvoiceFileVDto(page.Id, page.FileName, page.ContentType, page.CreatedAt)).ToArray()
            )).ToList();
            var confirmed = documents.Where(i => i.FinancialsConfirmedAt.HasValue && i.FinalAmount.HasValue).ToArray();
            return new(true, new ReservationReviewVDto
            {
                Kind = kind, ReserveId = id, ReservationCode = Property(reserve, "ReserveCode") as string,
                Invoice = documents.FirstOrDefault(),
                Invoices = documents,
                InvoiceTotals = confirmed.Length == 0 ? null : new ReservationInvoiceTotalsVDto(
                    confirmed.All(i => i.Subtotal.HasValue) ? confirmed.Sum(i => i.Subtotal) : null,
                    confirmed.All(i => i.TaxAmount.HasValue) ? confirmed.Sum(i => i.TaxAmount) : null,
                    documents.Count == 1 ? confirmed[0].TaxPercent : null,
                    confirmed.Sum(i => i.FinalAmount.Value)),
                RefundRequests = requests.Select(r => new RefundRequestVDto(r.Id, r.Amount, r.Status, r.Reason, r.CreatedAt, r.DueAt,
                    r.DecidedAt, r.DecidedByUserId, r.DecisionNote, r.WalletId)).ToList(),
                Timeline = events.OrderBy(e => e.OccurredAt).ThenBy(e => e.Type == "reschedule" ? "reschedule" : e.Id).ToList()
            });
        }

        private static string TimeChangeDetail(DateTime? from, DateTime to) =>
            from.HasValue ? $"از {ReservationTimeChanges.DisplayTime(from.Value)} به {ReservationTimeChanges.DisplayTime(to)}"
                : $"اولین وقت پیشنهادی {ReservationTimeChanges.DisplayTime(to)}";
    }
}
