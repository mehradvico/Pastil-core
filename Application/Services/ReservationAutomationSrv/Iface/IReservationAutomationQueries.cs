using Entities.Entities;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReservationAutomationSrv.Iface;

public interface IReservationAutomationQueries
{
    Task<ReservationAutomationSetting> SettingsAsync(CancellationToken ct);
    Task<List<ReservationAutomationRule>> RulesAsync(int page, int pageSize, CancellationToken ct);
    Task<object> CasesAsync(bool closed, int page, int pageSize, long? caseId, long actor, bool superAdmin, CancellationToken ct);
}
