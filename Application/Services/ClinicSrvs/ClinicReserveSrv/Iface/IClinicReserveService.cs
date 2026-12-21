using Application.Services.VenueReservationSrv.Dto;
using System.Threading;
using Application.Common.Dto.Result;
using Application.Services.ReservationCancellationSrv;
using Application.Services.ClinicSrvs.ClinicReserveSrv.Dto;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ClinicSrvs.ClinicReserveSrv.Iface
{
    public interface IClinicReserveService
    {
        /// <summary>قیمت بسته (پیش‌پرداخت و باقی‌مانده) قبل از رزرو.</summary>
        Task<BaseResultDto<ClinicReserveQuoteDto>> QuoteAsync(long packageId, int mode);
        /// <summary>قیمت چند بسته‌ی یک رزرو (اولین = بسته‌ی اصلی).</summary>
        Task<BaseResultDto<ClinicReserveQuoteDto>> QuoteAsync(IReadOnlyList<long> packageIds, int mode);

        /// <summary>زمان‌های آزاد یک روز برای بسته‌ی انتخابی (ظرفیت، هم‌پوشانی و گرومر انتخابی در نظر گرفته می‌شود).</summary>
        Task<BaseResultDto<ClinicAvailabilityDto>> GetAvailabilityAsync(long clinicId, DateTime date, long packageId, long? assigneeUserId, IReadOnlyList<long> extraPackageIds = null);

        Task<BaseResultDto<ClinicReserveVDto>> CreateAsync(ClinicReserveInputDto dto, long bookerId);

        ClinicReservePage Search(ClinicReserveSearchInputDto input);
        Task<VenueReservationListPage> SearchUnifiedAsync(ClinicReserveSearchInputDto input, bool includeOnline, CancellationToken ct);

        /// <summary>bookerId / ownerUserId (هر کدام پر باشد) دسترسی را به همان کاربر محدود می‌کند؛ هر دو خالی = ادمین.</summary>
        Task<BaseResultDto<ClinicReserveVDto>> FindAsync(long id, long? bookerId, long? ownerUserId);

        /// <summary>جزئیات برای پنل اپراتور: فقط اگر رزرو پرداخت‌شده به همین پرسنل سپرده شده و او هنوز عضو فعال مرکز است؛ سهم‌های حسابداری صفر می‌شود.</summary>
        Task<BaseResultDto<ClinicReserveVDto>> FindForAssigneeAsync(long id, long userId);

        /// <summary>سپردن/عوض‌کردن/برداشتن پرسنل رزرو پرداخت‌شده توسط مالک (ownerUserId) یا ادمین (null)؛ null برای assigneeUserId = بدون پرسنل. پرسنل جدید پوش می‌گیرد.</summary>
        Task<BaseResultDto<ClinicReserveVDto>> AssignAsync(long id, long? assigneeUserId, long? ownerUserId);

        Task<BaseResultDto> SetRebateCodeAsync(long id, string rebateCode, long bookerId);
        Task<BaseResultDto> ClearRebateAsync(long id, long bookerId);
        Task<BaseResultDto> SetWalletAsync(long id, bool fromWallet, long bookerId);

        /// <summary>از PaymentService بعد از پرداخت موفق (یا پرداخت کامل با کیف پول) صدا زده می‌شود.</summary>
        Task<BaseResultDto> ClinicReservePaymentCallback(long? reserveId, bool fromWallet = false);

        /// <summary>پیشنهاد زمان آزاد توسط مالک مرکز. زمان رزرو با تأیید رزروکننده تغییر می‌کند.</summary>
        Task<BaseResultDto<ClinicReserveVDto>> RescheduleAsync(long id, DateTime newDoDate, long? ownerUserId);
        Task<BaseResultDto<ClinicReserveVDto>> DecideRescheduleAsync(long id, long proposalId, long bookerId, bool accept);

        /// <summary>تکمیل رزرو توسط مالک (ownerUserId) یا ادمین (null) بعد از زمان نوبت.</summary>
        /// <summary>تکمیل با بدنه‌ی اختیاری مبلغ نهایی/دریافتی در محل؛ userId = مالک یا پرسنل انتخاب‌شده، null = ادمین.</summary>
        Task<BaseResultDto<ClinicReserveVDto>> CompleteAsync(long id, long? userId, Application.Services.ReserveCompleteSrv.ReserveCompleteDto dto = null);
    }

    public interface IClinicReserveApprovalService
    {
        Task<BaseResultDto> ApproveAsync(long reserveId, long? ownerUserId, CancellationToken cancellationToken = default);
        Task<BaseResultDto> RejectAsync(long reserveId, string reason, long? ownerUserId, CancellationToken cancellationToken = default);
        /// <summary>لغو توسط خود کاربر: تا ۱۲ ساعت قبل از نوبت با ثبت درخواست بازپرداخت کامل برای تأیید ادمین، بعد از آن بدون استحقاق بازپرداخت.</summary>
        Task<BaseResultDto> CancelByBookerAsync(long reserveId, long bookerId, CancellationToken cancellationToken = default);
        /// <summary>لغو توسط ادمین؛ refund = true کل مبلغ پرداخت‌شده را به کیف پول کاربر برمی‌گرداند.</summary>
        Task<BaseResultDto> CancelByAdminAsync(long reserveId, string reason, bool refund, CancellationToken cancellationToken = default, CancellationApproval approval = null);
        /// <summary>کار زمان‌بندی‌شده: رزروهای بی‌پاسخ ماندگار را لغو و پولشان را برمی‌گرداند.</summary>
        Task ExpireOverdueAsync(CancellationToken cancellationToken = default);
    }
}
