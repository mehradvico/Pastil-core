using Application.Common.Dto.Result;
using Application.Services.PansionSrvs.PansionPictureSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Entities.Entities.PansionField;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.PansionSrvs.PansionPictureSrv.Dto
{
    public class PansionPictureSearchDto : BaseSearchDto<PansionPicture, PansionPictureVDto>, IPansionPictureSearchFields
    {
        public PansionPictureSearchDto(PansionPictureInputDto dto, IQueryable<PansionPicture> list, IMapper mapper) : base(dto, list, mapper)
        {
            PansionId = dto.PansionId;
            ProviderId = dto.ProviderId;
        }
        public long? PansionId { get; set; }
        public long? ProviderId { get; set; }

    }
}
