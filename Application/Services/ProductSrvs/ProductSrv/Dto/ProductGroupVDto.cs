using Application.Services.Filing.PictureSrv.Dto;
using Application.Services.Setting.CodeSrv.Dto;

namespace Application.Services.ProductSrvs.ProductSrv.Dto
{
    public class ProductGroupVDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public string GroupName { get; set; }
        public string GroupTitle { get; set; }
        public int GroupPriority { get; set; }
        public long? PictureId { get; set; }
        public long StatusId { get; set; }
        public PictureVDto Picture { get; set; }
        public CodeDto Status { get; set; }
    }
}
