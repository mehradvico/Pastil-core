using Application.Common.Dto.Field;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.UserBankCardSrv.Dto
{
    public class UserBankCardApproveDto : Id_FieldDto
    {
        public bool Approved { get; set; }
        public DateTime? LastUpdateDate { get; set; }
        public string AdminDetail { get; set; }
        public UserBankCardReviewDetailsDto CardDetails { get; set; }
    }

    public sealed class UserBankCardReviewDetailsDto
    {
        public string CardNumber { get; set; }
        public string ShebaNumber { get; set; }
        public string CardHolderName { get; set; }
    }
}
