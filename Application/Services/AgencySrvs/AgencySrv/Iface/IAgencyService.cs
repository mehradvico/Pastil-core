using Application.Services.AgencySrvs.AgencySrv.Dto;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.AgencySrvs.AgencySrv.Iface
{
    /// <summary>لیست یکپارچه‌ی نمایندگی‌ها (همه‌ی انواع زیر یک مفهوم)؛ فقط خواندن. ساخت/ویرایش هر نوع در سرویس خودش می‌ماند.</summary>
    public interface IAgencyService
    {
        Task<AgencySearchVDto> SearchAsync(AgencyInputDto input);
        Task<IReadOnlyList<AgencyShowcaseVDto>> GetShowcaseAsync(int pageSize, CancellationToken cancellationToken);
    }
}
