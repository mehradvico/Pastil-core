using Application.Common.Dto.Field;

namespace Application.Services.SchoolSrvs.SchoolReserveSrv.Dto
{
    public class SchoolReserveStatusDto : Id_FieldDto
    {
        public int StatusId { get; set; }
        public Application.Services.ReserveCompleteSrv.ReserveCompleteDto Completion { get; set; }
    }
}
