using Application.Common.Dto.Field;
using Application.Common.Dto.LocationPoint;
using Application.Services.Dto;
using Application.Services.Filing.PictureSrv.Dto;
using Application.Services.LocationFields.CitySrv.Dto;
using Application.Services.Setting.CodeSrv.Dto;
using DocumentFormat.OpenXml.Office2010.ExcelAc;
using DocumentFormat.OpenXml.Spreadsheet;
using Entities.Entities.Security;
using System;
using System.Collections.Generic;

namespace Application.Services.ProductSrvs.StoreSrv.Dto
{
    public class StoreVDto : Seo_Full_FieldDto
    {
        /// <summary>Server-managed row modification time; compare the complete value for cache revalidation.</summary>
        public System.DateTime UpdateDate { get; set; }

        public string ReferralCode { get; set; }
        public long? ProviderId { get; set; }
        public string Phone { get; set; }
        public string Mobile { get; set; }
        public string Email { get; set; }
        public string Address { get; set; }
        public long? PictureId { get; set; }
        public long? IconId { get; set; }
        public long TypeId { get; set; }
        public long CityId { get; set; }
        public DateTime CreateDate { get; set; }
        public int MaxDiscountPercent { get; set; }
        public double RateAvg { get; set; }
        public int RateCount { get; set; }
        public int CommentCount { get; set; }
        public bool Active { get; set; }
        public bool Approved { get; set; }
        public string ApprovalValue { get; set; }
        public bool ShowToSite { get; set; }
        public decimal CommissionPercent { get; set; }
        public int MaxPreparationMinutes { get; set; }
        public bool ExpressShippingEnabled { get; set; }
        public PointDto Location { get; set; }
        public PictureVDto Picture { get; set; }
        public PictureVDto Icon { get; set; }
        public CodeVDto Type { get; set; }
        public CityVDto City { get; set; }
        public List<UserVDto> Users { get; set; }


    }
}
