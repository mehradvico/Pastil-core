using AngleSharp.Dom;
using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Helpers;
using Application.Common.Interface;
using Application.Common.Service;
using Application.Services.FinanceSrvs.UserBankCardSrv.Dto;
using Application.Services.FinanceSrvs.UserBankCardSrv.Iface;
using Application.Services.Setting.NoticeSrv;
using Application.Services.Setting.NoticeSrv.Dto;
using Application.Services.Setting.NoticeSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using Persistence.Security;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.UserBankCardSrv
{
    public class UserBankCardService : CommonSrv<UserBankCard, UserBankCardDto>, IUserBankCardService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly ICurrentUserHelper _currentUser;
        private readonly INoticeService _noticeService;
        public UserBankCardService(IDataBaseContext _context, ICurrentUserHelper currentUser, IMapper mapper, INoticeService noticeService) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
            this._currentUser = currentUser;
            this._noticeService = noticeService;
        }

        private IQueryable<UserBankCard> CardsWithOwner => _context.UserBankCards.AsNoTracking()
            .Include(c => c.User).ThenInclude(u => u.Provider).Include(c => c.BankCard).Where(c => !c.Deleted);

        public async Task<BaseResultDto<UserBankCardVDto>> FindAsyncVDto(long id)
        {
            var item = await CardsWithOwner.FirstOrDefaultAsync(s => s.Id == id);
            if (item != null)
                return new BaseResultDto<UserBankCardVDto>(true, mapper.Map<UserBankCardVDto>(item));
            return new BaseResultDto<UserBankCardVDto>(false, mapper.Map<UserBankCardVDto>(item));
        }

        public UserBankCardSearchDto Search(UserBankCardInputDto baseSearchDto)
        {
            var model = CardsWithOwner;
            if (baseSearchDto.UserId.HasValue)
            {
                model = model.Where(s => s.UserId == baseSearchDto.UserId);
            }
            if (baseSearchDto.Approved.HasValue)
            {
                model = model.Where(s => s.Approved == baseSearchDto.Approved.Value);
            }
            switch (baseSearchDto.SortBy)
            {
                case Common.Enumerable.SortEnum.New:
                    {
                        model = model.OrderByDescending(s => s.Id);
                        break;
                    }
                case Common.Enumerable.SortEnum.Old:
                    {
                        model = model.OrderBy(s => s.Id);
                        break;
                    }
                default:
                    break;
            }
            return new UserBankCardSearchDto(baseSearchDto, model, mapper);
        }

        public override async Task<BaseResultDto<UserBankCardDto>> InsertAsyncDto(UserBankCardDto dto)
        {
            try
            {
                var modelCheker = ModelHelper<UserBankCardDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                    return modelCheker;

                if (string.IsNullOrWhiteSpace(dto.CardHolderName))
                    return new BaseResultDto<UserBankCardDto>(isSuccess: false, val: Resource.Notification.PleaseEnterCardHolderName, data: dto);

                if (string.IsNullOrWhiteSpace(dto.CardNumber))
                    return new BaseResultDto<UserBankCardDto>(isSuccess: false, val: Resource.Notification.PleaseEnterCardNumber, data: dto);

                var cardNumber = new string(dto.CardNumber.Where(char.IsDigit).ToArray());

                if (cardNumber.Length != 16)
                    return new BaseResultDto<UserBankCardDto>(isSuccess: false, val: Resource.Notification.CartNumberMustBe16Digit, data: dto);

                var bin = cardNumber.Substring(0, 6);

                var bankCard = await _context.BankCards.AsNoTracking().FirstOrDefaultAsync(x => x.CardPrefix == bin);

                if (bankCard == null)
                    return new BaseResultDto<UserBankCardDto>(isSuccess: false, val: Resource.Notification.BankCartIsNotAvailable, data: dto);

                string shebaToStore = null;

                if (!string.IsNullOrWhiteSpace(dto.ShebaNumber))
                {
                    var shebaRaw = dto.ShebaNumber.Trim();

                    if (shebaRaw.StartsWith("IR", StringComparison.OrdinalIgnoreCase))
                        shebaRaw = shebaRaw.Substring(2);

                    shebaRaw = new string(shebaRaw.Where(char.IsDigit).ToArray());

                    if (shebaRaw.Length != 24)
                        return new BaseResultDto<UserBankCardDto>(isSuccess: false, val: Resource.Notification.ShebaNumberMustBe24Digit, data: dto);

                    shebaToStore = "IR" + shebaRaw;
                }

                // شماره کارت رمزشده ذخیره می‌شود و با رمزنگاری تصادفی نمی‌شود روی آن برابری زد؛ چک تکراری با شاخص کور (HMAC) انجام می‌شود.
                var cardHash = SensitiveDataProtector.BlindIndex(cardNumber);
                var duplicate = cardHash != null
                    ? await _context.UserBankCards.AnyAsync(x => !x.Deleted && x.CardNumberHash == cardHash)
                    : await _context.UserBankCards.AnyAsync(x => !x.Deleted && x.CardNumber == cardNumber);

                if (duplicate)
                    return new BaseResultDto<UserBankCardDto>(isSuccess: false, val: Resource.Notification.DuplicateValue, data: dto);

                var item = mapper.Map<UserBankCard>(dto);
                item.CardNumber = cardNumber;
                item.CardNumberHash = cardHash;
                item.ShebaNumber = shebaToStore;
                item.BankCardId = bankCard.Id;

                item.CreateDate = DateTime.Now;
                item.LastUpdateDate = item.CreateDate;
                item.Approved = false;
                item.AdminDetail = null;

                await _context.UserBankCards.AddAsync(item);
                await _context.SaveChangesAsync();
                await _noticeService.CreateAsync(new NoticeCreateDto { Label = NoticeTypeLabels.UserBankCardSubmitted, ActorUserId = item.UserId, ReferenceType = "UserBankCard", ReferenceId = item.Id, DeduplicationKey = $"{NoticeTypeLabels.UserBankCardSubmitted}:{item.Id}" });

                return new BaseResultDto<UserBankCardDto>(true, mapper.Map<UserBankCardDto>(item));
            }
            catch (Exception ex)
            {
                return new BaseResultDto<UserBankCardDto>(false, Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex), dto);
            }
        }

        public override BaseResultDto UpdateDto(UserBankCardDto dto) => UpdateCardDetails(dto, approve: false);

        private BaseResultDto UpdateCardDetails(UserBankCardDto dto, bool approve, DateTime? reviewedVersion = null)
        {
            try
            {
                var modelCheker = ModelHelper<UserBankCardDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                    return modelCheker;

                var item = _context.UserBankCards.AsNoTracking().FirstOrDefault(x => x.Id == dto.Id && !x.Deleted);

                if (item == null)
                    return new BaseResultDto(isSuccess: false, val: Resource.Notification.NothingFound);

                if (reviewedVersion.HasValue && item.LastUpdateDate != reviewedVersion.Value)
                    return new BaseResultDto(false, "مشخصات کارت تغییر کرده است. فهرست کارت‌ها را به‌روز کنید و مشخصات جدید را بررسی کنید.");

                // The approval action already verified the reviewer's admin permission for this request.
                if (!approve && _currentUser.CurrentUser.RoleEnum != RoleEnum.Admin.ToString())
                {
                    if (item.UserId != _currentUser.CurrentUser.UserId)
                        return new BaseResultDto(isSuccess: false, val: Resource.Notification.AccessDenied);

                    if (item.LastUpdateDate != item.CreateDate &&
                        !_context.Providers.Any(p => p.UserId == item.UserId && !p.Deleted))
                        return new BaseResultDto(isSuccess: false, val: Resource.Notification.EditIsNotAvailable);
                }

                if (string.IsNullOrWhiteSpace(dto.CardHolderName))
                    return new BaseResultDto(false, Resource.Notification.PleaseEnterCardHolderName);

                string shebaToStore = null;

                if (!string.IsNullOrWhiteSpace(dto.ShebaNumber))
                {
                    var shebaRaw = dto.ShebaNumber.Trim();

                    if (shebaRaw.StartsWith("IR", StringComparison.OrdinalIgnoreCase))
                        shebaRaw = shebaRaw.Substring(2);

                    shebaRaw = new string(shebaRaw.Where(char.IsDigit).ToArray());

                    if (shebaRaw.Length != 24)
                        return new BaseResultDto(isSuccess: false, val: Resource.Notification.ShebaNumberMustBe24Digit);

                    shebaToStore = "IR" + shebaRaw;
                }

                // شماره کارت: قبلاً مقدار خام بدنه بدون هیچ اعتبارسنجی روی رکورد می‌نشست (mapper.Map). حالا مثل ثبت اولیه
                // نرمال/اعتبارسنجی می‌شود (۱۶ رقم، BIN، تکراری‌نبودن) و شاخص کورش هم به‌روز می‌شود.
                var finalCardNumber = item.CardNumber;
                var finalBankCardId = item.BankCardId;
                if (!string.IsNullOrWhiteSpace(dto.CardNumber))
                {
                    var requestedCard = new string(dto.CardNumber.Where(char.IsDigit).ToArray());
                    if (requestedCard.Length != 16)
                        return new BaseResultDto(isSuccess: false, val: Resource.Notification.CartNumberMustBe16Digit);

                    if (requestedCard != item.CardNumber)
                    {
                        var requestedBankCard = _context.BankCards.AsNoTracking().FirstOrDefault(x => x.CardPrefix == requestedCard.Substring(0, 6));
                        if (requestedBankCard == null)
                            return new BaseResultDto(isSuccess: false, val: Resource.Notification.BankCartIsNotAvailable);

                        var requestedHash = SensitiveDataProtector.BlindIndex(requestedCard);
                        var duplicateCard = requestedHash != null
                            ? _context.UserBankCards.Any(x => !x.Deleted && x.Id != item.Id && x.CardNumberHash == requestedHash)
                            : _context.UserBankCards.Any(x => !x.Deleted && x.Id != item.Id && x.CardNumber == requestedCard);
                        if (duplicateCard)
                            return new BaseResultDto(isSuccess: false, val: Resource.Notification.DuplicateValue);

                        finalCardNumber = requestedCard;
                        finalBankCardId = requestedBankCard.Id;
                    }
                }

                var now = DateTime.Now;
                var updatedAt = now > item.LastUpdateDate ? now : item.LastUpdateDate.AddTicks(1);
                var hash = SensitiveDataProtector.BlindIndex(finalCardNumber);
                var holder = dto.CardHolderName.Trim();
                var updated = _context.UserBankCards.Where(c => c.Id == item.Id && c.UserId == item.UserId &&
                        !c.Deleted && c.LastUpdateDate == item.LastUpdateDate)
                    .ExecuteUpdate(set => set.SetProperty(c => c.CardHolderName, holder)
                        .SetProperty(c => c.CardNumber, finalCardNumber)
                        .SetProperty(c => c.CardNumberHash, hash)
                        .SetProperty(c => c.BankCardId, finalBankCardId)
                        .SetProperty(c => c.ShebaNumber, shebaToStore)
                        .SetProperty(c => c.LastUpdateDate, updatedAt)
                        .SetProperty(c => c.Approved, approve)
                        .SetProperty(c => c.AdminDetail, (string)null));
                if (updated == 0)
                    return new BaseResultDto(false, "اطلاعات کارت تغییر کرده است. کارت را دوباره باز کنید.");
                return new BaseResultDto(isSuccess: true);
            }
            catch (Exception ex)
            {
                return new BaseResultDto(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex));
            }
        }

        public async Task<BaseResultDto> UpdateAsyncDto(UserBankCardDto dto)
        {
            var result = UpdateDto(dto);
            if (result.IsSuccess)
                await _noticeService.CreateAsync(new NoticeCreateDto { Label = NoticeTypeLabels.UserBankCardUpdated, ActorUserId = _currentUser.CurrentUser.UserId, ReferenceType = "UserBankCard", ReferenceId = dto.Id, DeduplicationKey = $"{NoticeTypeLabels.UserBankCardUpdated}:{dto.Id}:{DateTime.UtcNow.Ticks}" });
            return result;
        }

        public async Task<BaseResultDto> UpdateUserBankCardApproveAsyncDto(UserBankCardApproveDto dto)
        {
            try
            {
                var modelCheker = ModelHelper<UserBankCardApproveDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                    return modelCheker;

                if (dto.CardDetails != null)
                {
                    if (!dto.Approved || !dto.LastUpdateDate.HasValue)
                        return new BaseResultDto(false, Resource.Notification.InvalidData);
                    if (string.IsNullOrWhiteSpace(dto.CardDetails.CardNumber))
                        return new BaseResultDto(false, Resource.Notification.PleaseEnterCardNumber);

                    return UpdateCardDetails(new UserBankCardDto
                    {
                        Id = dto.Id,
                        CardNumber = dto.CardDetails.CardNumber,
                        ShebaNumber = dto.CardDetails.ShebaNumber,
                        CardHolderName = dto.CardDetails.CardHolderName
                    }, approve: true, reviewedVersion: dto.LastUpdateDate);
                }

                if (!dto.Approved && string.IsNullOrWhiteSpace(dto.AdminDetail))
                    return new BaseResultDto(isSuccess: false, val: Resource.Notification.PleaseEnterTheAdminDetail);

                var cards = _context.UserBankCards.Where(x => x.Id == dto.Id && !x.Deleted);
                var version = dto.LastUpdateDate ?? await cards.Select(x => (DateTime?)x.LastUpdateDate).FirstOrDefaultAsync();
                if (!version.HasValue)
                    return new BaseResultDto(false, Resource.Notification.NothingFound);

                var detail = dto.Approved ? null : dto.AdminDetail.Trim();
                var updated = await cards.Where(x => x.LastUpdateDate == version.Value)
                    .ExecuteUpdateAsync(set => set.SetProperty(x => x.Approved, dto.Approved)
                        .SetProperty(x => x.AdminDetail, detail));
                if (updated == 0)
                    return new BaseResultDto(false, "مشخصات کارت تغییر کرده است. فهرست کارت‌ها را به‌روز کنید و مشخصات جدید را بررسی کنید.");

                return new BaseResultDto(isSuccess: true);
            }
            catch (Exception ex)
            {
                return new BaseResultDto(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex));
            }
        }
    }
}
