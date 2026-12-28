using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Geography.Iface;
using Application.Common.Helpers;
using Application.Common.Service;
using Application.Services.TripSrv.PriceCalculationSrv.Dto;
using Application.Services.TripSrv.PriceCalculationSrv.Iface;
using Application.Services.TripSrv.TripOptionSrv.Iface;
using Application.Services.TripSrv.TripSrv.Dto;
using Application.Services.TripSrv.TripStopSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.TripSrv.PriceCalculationSrv
{
    public class PriceCalculationService : CommonSrv<PriceCalculation, PriceCalculationDto>, IPriceCalculationService
    {
        private readonly IGeographyService _geographyService;
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly ITripStopService _tripStopService;
        private readonly ITripOptionService _tripOptionService;
        public PriceCalculationService(IDataBaseContext _context, IMapper mapper, ITripStopService tripStopService, ITripOptionService tripOptionService, IGeographyService geographyService) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
            _geographyService = geographyService;
            _tripStopService = tripStopService;
            _tripOptionService = tripOptionService;
        }
        public async Task<BaseResultDto<PriceCalculationVDto>> FindAsyncVDto(long id)
        {
            var item = await _context.PriceCalculations.FirstOrDefaultAsync(s => s.Id == id && s.Deleted == false);
            if (item != null)
            {
                return new BaseResultDto<PriceCalculationVDto>(true, mapper.Map<PriceCalculationVDto>(item));
            }
            return new BaseResultDto<PriceCalculationVDto>(false, mapper.Map<PriceCalculationVDto>(item));
        }

        public PriceCalculationSearchDto Search(PriceCalculationInputDto baseSearchDto)
        {
            var model = _context.PriceCalculations.AsQueryable().Where(s => s.Deleted == false);

            switch (baseSearchDto.SortBy)
            {
                case SortEnum.New:
                    {
                        model = model.OrderByDescending(s => s.Id);
                        break;
                    }
                case SortEnum.Old:
                    {
                        model = model.OrderBy(s => s.Id);
                        break;
                    }
                default:
                    break;
            }
            return new PriceCalculationSearchDto(baseSearchDto, model, mapper);
        }

        public override async Task<BaseResultDto<PriceCalculationDto>> InsertAsyncDto(PriceCalculationDto dto)
        {
            try
            {
                var modelCheker = ModelHelper<PriceCalculationDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                {
                    return modelCheker;
                }
                else
                {
                    if (dto.FromTime >= dto.ToTime)
                    {
                        return new BaseResultDto<PriceCalculationDto>(false, Resource.Notification.ToTimeMustBeBiggerThanFromTime, dto);
                    }

                    bool isOverlapping = await _context.PriceCalculations.AnyAsync(pc => !(dto.ToTime <= pc.FromTime || dto.FromTime >= pc.ToTime));

                    if (isOverlapping)
                    {
                        return new BaseResultDto<PriceCalculationDto>(false, Resource.Notification.TimesHaveOverlap, dto);
                    }
                    var item = mapper.Map<PriceCalculation>(dto);

                    await _context.PriceCalculations.AddAsync(item);
                    await _context.SaveChangesAsync();
                    return new BaseResultDto<PriceCalculationDto>(true, mapper.Map<PriceCalculationDto>(item));
                }

            }
            catch (Exception ex)
            {
                return new BaseResultDto<PriceCalculationDto>(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex), data: dto);
            }
        }

        public async Task<PriceCalculationVDto> GetForNow()
        {
            return await GetForHour(DateTime.Now.Hour);
        }
        public async Task<PriceCalculationVDto> GetForHour(int hour)
        {
            var item = await _context.PriceCalculations.FirstOrDefaultAsync(s => s.Deleted == false && s.FromTime <= hour && s.ToTime >= hour);
            return mapper.Map<PriceCalculationVDto>(item);
        }
        public const double RequestBasePrice = 500_000;
        public const double DefaultExtraPetPrice = 100_000;
        private const double DefaultStopPricePerFiveMinutes = 5_000;

        public async Task<BaseResultDto<bool>> CheckCoverageAsync(TripCoverageRequestDto request)
        {
            var error = await PetResanCoverage.GetSelectionErrorAsync<bool>(
                _context, request.Origin, request.Destination, request.SecondDestination);
            return error ?? new BaseResultDto<bool>(true, true);
        }

        public async Task<BaseResultDto<double>> PreviewTripPriceAsync(TripDto tripDto)
        {
            // Scheduled jobs also quote future departures, including outside customer booking hours.
            var hoursError = PetResanBookingHours.NormalizeTripTimes<double>(tripDto);
            if (hoursError != null)
                return hoursError;
            var error = await PetResanCoverage.GetErrorAsync<double>(_context, tripDto.Origin, tripDto.Destination, tripDto.SecondDestination);
            return error ?? new BaseResultDto<double>(true, await CalculateTripPrice(tripDto));
        }

        public async Task<double> CalculateTripPrice(TripDto tripDto)
        {
            var referenceHour = (tripDto.TripStartDateTime ?? DateTime.Now).Hour;
            var priceCalculation = await GetForHour(referenceHour);
            if (priceCalculation == null)
            {
                return 0;
            }
            var routePrice = await CalculateRoutePriceAsync(tripDto, priceCalculation);
            var extrasPrice = await CalculateExtrasPriceAsync(tripDto);
            var stopPrice = await CalculateTimedStopPriceAsync(StopUnits(tripDto.StopMinutes));
            return ApplyRoundTripPrice(routePrice + extrasPrice, tripDto.RoundTrip) + stopPrice;
        }

        public async Task<double?> CalculateTripExtrasDifferenceAsync(TripDto current, TripDto updated)
        {
            var before = await CalculateExtrasPriceAsync(current);
            var after = await CalculateExtrasPriceAsync(updated);
            var stopPriceDifference = await CalculateTimedStopPriceAsync(
                StopUnits(updated.StopMinutes) - StopUnits(current.StopMinutes));
            if (current.RoundTrip == updated.RoundTrip)
                return ApplyRoundTripPrice(after - before, updated.RoundTrip) + stopPriceDifference;

            var tariff = await GetForHour((current.TripStartDateTime ?? DateTime.Now).Hour);
            if (tariff == null)
                return null;

            var route = await CalculateRoutePriceAsync(current, tariff);
            return ApplyRoundTripPrice(route + after, updated.RoundTrip) -
                ApplyRoundTripPrice(route + before, current.RoundTrip) + stopPriceDifference;
        }

        private async Task<double> CalculateRoutePriceAsync(TripDto tripDto, PriceCalculationVDto priceCalculation)
        {
            var distanceMeter = await _geographyService.GetDrivingDistanceAsync(tripDto.Origin, tripDto.Destination, false, true);
            if (tripDto.SecondDestination != null && tripDto.SecondDestination.x > 0)
                distanceMeter += await _geographyService.GetDrivingDistanceAsync(tripDto.Destination, tripDto.SecondDestination, false, true);

            var price = RequestBasePrice + distanceMeter * priceCalculation.Price;
            if (tripDto.VehicleTypeId.HasValue)
            {
                var vehicleTypeName = await _context.Codes.AsNoTracking()
                    .Where(c => c.Id == tripDto.VehicleTypeId.Value)
                    .Select(c => c.Name)
                    .FirstOrDefaultAsync();
                if (vehicleTypeName != null && vehicleTypeName.Contains("وانت"))
                    price += priceCalculation.PickupVehicleExtraPrice;
            }

            return price;
        }

        private async Task<double> CalculateExtrasPriceAsync(TripDto tripDto)
        {
            double price = 0;
            if (tripDto.TripStopId.HasValue)
            {
                var tripStop = await _tripStopService.FindAsync(tripDto.TripStopId.Value);
                if (tripStop != null)
                {
                    price += tripStop.Price;
                }
            }
            double optionsTotal = 0;
            if (tripDto.TripOptionIds != null && tripDto.TripOptionIds.Any())
            {
                var optionList = await _tripOptionService.GetListAsync(tripDto.TripOptionIds);
                foreach (var tripOption in optionList)
                {
                    optionsTotal += tripOption.Price;
                }
            }
            price += optionsTotal;

            var petIds = (tripDto.UserPetIds != null && tripDto.UserPetIds.Any())
                ? tripDto.UserPetIds.Distinct().ToList()
                : (tripDto.UserPetId.HasValue ? new System.Collections.Generic.List<long> { tripDto.UserPetId.Value } : new System.Collections.Generic.List<long>());
            var extraPetCount = System.Math.Max(0, petIds.Count - 1);
            if (extraPetCount > 0)
            {
                var extraPetFee = DefaultExtraPetPrice;
                price += extraPetCount * (extraPetFee + optionsTotal / 2);
            }

            return price;
        }

        private static double ApplyRoundTripPrice(double total, bool roundTrip) => roundTrip ? total + total / 2 : total;

        private static double StopUnits(int? minutes) => Math.Ceiling(Math.Max(0, minutes.GetValueOrDefault()) / 5.0);

        private async Task<double> CalculateTimedStopPriceAsync(double units)
        {
            if (units == 0)
                return 0;

            var configuredUnitPrice = await GetWaitingUnitPriceAsync();
            return units * (configuredUnitPrice > 0 ? configuredUnitPrice : DefaultStopPricePerFiveMinutes);
        }

        public async Task<double> GetWaitingUnitPriceAsync() => await _context.TripStops.AsNoTracking()
            .Where(t => !t.Deleted && t.Active)
            .OrderBy(t => t.Id)
            .Select(t => (double?)t.Price)
            .FirstOrDefaultAsync() ?? 0;
    }
}
