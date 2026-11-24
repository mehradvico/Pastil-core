using Application.Common.Dto.Result;
using Application.Services.Content.StoryItemSrv.Dto;
using Application.Services.Content.StoryItemSrv.Iface;
using AutoMapper;
using Entities.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.Content.StoryItemSrv.Dto
{
    public class StoryItemSearchDto : BaseSearchDto<StoryItem, StoryItemVDto>, IStoryItemSearchFields
    {
        public StoryItemSearchDto(StoryItemInputDto dto, IQueryable<StoryItem> list, IMapper mapper) : base(dto, list, mapper)
        {
            this.StoreId = dto.StoreId;
            this.PansionId = dto.PansionId;
            this.ClinicId = dto.ClinicId;
            this.CoachId = dto.CoachId;
            this.GroomerId = dto.GroomerId;
            this.SchoolId = dto.SchoolId;
            this.ProviderId = dto.ProviderId;
            this.StoryGroupId = dto.StoryGroupId;
            this.Expired = dto.Expired;
        }

        public long? StoryGroupId { get; set; }
        public long? ClinicId { get; set; }
        public long? CoachId { get; set; }
        public long? GroomerId { get; set; }
        public long? SchoolId { get; set; }
        public long? ProviderId { get; set; }
        public long? PansionId { get; set; }
        public long? StoreId { get; set; }
        public bool? Expired { get; set; }

    }
}
