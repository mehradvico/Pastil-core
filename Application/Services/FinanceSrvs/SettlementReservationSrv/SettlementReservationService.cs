using Application.Common.Dto.Result;
using Application.Common.Helpers;
using Application.Common.Service;
using Application.Services.FinanceSrvs.SettlementReservationSrv.Dto;
using Application.Services.FinanceSrvs.SettlementReservationSrv.Iface;
using Application.Services.FinanceSrvs.SettlementStoreSrv.Dto;
using AutoMapper;
using Entities.Entities;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.SettlementReservationSrv
{
    public class SettlementReservationService : CommonSrv<SettlementReservation, SettlementReservationDto>, ISettlementReservationService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        public SettlementReservationService(IDataBaseContext _context, IMapper mapper) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
        }

        public override async Task<BaseResultDto<SettlementReservationDto>> InsertAsyncDto(SettlementReservationDto dto)
        {
            try
            {
                var modelCheker = ModelHelper<SettlementReservationDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                {
                    return modelCheker;
                }
                else
                {
                    var item = mapper.Map<SettlementReservation>(dto);
                    await _context.SettlementReservations.AddAsync(item);
                    await _context.SaveChangesAsync();
                    return new BaseResultDto<SettlementReservationDto>(true, mapper.Map<SettlementReservationDto>(item));
                }

            }
            catch (Exception ex)
            {
                return new BaseResultDto<SettlementReservationDto>(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex), data: dto);
            }
        }
    }
}
