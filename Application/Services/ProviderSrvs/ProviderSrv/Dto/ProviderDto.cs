using Application.Common.Dto.Field;

namespace Application.Services.ProviderSrvs.ProviderSrv.Dto
{
    public class ProviderDto : Id_FieldDto
    {
        /// <summary>Read-only server timestamp; callers do not need to submit this value.</summary>
        public System.DateTime UpdateDate { get; set; }

        public long UserId { get; set; }
        public bool Active { get; set; }
        public bool Approved { get; set; }
        public string Note { get; set; }
    }
}
