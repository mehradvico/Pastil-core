using Application.Services.VenueReservationSrv.Dto;
using System.Threading;
using Application.Common.Dto.Result;
using Application.Services.ReservationCancellationSrv;
using Application.Services.CoachSrvs.CoachReserveSrv.Dto;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.CoachSrvs.CoachReserveSrv.Iface
{
    public interface ICoachReserveService
    {
        /// <summary>قیمت بسته (پیش‌پرداخت و باقی‌مانده) قبل از رزرو.</summary>
        Task<BaseResultDto<CoachReserveQuoteDto>> QuoteAsync(long packageId, int mode);
        /// <summary>قیمت چند بسته‌ی یک رزرو (اولین = بسته‌ی اصلی).</summary>
        Task<BaseResultDto<CoachReserveQuoteDto>> QuoteAsync(IReadOnlyList<long> packageIds, int mode);
        /// <summary>پانسیون آموزشی: برای هر روز از from تا from+days (حداکثر ۹۰) آیا می‌شود پانسیون را شروع کرد، جای خالی و ساعت کاری.</summary>
        Task<BaseResultDto<CoachBoardingAvailabilityDto>> GetBoardingAvailabilityAsync(long coachId, long packageId, DateTime from, int days);

        /// <summary>زمان‌های آزاد یک روز برای بسته‌ی انتخابی (ظرفیت، هم‌پوشانی و گرومر انتخابی در نظر گرفته می‌شود).</summary>
        Task<BaseResultDto<CoachAvailabilityDto>> GetAvailabilityAsync(long coachId, DateTime date, long packageId, long? assigneeUserId, IReadOnlyList<long> extraPackageIds = null);

        Task<BaseResultDto<CoachReserveVDto>> CreateAsync(CoachReserveInputDto dto, long bookerId);

        CoachReservePage Search(CoachReserveSearchInputDto input);
        Task<VenueReservationListPage> SearchUnifiedAsync(CoachReserveSearchInputDto input, bool includeOnline, CancellationToken ct);

        /// <summary>bookerId / ownerUserId (هر کدام پر باشد) دسترسی را به همان کاربر محدود می‌کند؛ هر دو خالی = ادمین.</summary>
        Task<BaseResultDto<CoachReserveVDto>> FindAsync(long id, long? bookerId, long? ownerUserId);

        /// <summary>جزئیات برای پنل اپراتور: فقط اگر رزرو پرداخت‌شده به همین پرسنل سپرده شده و او هنوز عضو فعال مرکز است؛ سهم‌های حسابداری صفر می‌شود.</summary>
        Task<BaseResultDto<CoachReserveVDto>> FindForAssigneeAsync(long id, long userId);

        /// <summary>سپردن/عوض‌کردن/برداشتن پرسنل رزرو پرداخت‌شده توسط مالک (ownerUserId) یا ادمین (null)؛ null برای assigneeUserId = بدون پرسنل. پرسنل جدید پوش می‌گیرد.</summary>
        Task<BaseResultDto<CoachReserveVDto>> AssignAsync(long id, long? assigneeUserId, long? ownerUserId);

        Task<BaseResultDto> SetRebateCodeAsync(long id, string rebateCode, long bookerId);
        Task<BaseResultDto> ClearRebateAsync(long id, long bookerId);
        Task<BaseResultDto> SetWalletAsync(long id, bool fromWallet, long bookerId);

        /// <summary>از PaymentService بعد از پرداخت موفق (یا پرداخت کامل با کیف پول) صدا زده می‌شود.</summary>
        Task<BaseResultDto> CoachReservePaymentCallback(long? reserveId, bool fromWallet = false);

        /// <summary>پیشنهاد زمان آزاد توسط مالک مرکز. زمان رزرو با تأیید رزروکننده تغییر می‌کند.</summary>
        Task<BaseResultDto<CoachReserveVDto>> RescheduleAsync(long id, DateTime newDoDate, long? ownerUserId);
        Task<BaseResultDto<CoachReserveVDto>> DecideRescheduleAsync(long id, long proposalId, long bookerId, bool accept);

        /// <summary>تکمیل رزرو توسط مالک (ownerUserId) یا ادمین (null) بعد از زمان نوبت.</summary>
        /// <summary>تکمیل با بدنه‌ی اختیاری مبلغ نهایی/دریافتی در محل؛ userId = مالک یا پرسنل انتخاب‌شده، null = ادمین.</summary>
        Task<BaseResultDto<CoachReserveVDto>> CompleteAsync(long id, long? userId, Application.Services.ReserveCompleteSrv.ReserveCompleteDto dto = null);
    }

    public interface ICoachReserveApprovalService
    {
        Task<BaseResultDto> ApproveAsync(long reserveId, long? ownerUserId, CancellationToken cancellationToken = default);
        Task<BaseResultDto> RejectAsync(long reserveId, string reason, long? ownerUserId, CancellationToken cancellationToken = default);
        /// <summary>لغو رزرو پرداخت‌شده و تکمیل‌نشده فقط توسط مالک مربی؛ ثبت اتمی درخواست بازپرداخت کامل برای بررسی ادمین.</summary>
        Task<BaseResultDto> CancelByOwnerAsync(long reserveId, string reason, long ownerUserId, CancellationToken cancellationToken = default);
        /// <summary>لغو توسط خود کاربر: تا ۱۲ ساعت قبل از نوبت با ثبت درخواست بازپرداخت کامل برای تأیید ادمین، بعد از آن بدون استحقاق بازپرداخت.</summary>
        Task<BaseResultDto> CancelByBookerAsync(long reserveId, long bookerId, CancellationToken cancellationToken = default);
        /// <summary>لغو توسط ادمین؛ refund = true کل مبلغ پرداخت‌شده را به کیف پول کاربر برمی‌گرداند.</summary>
        Task<BaseResultDto> CancelByAdminAsync(long reserveId, string reason, bool refund, CancellationToken cancellationToken = default, CancellationApproval approval = null);
        /// <summary>کار زمان‌بندی‌شده: رزروهای بی‌پاسخ ماندگار را لغو و پولشان را برمی‌گرداند.</summary>
        Task ExpireOverdueAsync(CancellationToken cancellationToken = default);
    }
}
