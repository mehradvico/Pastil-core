using Application.Common.Dto.Result;
using Application.Common.Helpers;
using Application.Common.Enumerable.Code;
using Application.Common.Service;
using Application.Services.PansionSrvs.PansionPetSrv.Dto;
using Application.Services.PansionSrvs.PansionPetSrv.Iface;
using Application.Services.PansionSrvs.PansionSrv.Dto;
using AutoMapper;
using Entities.Entities;
using Entities.Entities.PansionField;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.PansionSrvs.PansionPetSrv
{
    public class PansionPetService : CommonSrv<PansionPet, PansionPetDto>, IPansionPetService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        public PansionPetService(IDataBaseContext _context, IMapper mapper) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
        }

        public async Task<BaseResultDto<PansionPetVDto>> FindAsyncVDto(long id)
        {
            var item = await _context.PansionPets.Include(s => s.Pet).FirstOrDefaultAsync(s => s.Id == id && !s.Deleted);
            if (item != null)
            {
                return new BaseResultDto<PansionPetVDto>(true, mapper.Map<PansionPetVDto>(item));
            }
            return new BaseResultDto<PansionPetVDto>(false, mapper.Map<PansionPetVDto>(item));
        }

        public PansionPetSearchDto Search(PansionPetInputDto baseSearchDto)
        {
            var model = _context.PansionPets.Include(s => s.Pet).Include(s => s.Pansion).AsQueryable().Where(s => !s.Deleted && !s.Pansion.Deleted);

            if (baseSearchDto.OwnerUserId.HasValue)
            {
                var owned = Application.Services.PansionSrvs.PansionOwnershipSrv.PansionOwnershipService.OwnedPansionIds(_context, baseSearchDto.OwnerUserId.Value, false);
                model = model.Where(s => owned.Contains(s.PansionId));
            }
            if (baseSearchDto.ProviderId.HasValue)
            {
                model = model.Where(s => s.Pansion.ProviderId == baseSearchDto.ProviderId.Value);
            }
            if (baseSearchDto.PansionId.HasValue)
            {
                model = model.Where(s => s.PansionId == baseSearchDto.PansionId.Value);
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
            return new PansionPetSearchDto(baseSearchDto, model, mapper);
        }

        public override async Task<BaseResultDto<PansionPetDto>> InsertAsyncDto(PansionPetDto dto)
        {
            try
            {
                var error = await ValidateRateAsync(dto);
                if (error != null)
                {
                    return new BaseResultDto<PansionPetDto>(false, error, dto);
                }
                var item = mapper.Map<PansionPet>(dto);
                await _context.PansionPets.AddAsync(item);
                await _context.SaveChangesAsync();
                return new BaseResultDto<PansionPetDto>(true, mapper.Map<PansionPetDto>(item));


            }
            catch (Exception ex)
            {
                return new BaseResultDto<PansionPetDto>(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex), data: dto);
            }
        }

        public async Task<BaseResultDto> UpdateRateAsync(PansionPetDto dto)
        {
            var item = await _context.PansionPets.AsTracking().FirstOrDefaultAsync(x => x.Id == dto.Id && !x.Deleted);
            if (item == null)
            {
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            }
            dto.PansionId = item.PansionId;
            dto.PetId = item.PetId;
            var error = await ValidateRateAsync(dto, item);
            if (error != null)
            {
                return new BaseResultDto(false, error);
            }
            item.PetSize = dto.PetSize;
            item.PansionPrice = dto.PansionPrice;
            item.InfectiousPrice = dto.InfectiousPrice;
            item.TherapeuticPrice = dto.TherapeuticPrice;
            item.SchoolPrice = dto.SchoolPrice;
            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }

        private async Task<string> ValidateRateAsync(PansionPetDto dto, PansionPet current = null)
        {
            var profile = await _context.Pansions.AsNoTracking()
                .Where(p => p.Id == dto.PansionId && !p.Deleted)
                .Select(p => new { p.IsDaycare, p.OffersNormalBoarding, p.IsInfectious, p.IsNonInfectiousCare })
                .FirstOrDefaultAsync();
            if (profile == null)
                return Resource.Notification.NothingFound;
            if (string.IsNullOrWhiteSpace(dto.PetSize))
            {
                dto.PetSize = null;
            }
            else
            {
                dto.PetSize = VenuePetSizes.One(dto.PetSize);
                if (dto.PetSize == null)
                {
                    return Resource.Notification.PansionPetSizeInvalid;
                }
            }
            double?[] prices = { dto.PansionPrice, dto.InfectiousPrice, dto.TherapeuticPrice, dto.SchoolPrice };
            if (prices.Any(price => price.HasValue && (!double.IsFinite(price.Value) || price.Value < 0)))
                return Resource.Notification.PansionPetPriceInvalid;

            dto.PansionPrice = profile.OffersNormalBoarding ? Positive(dto.PansionPrice) : current?.PansionPrice;
            dto.InfectiousPrice = profile.IsInfectious
                ? Positive(dto.InfectiousPrice ?? current?.InfectiousPrice) : current?.InfectiousPrice;
            dto.TherapeuticPrice = profile.IsNonInfectiousCare
                ? Positive(dto.TherapeuticPrice ?? current?.TherapeuticPrice) : current?.TherapeuticPrice;
            dto.SchoolPrice = profile.IsDaycare != false ? Positive(dto.SchoolPrice) : current?.SchoolPrice;

            var otherSizes = await _context.PansionPets.Where(x =>
                    x.PansionId == dto.PansionId && x.PetId == dto.PetId && x.Id != dto.Id && !x.Deleted)
                .Select(x => x.PetSize).ToListAsync();
            var existed = otherSizes.Any(stored => dto.PetSize == null
                ? string.IsNullOrWhiteSpace(stored)
                : VenuePetSizes.One(stored) == dto.PetSize);
            return existed ? Resource.Notification.DuplicateValue : null;
        }

        private static double? Positive(double? price) => price > 0 ? price : null;
    }
}
