using AngleSharp.Dom;
using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Helpers;
using Application.Common.Service;
using Application.Services.Order.DeliverySrv;
using Application.Services.Order.DeliverySrv.Dto;
using Application.Services.Order.DeliverySrv.iface;
using Application.Services.Setting.BaseDetailSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Entities.Entities.ShippingField;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using Application.Common.Interface;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Content.DeliverySrv
{
    public class DeliveryService : CommonSrv<Delivery, DeliveryDto>, IDeliveryService
    {
        private static readonly string[] DeliveryTypeLabels = System.Enum.GetNames<DeliveryTypeEnum>()
            .Except(StoreShippingRules.RetiredTypeLabels)
            .ToArray();
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly IBaseDetailService _baseDetailService;
        public DeliveryService(IDataBaseContext _context, IMapper mapper, IBaseDetailService baseDetailService) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
            this._baseDetailService = baseDetailService;
        }


        public DeliverySearchDto Search(DeliveryInputDto searchDto, bool activeDeliveryTypesOnly = false)
        {
            var query = _context.Deliveries.WithoutRetiredTypes()
                .Include(s => s.DeliveryType)
                .Include(s => s.City)
                .Include(s => s.State)
                .Include(s => s.Store)
                .Where(s => !s.Deleted);
            if (activeDeliveryTypesOnly)
            {
                query = query.Where(s => s.DeliveryType.Active);
            }
            if (searchDto.StoreId.HasValue)
            {
                query = query.Where(s => s.StoreId == searchDto.StoreId.Value);
            }
            if (searchDto.DeliveryTypeEnum.HasValue)
            {
                query = query.Where(s => s.DeliveryType.Label == searchDto.DeliveryTypeEnum.ToString());
            }
            if (searchDto.SortBy != Common.Enumerable.SortEnum.Default)
            {
                switch (searchDto.SortBy)
                {
                    case Common.Enumerable.SortEnum.Default:
                        {
                            query = query.OrderByDescending(s => s.Id);
                            break;
                        }
                    case Common.Enumerable.SortEnum.New:
                        {
                            query = query.OrderByDescending(s => s.Id);
                            break;
                        }
                    case Common.Enumerable.SortEnum.Old:
                        {
                            query = query.OrderBy(s => s.Id);
                            break;
                        }
                    default:
                        break;
                }
            }

            return new DeliverySearchDto(searchDto, query, mapper);
        }

        public virtual async Task<BaseResultDto<DeliveryVDto>> FindAsyncVDto(long id)
        {
            var item = await _context.Deliveries
                .WithoutRetiredTypes()
                .Include(s => s.DeliveryType)
                .Include(s => s.City)
                    .ThenInclude(s => s.State)
                .Include(s => s.State)
                .Include(s => s.Store)
                    .ThenInclude(s => s.Picture)
                .FirstOrDefaultAsync(s => s.Id == id && !s.Deleted);
            if (item != null)
                return new BaseResultDto<DeliveryVDto>(true, mapper.Map<DeliveryVDto>(item));
            return new BaseResultDto<DeliveryVDto>(false, mapper.Map<DeliveryVDto>(item));
        }

        public async Task<BaseResultDto<DeliveryVDto>> FindForStoreAsync(long id, long storeId)
        {
            var item = await _context.Deliveries
                .WithoutRetiredTypes()
                .Include(s => s.DeliveryType)
                .Include(s => s.City)
                    .ThenInclude(s => s.State)
                .Include(s => s.State)
                .Include(s => s.Store)
                    .ThenInclude(s => s.Picture)
                .FirstOrDefaultAsync(s =>
                    s.Id == id &&
                    s.StoreId == storeId &&
                    s.DeliveryType.Active &&
                    !s.Deleted);

            return item == null
                ? new BaseResultDto<DeliveryVDto>(false, Resource.Notification.DeliveryNotFoundOrNotBelongToStore, null)
                : new BaseResultDto<DeliveryVDto>(true, mapper.Map<DeliveryVDto>(item));
        }

        public override async Task<BaseResultDto<DeliveryDto>> InsertAsyncDto(DeliveryDto dto)
        {
            if (await RetiredDeliveryType(dto.DeliveryTypeId).AnyAsync())
                return new BaseResultDto<DeliveryDto>(false, Resource.Notification.DeliveryTypeInvalid, dto);

            return await base.InsertAsyncDto(dto);
        }

        public override BaseResultDto UpdateDto(DeliveryDto dto)
        {
            if (RetiredDeliveryType(dto.DeliveryTypeId).Any() ||
                _context.Deliveries.Any(item => item.Id == dto.Id && StoreShippingRules.RetiredTypeLabels.Contains(item.DeliveryType.Label)))
            {
                return new BaseResultDto(false, Resource.Notification.DeliveryTypeInvalid);
            }

            return base.UpdateDto(dto);
        }

        private IQueryable<Code> RetiredDeliveryType(long typeId) =>
            _context.Codes.Where(code => code.Id == typeId && StoreShippingRules.RetiredTypeLabels.Contains(code.Label));

        public async Task<BaseResultDto<DeliveryDto>> InsertForStoreAsync(DeliveryDto dto, long storeId)
        {
            var validation = await ValidateForStoreAsync(dto, storeId);
            if (validation != null)
                return new BaseResultDto<DeliveryDto>(false, validation, dto);

            dto.Id = 0;
            dto.StoreId = storeId;
            dto.Deleted = false;
            return await base.InsertAsyncDto(dto);
        }

        public async Task<BaseResultDto> UpdateForStoreAsync(DeliveryDto dto, long storeId)
        {
            var item = await _context.Deliveries
                .WithoutRetiredTypes()
                .AsTracking()
                .FirstOrDefaultAsync(s => s.Id == dto.Id && s.StoreId == storeId && s.DeliveryType.Active && !s.Deleted);

            if (item == null)
                return new BaseResultDto(false, Resource.Notification.DeliveryNotFoundOrNotBelongToStore);

            var validation = await ValidateForStoreAsync(dto, storeId);
            if (validation != null)
                return new BaseResultDto(false, validation);

            item.DeliveryTypeId = dto.DeliveryTypeId;
            item.BasePrice = dto.AfterRent ? 0 : dto.BasePrice;
            item.MinPriceForFree = dto.MinPriceForFree;
            item.MinCountForFree = dto.MinCountForFree;
            item.MaxDays = dto.MaxDays;
            item.CityId = dto.CityId;
            item.StateId = dto.StateId;
            item.Active = dto.Active;
            item.AfterRent = dto.AfterRent;
            item.ShippingProvider = dto.ShippingProvider;
            item.LivePricing = dto.LivePricing;
            item.AllowPrepaid = dto.AllowPrepaid;
            item.AllowReceiverPay = dto.AllowReceiverPay;

            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }

        public async Task<BaseResultDto> DeleteForStoreAsync(long id, long storeId)
        {
            var item = await _context.Deliveries
                .AsTracking()
                .FirstOrDefaultAsync(s => s.Id == id && s.StoreId == storeId && !s.Deleted);

            if (item == null)
                return new BaseResultDto(false, Resource.Notification.DeliveryNotFoundOrNotBelongToStore);

            item.Deleted = true;
            item.Active = false;
            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }

        public async Task<BaseResultDto<List<DeliveryTypeOptionDto>>> GetDeliveryTypesAsync()
        {
            var items = await _context.Codes
                .AsNoTracking()
                .Where(s => s.Active && DeliveryTypeLabels.Contains(s.Label))
                .OrderBy(s => s.Priority)
                .ThenBy(s => s.Id)
                .Select(s => new DeliveryTypeOptionDto
                {
                    Id = s.Id,
                    Name = s.Name,
                    Label = s.Label,
                    Priority = s.Priority
                })
                .ToListAsync();

            return items.Any()
                ? new BaseResultDto<List<DeliveryTypeOptionDto>>(true, items)
                : new BaseResultDto<List<DeliveryTypeOptionDto>>(
                    false,
                    Resource.Notification.DeliveryNoActiveTypesConfigured,
                    items);
        }

        private async Task<string> ValidateForStoreAsync(DeliveryDto dto, long storeId)
        {
            if (storeId <= 0)
                return Resource.Notification.DeliveryNoActiveStoreForCurrentUser;
            if (dto.DeliveryTypeId <= 0 ||
                !await _context.Codes.AnyAsync(s =>
                    s.Id == dto.DeliveryTypeId &&
                    s.Active &&
                    DeliveryTypeLabels.Contains(s.Label)))
                return Resource.Notification.DeliveryTypeInvalid;
            if (dto.BasePrice < 0 || dto.MinPriceForFree < 0 || dto.MinCountForFree < 0 || dto.MaxDays < 0)
                return Resource.Notification.DeliveryCostCountDaysCannotBeNegative;
            if (!System.Enum.IsDefined(dto.ShippingProvider))
                return Resource.Notification.DeliveryShippingProviderInvalid;
            if (dto.LivePricing && dto.ShippingProvider == Entities.Entities.ShippingField.ShippingProviderEnum.None)
                return Resource.Notification.DeliveryProviderRequiredForLivePricing;
            if (!dto.AllowPrepaid && !dto.AllowReceiverPay && !dto.AfterRent)
                return Resource.Notification.DeliveryAtLeastOnePaymentModeRequired;
            var typeLabel = await _context.Codes.Where(c => c.Id == dto.DeliveryTypeId).Select(c => c.Label).FirstOrDefaultAsync();
            if (dto.ShippingProvider == ShippingProviderEnum.Tipax)
            {
                if (typeLabel != StoreShippingRules.TipaxLabel || !dto.LivePricing)
                    return Resource.Notification.DeliveryShippingProviderInvalid;
                if (!dto.AllowPrepaid && !dto.AllowReceiverPay)
                    return Resource.Notification.DeliveryAtLeastOnePaymentModeRequired;
                dto.AfterRent = false;
                dto.BasePrice = 0;
            }
            else if (StoreShippingRules.IsStorePriced(typeLabel))
            {
                if (dto.LivePricing || dto.ShippingProvider != Entities.Entities.ShippingField.ShippingProviderEnum.None)
                    return Resource.Notification.DeliveryStorePricedNoLive;
                if (!dto.AfterRent && dto.BasePrice <= 0)
                    return Resource.Notification.DeliveryStorePricedPriceRequired;
                if (typeLabel == StoreShippingRules.AloPeykLabel)
                {
                    if (dto.CityId.HasValue)
                    {
                        var cityName = await _context.Cities.Where(c => c.Id == dto.CityId.Value).Select(c => c.Name).FirstOrDefaultAsync();
                        if (!StoreShippingRules.IsTehran(cityName))
                            return Resource.Notification.DeliveryAloPeykTehranOnly;
                    }
                    else if (dto.StateId.HasValue)
                    {
                        var stateName = await _context.States.Where(c => c.Id == dto.StateId.Value).Select(c => c.Name).FirstOrDefaultAsync();
                        if (!StoreShippingRules.IsTehran(stateName))
                            return Resource.Notification.DeliveryAloPeykTehranOnly;
                    }
                }
            }
            if (dto.CityId.HasValue &&
                !await _context.Cities.AnyAsync(s => s.Id == dto.CityId.Value))
                return Resource.Notification.DeliverySelectedCityInvalid;
            if (dto.StateId.HasValue &&
                !await _context.States.AnyAsync(s => s.Id == dto.StateId.Value))
                return Resource.Notification.DeliverySelectedStateInvalid;
            if (dto.CityId.HasValue && dto.StateId.HasValue &&
                !await _context.Cities.AnyAsync(s =>
                    s.Id == dto.CityId.Value && s.StateId == dto.StateId.Value))
                return Resource.Notification.DeliveryCityNotInSelectedState;

            return null;
        }

        public BaseResultDto GetDeliveries(Cart cart, long? storeId)
        {
            var result = new List<DeliveryResultVDto>();
            var deliveries = _context.Deliveries.Include(s => s.DeliveryDistance).Include(s => s.DeliveryType)
                .AvailableForStore(cart.CartStores.FirstOrDefault(s => s.StoreId == storeId), cart.Address);
            foreach (var item in deliveries)
            {
                var newItem = GetDelivery(cart, item, storeId);
                if (newItem != null)
                {
                    result.Add(newItem);
                }
            }
            result = result.OrderBy(s => s.DeliveryPrice).ToList();
            return new BaseResultDto<List<DeliveryResultVDto>>(result.Any(), result);
        }
        public DeliveryResultVDto GetDelivery(Cart cart, long deliveryId, long? storeId)
        {
            var delivery = _context.Deliveries.Include(s => s.DeliveryDistance).Include(s => s.DeliveryType)
                .AvailableForStore(cart.CartStores.FirstOrDefault(s => s.StoreId == storeId), cart.Address).FirstOrDefault(s => s.Id == deliveryId);
            if (delivery != null)
            {
                return GetDelivery(cart, delivery, storeId);
            }
            else
            {
                return null;
            }
        }

        public DeliveryResultVDto GetDelivery(Cart cart, Delivery delivery, long? storeId)
        {
            var cartStore = cart.CartStores.FirstOrDefault(s => s.StoreId == storeId);
            if (cartStore == null || delivery.ShippingProvider == ShippingProviderEnum.Tipax)
            {
                return null;
            }
            var newItem = mapper.Map<DeliveryResultVDto>(delivery);
            newItem.DeliveryPrice = delivery.BasePrice;
            bool isFree = false;
            if (delivery.MinPriceForFree > 0 && delivery.MinCountForFree > 0 && delivery.MinCountForFree <= cart.ItemCount && cartStore.Price >= delivery.MinPriceForFree)
            {
                newItem.DeliveryPrice = 0;
                isFree = true;
            }
            if (isFree == false && delivery.DeliveryDistance != null && delivery.DeliveryDistance.Any() && cart.Address?.Location != null)
            {
                var storeLocation = mapper.Map<Point>(_baseDetailService.GetBaseDetails().Location);
                var distance = storeLocation.Distance(cart.Address.Location);
                var distanceItem = delivery.DeliveryDistance.FirstOrDefault(s => s.FromD <= distance && s.ToD >= distance);
                if (distanceItem != null)
                {
                    newItem.DeliveryPrice = distanceItem.Price;
                }
                else
                {
                    return null;
                }
            }
            else if (isFree == false)
            {
                newItem.DeliveryPrice = delivery.BasePrice;
            }

            if (newItem.DeliveryPrice > 0)
            {
                newItem.DeliveryPriceString = newItem.DeliveryPrice.ToCurency();
            }
            else if (isFree == false && delivery.AfterRent)
            {
                newItem.DeliveryPriceString = Resource.Lang.AfterRent;
            }
            else
            {
                newItem.DeliveryPriceString = Resource.Lang.Free;
            }
            if (newItem.MaxDays > 0)
            {
                newItem.MaxDaysString = string.Format(Resource.Pattern.DeliveryDays, newItem.MaxDays);
            }
            else
            {
                newItem.MaxDaysString = Resource.Lang.ImmediateDelivery;
            }
            if (delivery.MinCountForFree > 0 && delivery.MinPriceForFree > 0)
            {
                newItem.MinPriceForFreeString = string.Format(Resource.Pattern.DeliveryFreeShippingAbovePriceAndCount, delivery.MinPriceForFree.ToCurency(), delivery.MinCountForFree);
            }
            else if (delivery.MinPriceForFree > 0)
            {
                newItem.MinPriceForFreeString = string.Format(Resource.Pattern.DeliveryFreeShippingAbovePrice, delivery.MinPriceForFree.ToCurency());
            }
            else if (delivery.MinCountForFree > 0)
            {
                newItem.MinPriceForFreeString = string.Format(Resource.Pattern.DeliveryFreeShippingAboveCount, delivery.MinCountForFree);
            }
            return newItem;
        }


    }
}
