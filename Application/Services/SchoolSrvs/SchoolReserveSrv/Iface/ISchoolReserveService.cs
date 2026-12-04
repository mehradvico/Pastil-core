using Application.Common.Dto.Result;
using Application.Services.ReservationCancellationSrv;
using Application.Common.Interface;
using Application.Services.SchoolSrvs.SchoolReserveSrv.Dto;
using Entities.Entities.SchoolField;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.SchoolSrvs.SchoolReserveSrv.Iface
{
    public interface ISchoolReserveService : ICommonSrv<SchoolReserve, SchoolReserveDto>
    {
        SchoolReserveSearchDto Search(SchoolReserveInputDto baseSearchDto);
        Task<BaseResultDto<SchoolReserveVDto>> FindAsyncVDto(long id);
        Task<BaseResultDto> UpdateCancelDto(SchoolReserveCancelDto dto, CancellationApproval approval = null);
        Task<BaseResultDto> UpdateStatusDto(SchoolReserveStatusDto dto);
        Task<BaseResultDto> CompleteByProviderAsync(long id, long ownedSchoolId, Application.Services.ReserveCompleteSrv.ReserveCompleteDto completion = null, long? actorUserId = null);
        /// <summary>ثبت «دوره شروع شد» برای ثبت‌نام پرداخت‌شده؛ بعد از آن لغو مشتری بسته است.</summary>
        Task<BaseResultDto> StartByProviderAsync(long id, long ownedSchoolId);
        Task<BaseResultDto> ApproveTransferAsync(long id, long userId, CancellationToken ct);
        Task<int?> GetRemainingCapacityAsync(long schoolCourseId);
        Task<BaseResultDto> SchoolReservePaymentCallback(long? reserveId, bool fromWallet = false);
        Task<BaseResultDto> SetRebateCodeAsyncDto(SchoolReserveRebateCodeDto dto);
        Task<BaseResultDto> ClearRebateCodeAsync(long id);
        Task<BaseResultDto> SetWalletAsyncDto(SchoolReserveWalletDto dto);

        // Hangfire recurring job - هر چند دقیقه یک‌بار جلسات زنده‌ی نزدیک به زمان شروع را پیدا
        // و برای همه‌ی ثبت‌نام‌کنندگان همان دوره پوش «کلاس شروع شد» می‌فرستد.
        Task SendClassStartingPushesAsync(CancellationToken cancellationToken);
    }
}
