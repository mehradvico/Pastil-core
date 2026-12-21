using Application.Common.Dto.Result;
using Application.Services.ConsultationSrvs.ConsultationOwnerSrv;
using Application.Common.Helpers;
using Application.Common.Service;
using Application.Services.FinanceSrvs.SettlementSrv.Dto;
using Application.Services.FinanceSrvs.SettlementSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.SettlementSrv
{
    /// <summary>
    /// واریز ماندهٔ خالصِ ردیف‌های تسویه‌نشدهٔ یک ارائه‌دهنده پس از کسر بدهی از اعتبار.
    /// </summary>
    public class SettlementService : CommonSrv<Settlement, SettlementDto>, ISettlementService
    {
        private const int MarkBatchSize = 500;

        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;

        public SettlementService(IDataBaseContext _context, IMapper mapper) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
        }

        /// <summary>خطای قاعده‌ی کسب‌وکار؛ پیامش مستقیم به ادمین برمی‌گردد و تراکنش برگردانده می‌شود.</summary>
        private sealed class SettlementRuleException : Exception
        {
            public SettlementRuleException(string message) : base(message) { }
        }

        public async Task<BaseResultDto<SettlementVDto>> FindAsyncVDto(long id)
        {
            var item = await WithDetails().FirstOrDefaultAsync(s => s.Id == id);
            return new BaseResultDto<SettlementVDto>(item != null, mapper.Map<SettlementVDto>(item));
        }

        public async Task<BaseResultDto<List<SettlementItemVDto>>> GetItemsAsync(long settlementId)
        {
            var settlement = await _context.Settlements.AsNoTracking().Where(s => s.Id == settlementId)
                .Select(s => new { s.Kind, s.ProviderId }).FirstOrDefaultAsync();
            if (settlement == null)
                return new BaseResultDto<List<SettlementItemVDto>>(false, Resource.Notification.NothingFound, null);

            var items = new List<SettlementItemVDto>();
            var kinds = settlement.Kind == SettlementKindEnum.ProviderNet
                ? SettlementSources.ActivityKinds : new[] { settlement.Kind };
            foreach (var kind in kinds)
                await AddReceiptItemsAsync(items, settlementId, kind);
            if (settlement.ProviderId.HasValue)
                items.AddRange(await DirectConsultationReceiptItemsAsync(settlementId, settlement.ProviderId.Value));
            items.AddRange(await _context.Set<ReservationTransferSettlement>().AsNoTracking().Where(s => s.CashSettlementId == settlementId)
                .Select(s => new SettlementItemVDto { Type = "TransferCash", Code = s.ReserveId.ToString(),
                    VenueName = "وصول حضوری کسری پیش‌پرداخت", ProviderShare = -s.ReceivedAmount }).ToListAsync());
            return new BaseResultDto<List<SettlementItemVDto>>(true, items);
        }

        private async Task AddReceiptItemsAsync(List<SettlementItemVDto> items, long settlementId, SettlementKindEnum kind)
        {
            switch (kind)
            {
                case SettlementKindEnum.Groomer:
                    items.AddRange(await _context.SettlementGroomers.AsNoTracking()
                        .Where(l => l.SettlementId == settlementId)
                        .OrderBy(l => l.Id)
                        .Select(l => new SettlementItemVDto
                        {
                            Type = "Groomer",
                            Code = l.GroomerReserve.ReserveCode,
                            VenueName = l.GroomerReserve.Groomer.Name,
                            BookerFullName = (l.GroomerReserve.Booker.FirstName + " " + l.GroomerReserve.Booker.LastName).Trim(),
                            PaymentPrice = l.GroomerReserve.PaymentPrice,
                            SiteShare = l.GroomerReserve.SiteShare,
                            ProviderShare = l.GroomerReserve.ProviderShare,
                        }).ToListAsync());
                    break;

                case SettlementKindEnum.Clinic:
                    items.AddRange(await _context.SettlementClinics.AsNoTracking()
                        .Where(l => l.SettlementId == settlementId)
                        .OrderBy(l => l.Id)
                        .Select(l => new SettlementItemVDto
                        {
                            Type = "Clinic",
                            Code = l.ClinicReserve.ReserveCode,
                            VenueName = l.ClinicReserve.Clinic.Name,
                            BookerFullName = (l.ClinicReserve.Booker.FirstName + " " + l.ClinicReserve.Booker.LastName).Trim(),
                            PaymentPrice = l.ClinicReserve.PaymentPrice,
                            SiteShare = l.ClinicReserve.SiteShare,
                            ProviderShare = l.ClinicReserve.ProviderShare,
                        }).ToListAsync());
                    items.AddRange(await _context.SettlementConsultations.AsNoTracking()
                        .Where(l => l.SettlementId == settlementId && l.ConsultationPurchase.ClinicId != null)
                        .OrderBy(l => l.Id)
                        .Select(l => new SettlementItemVDto
                        {
                            Type = "Consultation",
                            Kind = SettlementKindEnum.Clinic,
                            Code = l.ConsultationPurchase.PurchaseCode,
                            VenueName = l.ConsultationPurchase.Clinic.Name,
                            BookerFullName = (l.ConsultationPurchase.User.FirstName + " " + l.ConsultationPurchase.User.LastName).Trim(),
                            PaymentPrice = l.ConsultationPurchase.PaymentPrice,
                            SiteShare = l.ConsultationPurchase.SiteShare,
                            ProviderShare = l.ConsultationPurchase.ProviderShare,
                        }).ToListAsync());
                    break;

                case SettlementKindEnum.Coach:
                    items.AddRange(await _context.SettlementCoaches.AsNoTracking()
                        .Where(l => l.SettlementId == settlementId)
                        .OrderBy(l => l.Id)
                        .Select(l => new SettlementItemVDto
                        {
                            Type = "Coach",
                            Code = l.CoachReserve.ReserveCode,
                            VenueName = l.CoachReserve.Coach.Name,
                            BookerFullName = (l.CoachReserve.Booker.FirstName + " " + l.CoachReserve.Booker.LastName).Trim(),
                            PaymentPrice = l.CoachReserve.PaymentPrice,
                            SiteShare = l.CoachReserve.SiteShare,
                            ProviderShare = l.CoachReserve.ProviderShare,
                        }).ToListAsync());
                    items.AddRange(await _context.SettlementConsultations.AsNoTracking()
                        .Where(l => l.SettlementId == settlementId && l.ConsultationPurchase.CoachId != null)
                        .OrderBy(l => l.Id)
                        .Select(l => new SettlementItemVDto
                        {
                            Type = "Consultation",
                            Kind = SettlementKindEnum.Coach,
                            Code = l.ConsultationPurchase.PurchaseCode,
                            VenueName = l.ConsultationPurchase.Coach.Name,
                            BookerFullName = (l.ConsultationPurchase.User.FirstName + " " + l.ConsultationPurchase.User.LastName).Trim(),
                            PaymentPrice = l.ConsultationPurchase.PaymentPrice,
                            SiteShare = l.ConsultationPurchase.SiteShare,
                            ProviderShare = l.ConsultationPurchase.ProviderShare,
                        }).ToListAsync());
                    break;

                case SettlementKindEnum.Store:
                    var orderRows = await _context.SettlementStores.AsNoTracking()
                        .Where(l => l.SettlementId == settlementId)
                        .OrderBy(l => l.Id)
                        .Select(l => new
                        {
                            l.ProductOrderId,
                            Code = l.ProductOrder.OrderCode,
                            BookerFullName = ((l.ProductOrder.User.FirstName ?? "") + " " + (l.ProductOrder.User.LastName ?? "")).Trim(),
                            PaymentPrice = l.ProductOrder.PaymentPrice,
                            SiteShare = l.ProductOrder.SiteShare - l.ProductOrder.ProductOrderStores.Where(s => !s.Deleted).Sum(s => s.DeliveryPrice),
                            DeliveryPrice = l.ProductOrder.ProductOrderStores.Where(s => !s.Deleted).Sum(s => s.DeliveryPrice),
                            ProviderShare = l.ProductOrder.StoreShare,
                        }).ToListAsync();
                    var orderIds = orderRows.Select(o => o.ProductOrderId).ToList();
                    var orderStores = await _context.ProductOrderStores.AsNoTracking()
                        .Where(s => orderIds.Contains(s.ProductOrderId) && !s.Deleted)
                        .Select(s => new { s.ProductOrderId, s.Store.Name }).ToListAsync();
                    var storeNames = orderStores.GroupBy(s => s.ProductOrderId)
                        .ToDictionary(g => g.Key, g => string.Join("، ", g.Select(s => s.Name).Distinct()));
                    items.AddRange(orderRows.Select(o => new SettlementItemVDto
                    {
                        Type = "Order",
                        Code = o.Code,
                        VenueName = storeNames.GetValueOrDefault(o.ProductOrderId),
                        BookerFullName = o.BookerFullName,
                        PaymentPrice = o.PaymentPrice,
                        SiteShare = o.SiteShare,
                        DeliveryPrice = o.DeliveryPrice,
                        ProviderShare = o.ProviderShare,
                    }));
                    break;

                case SettlementKindEnum.Pansion:
                    items.AddRange(await _context.SettlementReservations.AsNoTracking()
                        .Where(link => link.SettlementId == settlementId && link.PansionReserveId != null)
                        .OrderBy(link => link.Id)
                        .Select(link => new SettlementItemVDto {
                            Type = "Pansion", Code = link.PansionReserve.ReserveCode, VenueName = link.PansionReserve.Pansion.Name,
                            BookerFullName = (link.PansionReserve.Booker.FirstName + " " + link.PansionReserve.Booker.LastName).Trim(),
                            PaymentPrice = link.PansionReserve.PaymentPrice, SiteShare = link.PansionReserve.SiteShare, ProviderShare = link.PansionReserve.ProviderShare,
                        }).ToListAsync());
                    break;
                case SettlementKindEnum.School:
                    items.AddRange(await _context.SettlementReservations.AsNoTracking()
                        .Where(link => link.SettlementId == settlementId && link.SchoolReserveId != null)
                        .OrderBy(link => link.Id)
                        .Select(link => new SettlementItemVDto {
                            Type = "School", Code = link.SchoolReserve.ReserveCode, VenueName = link.SchoolReserve.SchoolCourse.School.Name,
                            BookerFullName = (link.SchoolReserve.Booker.FirstName + " " + link.SchoolReserve.Booker.LastName).Trim(),
                            PaymentPrice = link.SchoolReserve.PaymentPrice, SiteShare = link.SchoolReserve.SiteShare, ProviderShare = link.SchoolReserve.ProviderShare,
                        }).ToListAsync());
                    break;
            }
        }

        private Task<List<SettlementItemVDto>> DirectConsultationReceiptItemsAsync(long settlementId, long providerId)
        {
            var purchases = ConsultationReservationQuery.Classify(_context.ConsultationPurchases.AsNoTracking()
                .Where(purchase => purchase.ProviderId == providerId));
            return (from link in _context.SettlementReservations.AsNoTracking()
                    where link.SettlementId == settlementId
                    join row in purchases on link.ConsultationPurchaseId equals (long?)row.Purchase.Id
                    orderby link.Id
                    select new SettlementItemVDto
                    {
                        Type = "Consultation", Kind = row.Kind, Code = row.Purchase.PurchaseCode,
                        VenueName = row.VenueName, BookerFullName = (row.Purchase.User.FirstName + " " + row.Purchase.User.LastName).Trim(),
                        PaymentPrice = row.Purchase.PaymentPrice, SiteShare = row.Purchase.SiteShare, ProviderShare = row.Purchase.ProviderShare,
                    }).ToListAsync();
        }

        public SettlementSearchDto Search(SettlementInputDto baseSearchDto) => Search(baseSearchDto, includeCombined: true);

        private SettlementSearchDto Search(SettlementInputDto baseSearchDto, bool includeCombined)
        {
            baseSearchDto ??= new SettlementInputDto();
            var model = WithDetails();

            if (baseSearchDto.ProviderId.HasValue)
                model = model.Where(s => s.ProviderId == baseSearchDto.ProviderId.Value);
            if (baseSearchDto.Kind.HasValue)
                model = FilterByKind(model, baseSearchDto.Kind.Value, includeCombined);
            if (baseSearchDto.StoreId.HasValue)
                model = model.Where(s => s.StoreId == baseSearchDto.StoreId.Value);

            model = baseSearchDto.SortBy == Common.Enumerable.SortEnum.Old
                ? model.OrderBy(s => s.Id)
                : model.OrderByDescending(s => s.Id);
            return new SettlementSearchDto(baseSearchDto, model, mapper);
        }

        private IQueryable<Settlement> WithDetails()
        {
            return _context.Settlements
                .Include(s => s.UserBankCard)
                .Include(s => s.Store)
                .Include(s => s.Provider).ThenInclude(p => p.User);
        }

        private IQueryable<Settlement> FilterByKind(IQueryable<Settlement> query, SettlementKindEnum kind, bool includeCombined)
        {
            if (!includeCombined || !SettlementSources.ActivityKinds.Contains(kind))
                return query.Where(s => s.Kind == kind);

            var linked = kind switch
            {
                SettlementKindEnum.Store => _context.SettlementStores.Select(l => l.SettlementId),
                SettlementKindEnum.Groomer => _context.SettlementGroomers.Select(l => l.SettlementId),
                SettlementKindEnum.Clinic => _context.SettlementClinics.Select(l => l.SettlementId).Concat(
                    _context.SettlementConsultations.Where(l => l.ConsultationPurchase.ClinicId != null).Select(l => l.SettlementId)),
                SettlementKindEnum.Coach => _context.SettlementCoaches.Select(l => l.SettlementId).Concat(
                    _context.SettlementConsultations.Where(l => l.ConsultationPurchase.CoachId != null).Select(l => l.SettlementId)),
                _ => _context.SettlementReservations.Where(l =>
                    (kind == SettlementKindEnum.Pansion && l.PansionReserveId != null) ||
                    (kind == SettlementKindEnum.School && l.SchoolReserveId != null) ||
                    (kind == SettlementKindEnum.Consultation && l.ConsultationPurchaseId != null)).Select(l => l.SettlementId),
            };
            var cashKind = kind.ToString().ToLowerInvariant();
            var directConsultationIds = ConsultationReservationQuery.Classify(_context.ConsultationPurchases)
                .Where(row => row.Purchase.ProviderId != null && (kind == SettlementKindEnum.Consultation || row.Kind == kind))
                .Select(row => (long?)row.Purchase.Id);
            var legacyLinks = _context.SettlementReservations.Where(link => directConsultationIds.Contains(link.ConsultationPurchaseId))
                .Select(link => link.SettlementId);
            var isConsultationActivity = kind is SettlementKindEnum.Clinic or SettlementKindEnum.Coach or SettlementKindEnum.Consultation;
            return query.Where(s => s.Kind == kind || (s.Kind == SettlementKindEnum.ProviderNet && (linked.Contains(s.Id) ||
                _context.Set<ReservationTransferSettlement>().Any(c => c.CashSettlementId == s.Id && c.Kind == cashKind))) ||
                (isConsultationActivity && legacyLinks.Contains(s.Id)));
        }

        public async Task<SettlementSearchDto> SearchForVenueAsync(SettlementInputDto input, SettlementKindEnum kind, long? venueId, long? userId = null)
        {
            input ??= new SettlementInputDto();
            input.StoreId = null;
            input.ProviderId = null;
            input.Kind = kind;

            if (!venueId.HasValue)
            {
                input.ProviderId = -1;
                return Search(input);
            }

            var providerId = await VenueProviderIdAsync(kind, venueId.Value);
            if (providerId.HasValue)
            {
                input.ProviderId = providerId;
                return Search(input, includeCombined: await IsProviderOwnerAsync(providerId.Value, userId));
            }

            if (kind == SettlementKindEnum.Groomer)
            {
                input.ProviderId = -1;
                return Search(input);
            }

            if (kind == SettlementKindEnum.Clinic)
            {
                input.ProviderId = -1;
                return Search(input);
            }
            if (kind == SettlementKindEnum.Coach || kind == SettlementKindEnum.School || kind == SettlementKindEnum.Pansion)
            {
                input.ProviderId = -1;
                return Search(input);
            }
            input.StoreId = venueId;
            return Search(input);
        }

        public async Task<SettlementSearchDto> SearchForProviderUserAsync(SettlementInputDto input, SettlementKindEnum kind, long userId)
        {
            input ??= new SettlementInputDto();
            input.StoreId = null;
            input.Kind = kind;
            var providerId = await _context.Providers.AsNoTracking()
                .Where(p => p.UserId == userId && !p.Deleted).Select(p => (long?)p.Id).FirstOrDefaultAsync();
            input.ProviderId = providerId ?? -1;
            return Search(input, includeCombined: true);
        }

        public async Task<bool> BelongsToProviderUserAsync(long settlementId, SettlementKindEnum kind, long userId)
        {
            return await FilterByKind(_context.Settlements.AsNoTracking(), kind, includeCombined: true)
                .AnyAsync(s => s.Id == settlementId && s.Provider.UserId == userId && !s.Provider.Deleted);
        }

        public async Task<bool> BelongsToVenueAsync(long settlementId, SettlementKindEnum kind, long? venueId, long? userId = null)
        {
            if (!venueId.HasValue)
                return false;

            var settlement = await _context.Settlements.AsNoTracking()
                .Where(x => x.Id == settlementId)
                .Select(x => new { x.Kind, x.ProviderId, x.StoreId })
                .FirstOrDefaultAsync();
            if (settlement == null)
                return false;

            if (settlement.Kind == kind && kind == SettlementKindEnum.Store && settlement.StoreId == venueId)
                return true;

            var providerId = await VenueProviderIdAsync(kind, venueId.Value);
            if (!providerId.HasValue || settlement.ProviderId != providerId)
                return false;
            return settlement.Kind == kind || (settlement.Kind == SettlementKindEnum.ProviderNet &&
                await IsProviderOwnerAsync(providerId.Value, userId) &&
                await FilterByKind(_context.Settlements.AsNoTracking(), kind, includeCombined: true).AnyAsync(s => s.Id == settlementId));
        }

        private Task<bool> IsProviderOwnerAsync(long providerId, long? userId) => userId.HasValue
            ? _context.Providers.AsNoTracking().AnyAsync(p => p.Id == providerId && p.UserId == userId.Value && !p.Deleted)
            : Task.FromResult(false);

        private async Task<long?> VenueProviderIdAsync(SettlementKindEnum kind, long venueId)
        {
            return kind switch
            {
                SettlementKindEnum.Groomer => await _context.Groomers.AsNoTracking().Where(g => g.Id == venueId).Select(g => g.ProviderId).FirstOrDefaultAsync(),
                SettlementKindEnum.Clinic => await _context.Clinics.AsNoTracking().Where(g => g.Id == venueId).Select(g => g.ProviderId).FirstOrDefaultAsync(),
                SettlementKindEnum.Coach => await _context.Coaches.AsNoTracking().Where(g => g.Id == venueId).Select(g => g.ProviderId).FirstOrDefaultAsync(),
                SettlementKindEnum.School => await _context.Schools.AsNoTracking().Where(g => g.Id == venueId).Select(g => g.ProviderId).FirstOrDefaultAsync(),
                SettlementKindEnum.Pansion => await _context.Pansions.AsNoTracking().Where(g => g.Id == venueId).Select(g => g.ProviderId).FirstOrDefaultAsync(),
                _ => await _context.Stores.AsNoTracking().Where(s => s.Id == venueId).Select(s => s.ProviderId).FirstOrDefaultAsync(),
            };
        }

        public override async Task<BaseResultDto<SettlementDto>> InsertAsyncDto(SettlementDto dto)
        {
            try
            {
                var modelCheker = ModelHelper<SettlementDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                    return modelCheker;

                if ((dto.StoreId ?? 0) != 0 || (dto.ProviderId ?? 0) <= 0)
                    return new BaseResultDto<SettlementDto>(false, Resource.Notification.SettlementRequiresProvider, dto);

                if (!dto.Kind.HasValue || !Enum.IsDefined(dto.Kind.Value))
                    return new BaseResultDto<SettlementDto>(false, Resource.Notification.SettlementKindInvalid, dto);

                var kind = dto.Kind.Value;
                var isCombined = kind == SettlementKindEnum.ProviderNet;
                if (isCombined && string.IsNullOrWhiteSpace(dto.PreviewToken))
                    throw new SettlementRuleException(Resource.Notification.SettlementItemsChanged);
                if (isCombined && string.IsNullOrWhiteSpace(dto.TrackingCode))
                    throw new SettlementRuleException("کد رهگیری واریز را وارد کنید.");

                await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
                await _context.AcquireTransactionLockAsync($"ProviderSettlement:{dto.ProviderId.Value}");

                var provider = await _context.Providers.AsNoTracking()
                    .Where(x => x.Id == dto.ProviderId.Value && !x.Deleted)
                    .Select(x => new { x.Id, x.UserId })
                    .FirstOrDefaultAsync();
                if (provider == null)
                    return new BaseResultDto<SettlementDto>(false, Resource.Notification.ProviderNotFound, dto);

                var cardIsValid = await _context.UserBankCards.AsNoTracking()
                    .AnyAsync(c => c.Id == dto.UserBankCardId && c.UserId == provider.UserId && c.Approved && !c.Deleted);
                if (!cardIsValid)
                    return new BaseResultDto<SettlementDto>(false, Resource.Notification.SettlementBankCardInvalid, dto);

                var item = new Settlement
                {
                    ProviderId = provider.Id,
                    Kind = kind,
                    UserBankCardId = dto.UserBankCardId,
                    TrackingCode = string.IsNullOrWhiteSpace(dto.TrackingCode) ? null : dto.TrackingCode.Trim(),
                    CreateDate = DateTime.Now,
                    PaidPrice = 0,
                    ItemCount = 0,
                };
                await _context.Settlements.AddAsync(item);
                await _context.SaveChangesAsync();

                var rows = new List<SettlementPreviewItem>();
                var contributingKinds = new List<SettlementKindEnum>();
                foreach (var activity in SettlementSources.ActivityKinds)
                {
                    var poolRows = await SettlePoolAsync(item.Id, provider.Id, activity);
                    if (poolRows.Count == 0) continue;
                    if (!isCombined && activity != kind)
                        throw new SettlementRuleException("این ارائه‌دهنده خارج از بخش انتخاب‌شده موارد تسویه‌نشده دارد. تسویه را از صفحهٔ حساب ارائه‌دهنده بررسی کنید.");
                    contributingKinds.Add(activity);
                    rows.AddRange(poolRows.Select(row => row with { Activity = activity }));
                }
                if (rows.Count == 0)
                    throw new SettlementRuleException(Resource.Notification.SettlementNothingToSettle);
                if (!string.IsNullOrWhiteSpace(dto.PreviewToken)
                    && !string.Equals(dto.PreviewToken, SettlementPreviewSnapshot.Create(provider.Id, kind, rows), StringComparison.OrdinalIgnoreCase))
                    throw new SettlementRuleException(Resource.Notification.SettlementItemsChanged);
                var balance = SettlementPreviewSnapshot.GetBalance(rows);
                if (balance.Net < 0)
                    throw new SettlementRuleException("ارائه‌دهنده به پاستیل بدهکار است. بدهی از اعتبار رزروها و سفارش‌های بعدی کسر می‌شود.");
                if (balance.Net == 0)
                    throw new SettlementRuleException("ماندهٔ حساب صفر است و مبلغی برای واریز وجود ندارد.");

                item.Kind = contributingKinds.Count == 1 && contributingKinds[0] != SettlementKindEnum.Consultation
                    ? contributingKinds[0] : SettlementKindEnum.ProviderNet;
                item.PaidPrice = balance.Net;
                item.ItemCount = rows.Count;
                await _context.SaveChangesAsync();

                await transaction.CommitAsync();
                return new BaseResultDto<SettlementDto>(true, mapper.Map<SettlementDto>(item));
            }
            catch (SettlementRuleException ex)
            {
                return new BaseResultDto<SettlementDto>(false, ex.Message, dto);
            }
            catch (Exception ex)
            {
                return new BaseResultDto<SettlementDto>(false, ExceptionResultHelper.ToClientMessage(ex), dto);
            }
        }

        private async Task<List<SettlementPreviewItem>> SettlePoolAsync(long settlementId, long providerId, SettlementKindEnum kind)
        {
            var items = await (kind switch
            {
                SettlementKindEnum.Store => SettleStorePoolAsync(settlementId, providerId),
                SettlementKindEnum.Groomer => SettleGroomerPoolAsync(settlementId, providerId),
                SettlementKindEnum.Clinic => SettleClinicPoolAsync(settlementId, providerId),
                SettlementKindEnum.Coach => SettleCoachPoolAsync(settlementId, providerId),
                SettlementKindEnum.School => SettleSchoolPoolAsync(settlementId, providerId),
                SettlementKindEnum.Pansion => SettlePansionPoolAsync(settlementId, providerId),
                SettlementKindEnum.Consultation => SettleProviderConsultationsAsync(settlementId, providerId, kind),
                _ => throw new SettlementRuleException(Resource.Notification.SettlementKindInvalid),
            });
            if (kind is SettlementKindEnum.Clinic or SettlementKindEnum.Coach)
                items.AddRange(await SettleProviderConsultationsAsync(settlementId, providerId, kind));
            var cashKind = kind.ToString().ToLowerInvariant();
            var cash = await _context.Set<ReservationTransferSettlement>().AsTracking().Where(s =>
                s.Kind == cashKind && s.CashProviderId == providerId && s.CashReceivedBy.HasValue && s.CashSettlementId == null).ToListAsync();
            foreach (var receipt in cash)
            {
                receipt.CashSettlementId = settlementId;
                items.Add(new SettlementPreviewItem("TransferCash", receipt.TransferId.ToString(System.Globalization.CultureInfo.InvariantCulture), -receipt.ReceivedAmount, 0));
            }
            return items;
        }

        /// <summary>رزروهای تکمیل‌شده‌ی تسویه‌نشده‌ی همه‌ی آرایشگاه‌های ارائه‌دهنده (حذف‌شده‌ها هم: پولشان هنوز بدهی است).</summary>
        private async Task<List<SettlementPreviewItem>> SettleGroomerPoolAsync(long settlementId, long providerId)
        {
            var groomerIds = await _context.Groomers.AsNoTracking()
                .Where(g => g.ProviderId == providerId)
                .Select(g => g.Id)
                .ToListAsync();
            if (groomerIds.Count == 0)
                return new List<SettlementPreviewItem>();

            var reserves = await SettlementSources.GroomerReserves(_context, groomerIds)
                .Where(r => !r.Permitted).Select(r => new { r.Id, r.ProviderShare, r.SiteShare }).ToListAsync();

            var complete = (int)Application.Services.GroomerSrvs.GroomerReserveSrv.GroomerReserveStatusEnum.Complete;
            await MarkAsync(reserves.Select(x => x.Id), ids => SettlementSources.GroomerReserves(_context, groomerIds)
                .Where(r => ids.Contains(r.Id) && !r.Permitted && r.IsReserved && !r.IsCancel && r.Status == complete)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Permitted, true)));

            var links = reserves.Select(x => new SettlementGroomer { SettlementId = settlementId, GroomerReserveId = x.Id }).ToList();
            await _context.SettlementGroomers.AddRangeAsync(links);
            await _context.SaveChangesAsync();

            return reserves.Select(x => new SettlementPreviewItem("Groomer", x.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), x.ProviderShare, x.SiteShare)).ToList();
        }

        private async Task<List<SettlementPreviewItem>> SettleClinicPoolAsync(long settlementId, long providerId)
        {
            var clinicIds = await _context.Clinics.AsNoTracking()
                .Where(g => g.ProviderId == providerId)
                .Select(g => g.Id)
                .ToListAsync();
            if (clinicIds.Count == 0)
                return new List<SettlementPreviewItem>();

            var reserves = await SettlementSources.ClinicReserves(_context, clinicIds)
                .Where(r => !r.Permitted).Select(r => new { r.Id, r.ProviderShare, r.SiteShare }).ToListAsync();

            var complete = (int)Application.Services.ClinicSrvs.ClinicReserveSrv.ClinicReserveStatusEnum.Complete;
            await MarkAsync(reserves.Select(x => x.Id), ids => SettlementSources.ClinicReserves(_context, clinicIds)
                .Where(r => ids.Contains(r.Id) && !r.Permitted && r.IsReserved && !r.IsCancel && r.Status == complete)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Permitted, true)));


            var consultations = await SettlementSources.ClinicConsultationPurchases(_context, clinicIds)
                .Where(p => !p.Permitted).Select(p => new { p.Id, p.ProviderShare, p.SiteShare }).ToListAsync();
            var consultationCompleted = (int)Common.Enumerable.ConsultationPurchaseStatusEnum.Completed;
            await MarkAsync(consultations.Select(x => x.Id), ids => SettlementSources.ClinicConsultationPurchases(_context, clinicIds)
                .Where(p => ids.Contains(p.Id) && !p.Permitted && p.Status == consultationCompleted)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Permitted, true)));
            await _context.SettlementConsultations.AddRangeAsync(consultations.Select(x => new SettlementConsultation { SettlementId = settlementId, ConsultationPurchaseId = x.Id }));

            var links = reserves.Select(x => new SettlementClinic { SettlementId = settlementId, ClinicReserveId = x.Id }).ToList();
            await _context.SettlementClinics.AddRangeAsync(links);
            await _context.SaveChangesAsync();

            return reserves.Select(x => new SettlementPreviewItem("Clinic", x.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), x.ProviderShare, x.SiteShare))
                .Concat(consultations.Select(x => new SettlementPreviewItem("Consultation", x.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), x.ProviderShare, x.SiteShare))).ToList();
        }
        private async Task<List<SettlementPreviewItem>> SettleCoachPoolAsync(long settlementId, long providerId)
        {
            var coachIds = await _context.Coaches.AsNoTracking()
                .Where(g => g.ProviderId == providerId)
                .Select(g => g.Id)
                .ToListAsync();
            if (coachIds.Count == 0)
                return new List<SettlementPreviewItem>();

            var reserves = await SettlementSources.CoachReserves(_context, coachIds)
                .Where(r => !r.Permitted).Select(r => new { r.Id, r.ProviderShare, r.SiteShare }).ToListAsync();

            var complete = (int)Application.Services.CoachSrvs.CoachReserveSrv.CoachReserveStatusEnum.Complete;
            await MarkAsync(reserves.Select(x => x.Id), ids => SettlementSources.CoachReserves(_context, coachIds)
                .Where(r => ids.Contains(r.Id) && !r.Permitted && r.IsReserved && !r.IsCancel && r.Status == complete)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Permitted, true)));


            var consultations = await SettlementSources.CoachConsultationPurchases(_context, coachIds)
                .Where(p => !p.Permitted).Select(p => new { p.Id, p.ProviderShare, p.SiteShare }).ToListAsync();
            var consultationCompleted = (int)Common.Enumerable.ConsultationPurchaseStatusEnum.Completed;
            await MarkAsync(consultations.Select(x => x.Id), ids => SettlementSources.CoachConsultationPurchases(_context, coachIds)
                .Where(p => ids.Contains(p.Id) && !p.Permitted && p.Status == consultationCompleted)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Permitted, true)));
            await _context.SettlementConsultations.AddRangeAsync(consultations.Select(x => new SettlementConsultation { SettlementId = settlementId, ConsultationPurchaseId = x.Id }));

            var links = reserves.Select(x => new SettlementCoach { SettlementId = settlementId, CoachReserveId = x.Id }).ToList();
            await _context.SettlementCoaches.AddRangeAsync(links);
            await _context.SaveChangesAsync();

            return reserves.Select(x => new SettlementPreviewItem("Coach", x.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), x.ProviderShare, x.SiteShare))
                .Concat(consultations.Select(x => new SettlementPreviewItem("Consultation", x.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), x.ProviderShare, x.SiteShare))).ToList();
        }

        /// <summary>ثبت‌نام‌های تسویه‌نشده‌ی همه‌ی مدرسه‌های ارائه‌دهنده (حذف‌شده‌ها هم: پولشان هنوز بدهی است).</summary>
        private async Task<List<SettlementPreviewItem>> SettleProviderConsultationsAsync(long settlementId, long providerId, SettlementKindEnum kind)
        {
            var purchases = SettlementSources.ProviderConsultationPurchases(_context, new[] { providerId });
            var kindIds = ConsultationReservationQuery.Classify(purchases)
                .Where(row => row.Kind == kind).Select(row => row.Purchase.Id);
            var eligible = purchases.Where(p => kindIds.Contains(p.Id) && !p.Permitted
                && !_context.SettlementReservations.Any(l => l.ConsultationPurchaseId == p.Id));
            var rows = await eligible.Select(p => new { p.Id, p.ProviderShare, p.SiteShare }).ToListAsync();
            await MarkAsync(rows.Select(p => p.Id), ids => eligible.Where(p => ids.Contains(p.Id))
                .ExecuteUpdateAsync(setters => setters.SetProperty(p => p.Permitted, true)));
            await _context.SettlementReservations.AddRangeAsync(rows.Select(p => new SettlementReservation {
                SettlementId = settlementId, ConsultationPurchaseId = p.Id }));
            await _context.SaveChangesAsync();
            return rows.Select(p => new SettlementPreviewItem(
                "Consultation", p.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), p.ProviderShare, p.SiteShare)).ToList();
        }

        private async Task<List<SettlementPreviewItem>> SettleSchoolPoolAsync(long settlementId, long providerId)
        {
            var schools = await SettlementSources.ProviderSchoolReserves(_context, providerId)
                .Where(r => !r.Permitted).Select(r => new { r.Id, r.ProviderShare, r.SiteShare }).ToListAsync();
            if (schools.Count == 0)
                return new List<SettlementPreviewItem>();

            await MarkAsync(schools.Select(x => x.Id), ids => SettlementSources.ProviderSchoolReserves(_context, providerId)
                .Where(r => ids.Contains(r.Id) && !r.Permitted && r.IsReserved && ((!r.IsCancel && r.StatusId == (int)Application.Common.Enumerable.Code.SchoolReserveStatusEnum.Complete) || (r.IsCancel && r.ProviderShare > 0)))
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Permitted, true)));

            var links = schools.Select(x => new SettlementReservation { SettlementId = settlementId, SchoolReserveId = x.Id }).ToList();
            await _context.SettlementReservations.AddRangeAsync(links);
            await _context.SaveChangesAsync();
            return schools.Select(x => new SettlementPreviewItem("School", x.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), x.ProviderShare, x.SiteShare)).ToList();
        }

        /// <summary>رزروهای تسویه‌نشده‌ی همه‌ی پانسیون‌های ارائه‌دهنده (حذف‌شده‌ها هم: پولشان هنوز بدهی است).</summary>
        private async Task<List<SettlementPreviewItem>> SettlePansionPoolAsync(long settlementId, long providerId)
        {
            var pansions = await SettlementSources.ProviderPansionReserves(_context, providerId)
                .Where(r => !r.Permitted).Select(r => new { r.Id, r.ProviderShare, r.SiteShare }).ToListAsync();
            if (pansions.Count == 0)
                return new List<SettlementPreviewItem>();

            var pansionComplete = (long)Common.Enumerable.Code.PansionReserveStatusEnum.PansionReserveState_Complete;
            var pansionNotRequired = (int)Common.Enumerable.Code.PansionReserveOwnerDecisionEnum.NotRequired;
            var pansionApproved = (int)Common.Enumerable.Code.PansionReserveOwnerDecisionEnum.Approved;
            await MarkAsync(pansions.Select(x => x.Id), ids => SettlementSources.ProviderPansionReserves(_context, providerId)
                .Where(r => ids.Contains(r.Id) && !r.Permitted && r.IsReserved && !r.IsCancel && r.StatusId == pansionComplete
                            && (r.OwnerDecision == pansionNotRequired || r.OwnerDecision == pansionApproved))
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Permitted, true)));

            var links = pansions.Select(x => new SettlementReservation { SettlementId = settlementId, PansionReserveId = x.Id }).ToList();
            await _context.SettlementReservations.AddRangeAsync(links);
            await _context.SaveChangesAsync();
            return pansions.Select(x => new SettlementPreviewItem("Pansion", x.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), x.ProviderShare, x.SiteShare)).ToList();
        }

        /// <summary>سفارش‌های تسویه‌نشده‌ی همه‌ی فروشگاه‌های ارائه‌دهنده.</summary>
        private async Task<List<SettlementPreviewItem>> SettleStorePoolAsync(long settlementId, long providerId)
        {
            var storeIds = await _context.Stores.AsNoTracking()
                .Where(s => s.ProviderId == providerId)
                .Select(s => s.Id)
                .ToListAsync();
            if (storeIds.Count == 0)
                return new List<SettlementPreviewItem>();

            var orders = await SettlementSources.StoreOrders(_context, storeIds)
                .Where(o => !o.Permitted && !_context.SettlementStores.Any(l => l.ProductOrderId == o.Id)).Select(o => new { o.Id, o.StoreShare,
                    SiteShare = o.SiteShare - o.ProductOrderStores.Where(s => !s.Deleted).Sum(s => s.DeliveryPrice),
                    DeliveryPrice = o.ProductOrderStores.Where(s => !s.Deleted).Sum(s => s.DeliveryPrice) }).ToListAsync();

            await MarkAsync(orders.Select(x => x.Id), ids => SettlementSources.StoreOrders(_context, storeIds)
                .Where(o => ids.Contains(o.Id) && !o.Permitted && !o.Deleted && !_context.SettlementStores.Any(l => l.ProductOrderId == o.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Permitted, true)));

            var links = orders.Select(x => new SettlementStore { SettlementId = settlementId, ProductOrderId = x.Id }).ToList();
            await _context.SettlementStores.AddRangeAsync(links);
            await _context.SaveChangesAsync();

            return orders.Select(x => new SettlementPreviewItem("Order", x.Id, x.StoreShare, x.SiteShare, x.DeliveryPrice)).ToList();
        }

        /// <summary>ردیف‌ها را دسته‌دسته Permitted می‌کند؛ اگر تعداد تغییر‌یافته با تعداد خواسته‌شده نخواند، تسویه لغو می‌شود.</summary>
        private static async Task MarkAsync<TId>(IEnumerable<TId> ids, Func<List<TId>, Task<int>> mark)
        {
            foreach (var batch in ids.Chunk(MarkBatchSize))
            {
                var batchIds = batch.ToList();
                var affected = await mark(batchIds);
                if (affected != batchIds.Count)
                    throw new SettlementRuleException(Resource.Notification.SettlementItemsChanged);
            }
        }
    }
}
