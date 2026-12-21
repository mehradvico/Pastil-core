using Application.Common.Dto.Field;
using Entities.Entities.CommonField;
using Entities.Entities.PansionField;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.PansionSrvs.PansionReserveSrv.Dto
{
    public class PansionReserveDto : Id_FieldDto
    {
        public string ReserveCode { get; set; }
        public long PansionId { get; set; }
        public long BookerId { get; set; }
        public long UserPetId { get; set; }

        /// <summary>عفونی بودن بیماری ثبت‌شده به اظهار رزروکننده. مقدار خالی یعنی اظهار نشده است.</summary>
        public bool? PetDiseaseIsInfectious { get; set; }
        /// <summary>خدمت انتخابی در درخواست، اختیاری و قابل تطبیق با زمان و شرایط پت. پاسخ، خدمت تأییدشدهٔ سرور را دارد.</summary>
        public PansionServiceKind? ServiceKind { get; set; }

        public double Price { get; set; }
        public bool FromWallet { get; set; }
        public double WalletPrice { get; set; }
        public double PaymentPrice { get; set; }
        public bool IsReserved { get; set; }
        public bool IsCancel { get; set; }
        public string CancelDetail { get; set; }
        public string StartTime { get; set; }
        public string EndTime { get; set; }
        public DateTime? SchoolCreateDate { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public DateTime CreateDate { get; set; }
        public DateTime? CancelDate { get; set; }
        public double Discount { get; set; }
        public long? RebateId { get; set; }
        public double RebatePrice { get; set; }
        public long StatusId { get; set; }
    }
}
