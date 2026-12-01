using Application.Common.Dto.Field;
using Application.Services.Content.StoryGroupSrv.Dto;
using Application.Services.Content.StoryUserLikeSrv.Dto;
using Application.Services.Filing.FileSrv.Dto;
using Application.Services.Filing.PictureSrv.Dto;
using Application.Services.PansionSrvs.PansionSrv.Dto;
using Application.Services.ProductSrvs.StoreSrv.Dto;
using Entities.Entities;
using Entities.Entities.PansionField;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.Content.StoryItemSrv.Dto
{
    public class StoryItemVDto : Id_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public string Url { get; set; }

        public long? ClinicId { get; set; }
        public long? CoachId { get; set; }
        public long? GroomerId { get; set; }
        public long? SchoolId { get; set; }
        public long? ProviderId { get; set; }
        public long? StoreId { get; set; }
        public long? PansionId { get; set; }

        public int Priority { get; set; }

        public long StoryGroupId { get; set; }

        public long? PictureId { get; set; }
        public long? FileId { get; set; }

        public int ViewCount { get; set; }
        public int LikeCount { get; set; }

        public int DayCount { get; set; }

        public DateTime CreateDate { get; set; }
        public DateTime ExpireDate { get; set; }

        public bool Active { get; set; }

        public StoryGroupVDto StoryGroup { get; set; }
        public PictureVDto Picture { get; set; }
        public FileVDto File { get; set; }

        public StoryTargetVDto Clinic { get; set; }
        public StoryTargetVDto Coach { get; set; }
        public StoryTargetVDto Groomer { get; set; }
        public StoryTargetVDto School { get; set; }
        public StoryTargetVDto Provider { get; set; }
        public PansionMinVDto Pansion { get; set; }
        public StoreMinVDto Store { get; set; }
    }
}
