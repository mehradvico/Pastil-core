using Application.Common.Dto.Result;
using Application.Common.Helpers;
using Application.Common.Interface;
using Application.Common.Service;
using Application.Services.Order.AddressSrv.Dto;
using Application.Services.Order.AddressSrv.iface;
using AutoMapper;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Content.AddressSrv
{
    public class AddressService : CommonSrv<Address, AddressDto>, IAddressService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly ICurrentUserHelper _currentUserHelper;
        private readonly ILogger<AddressService> _logger;
        public AddressService(IDataBaseContext _context, IMapper mapper, ICurrentUserHelper currentUserHelper, ILogger<AddressService> logger) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
            this._currentUserHelper = currentUserHelper;
            _logger = logger;
        }
        public override async Task<BaseResultDto<AddressDto>> InsertAsyncDto(AddressDto dto)
        {
            dto.UserId = _currentUserHelper.CurrentUser.UserId;

            if (!dto.IsSelected)
                dto.IsSelected = !await _context.Addresses.AnyAsync(s => s.UserId == dto.UserId && !s.Deleted);

            return await base.InsertAsyncDto(dto);
        }

        public async Task<BaseResultDto<AdminAddressVDto>> FindAdminAsyncDto(long id)
        {
            var address = await _context.Addresses
                .AsNoTracking()
                .Include(a => a.User)
                .Include(a => a.City)
                    .ThenInclude(city => city.State)
                .FirstOrDefaultAsync(a => a.Id == id && !a.Deleted);

            if (address == null)
                return new BaseResultDto<AdminAddressVDto>(false, mapper.Map<AdminAddressVDto>(address));

            return new BaseResultDto<AdminAddressVDto>(true, mapper.Map<AdminAddressVDto>(address));
        }

        public async Task<BaseResultDto> SelectAsync(long id, long userId)
        {
            var address = await _context.Addresses.AsTracking()
                .FirstOrDefaultAsync(s => s.Id == id && !s.Deleted);

            if (address == null || address.UserId != userId)
                return new BaseResultDto(false, Resource.Notification.AccessDenied);

            if (!address.IsSelected)
            {
                await _context.Addresses
                    .Where(s => s.UserId == userId && s.Id != id && s.IsSelected && !s.Deleted)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsSelected, false));

                address.IsSelected = true;
                _context.Addresses.Update(address);
                await _context.SaveChangesAsync();
            }

            return new BaseResultDto(true, Resource.Notification.Success);
        }

        public override BaseResultDto UpdateDto(AddressDto dto) => UpdateAddressAsync(dto).GetAwaiter().GetResult();

        public async Task<BaseResultDto> UpdateAddressAsync(AddressDto dto)
        {
            var validation = ModelHelper<AddressDto>.ModelErrors(dto);
            if (!validation.IsSuccess)
                return validation;

            var userId = _currentUserHelper.CurrentUser.UserId;
            try
            {
                await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.RepeatableRead);
                await _context.AcquireTransactionLockAsync($"address-edit:{userId}:{dto.Id}");

                var address = await _context.Addresses.IgnoreAutoIncludes().AsTracking()
                    .FirstOrDefaultAsync(s => s.Id == dto.Id && s.UserId == userId && !s.Deleted);
                if (address == null)
                    return new BaseResultDto(false, Resource.Notification.AccessDenied);

                dto.UserId = address.UserId;
                dto.IsSelected = address.IsSelected;
                if (!dto.HasBuildingNumber)
                    dto.BuildingNumber = address.BuildingNumber;
                mapper.Map(dto, address);

                var orders = _context.ProductOrders.Where(s => s.AddressId == address.Id);
                Address orderAddress = null;
                if (await orders.AnyAsync())
                {
                    // Orders keep a dedicated copy of the submitted address, hidden from the address book.
                    orderAddress = mapper.Map<Address>(dto);
                    orderAddress.Id = 0;
                    orderAddress.Deleted = true;
                    orderAddress.IsSelected = false;
                    _context.Addresses.Add(orderAddress);
                }

                await _context.SaveChangesAsync();
                if (orderAddress != null)
                    await orders.ExecuteUpdateAsync(s => s.SetProperty(x => x.AddressId, orderAddress.Id));

                await transaction.CommitAsync();
                return new BaseResultDto(true);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Could not update address {AddressId} for user {UserId}", dto.Id, userId);
                return new BaseResultDto(isSuccess: false, val: Resource.Notification.Unsuccess);
            }
        }
        public AddressSearchDto Search(AddressInputDto searchDto)
        {
            var query = _context.Addresses.Where(s => !s.Deleted).AsQueryable();
            query = query.Where(s => s.UserId == searchDto.UserId);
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

            return new AddressSearchDto(searchDto, query, mapper);
        }

        public AdminAddressSearchDto SearchAdmin(AdminAddressInputDto searchDto)
        {
            var query = _context.Addresses
                .AsNoTracking()
                .Where(address => !address.Deleted)
                .Include(address => address.User)
                .Include(address => address.City)
                    .ThenInclude(city => city.State)
                .AsQueryable();

            if (searchDto.UserId.HasValue)
                query = query.Where(address => address.UserId == searchDto.UserId.Value);

            if (searchDto.CityId.HasValue)
                query = query.Where(address => address.CityId == searchDto.CityId.Value);

            if (searchDto.StateId.HasValue)
                query = query.Where(address => address.City.StateId == searchDto.StateId.Value);

            if (!string.IsNullOrWhiteSpace(searchDto.PostalCode))
            {
                var postalCode = searchDto.PostalCode.Trim();
                query = query.Where(address =>
                    address.PostalCode != null &&
                    address.PostalCode.Contains(postalCode));
            }

            if (!string.IsNullOrWhiteSpace(searchDto.Q))
            {
                var q = searchDto.Q.Trim();
                query = query.Where(address =>
                    (address.Name != null && address.Name.Contains(q)) ||
                    (address.FirstName != null && address.FirstName.Contains(q)) ||
                    (address.LastName != null && address.LastName.Contains(q)) ||
                    (address.Phone != null && address.Phone.Contains(q)) ||
                    (address.Mobile != null && address.Mobile.Contains(q)) ||
                    (address.AddressValue != null && address.AddressValue.Contains(q)) ||
                    (address.PostalCode != null && address.PostalCode.Contains(q)) ||
                    (address.NationalCode != null && address.NationalCode.Contains(q)) ||
                    (address.User.FirstName != null && address.User.FirstName.Contains(q)) ||
                    (address.User.LastName != null && address.User.LastName.Contains(q)) ||
                    (address.User.Mobile != null && address.User.Mobile.Contains(q)) ||
                    (address.User.Email != null && address.User.Email.Contains(q)) ||
                    (address.City.Name != null && address.City.Name.Contains(q)) ||
                    (address.City.State.Name != null && address.City.State.Name.Contains(q)));
            }

            query = searchDto.SortBy switch
            {
                Common.Enumerable.SortEnum.Old => query.OrderBy(address => address.Id),
                _ => query.OrderByDescending(address => address.Id)
            };

            return new AdminAddressSearchDto(searchDto, query, mapper);
        }
    }
}
