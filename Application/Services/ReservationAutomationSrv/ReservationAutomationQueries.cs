using Entities.Entities;
using System.Collections.Generic;
using System.Threading;
using Application.Common.Helpers;
using System;
using Application.Common.Interface;
using Application.Services.ReservationAutomationSrv.Iface;
using Microsoft.EntityFrameworkCore;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ReservationAutomationSrv;

public sealed class ReservationAutomationQueries(IDataBaseContext _db) : IReservationAutomationQueries
{
    public Task<ReservationAutomationSetting> SettingsAsync(CancellationToken ct) =>
        _db.ReservationAutomationSettings.AsNoTracking().OrderBy(s => s.Id).FirstOrDefaultAsync(ct);

    public Task<List<ReservationAutomationRule>> RulesAsync(int page, int pageSize, CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 10000);
        pageSize = Math.Clamp(pageSize, 1, 100);
        return _db.ReservationAutomationRules.AsNoTracking().OrderBy(r => r.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
    }

    public async Task<object> CasesAsync(bool closed, int page, int pageSize, long? caseId, long actor, bool superAdmin, CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 10000);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = _db.ReservationAutomationCases.AsNoTracking().Where(c => caseId.HasValue ? c.Id == caseId.Value : closed ? c.ClosedAt != null : c.ClosedAt == null);
        query = query.Where(c => !c.Scenario.StartsWith("notice."));
        query = query.Where(c => c.Scenario == "provider_decline" || c.Scenario == "cancel_review" ||
            c.Scenario == "refund" || c.Scenario == "dispute" ||
            _db.ReservationAutomationDeliveries.Any(d => d.CaseId == c.Id && d.Stage >= 2));
        if (!superAdmin)
            query = query.Where(c => c.PrimaryAdminId == actor || c.BackupAdminId == actor);
        var references = ReservationPublicCode.Query(_db);
        return await query.OrderByDescending(c => c.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(c => new
            {
                c.Id, c.Kind, c.ReserveId, c.Revision, c.Scenario, c.AnchorAt, c.LastSeenAt,
                c.ClosedAt, c.AcknowledgedAt, c.PrimaryAdminId, c.BackupAdminId,
                AmountReview = c.Scenario == "dispute" ? _db.ReservationAutomationFacts
                    .Where(f => f.Kind == c.Kind && f.ReserveId == c.ReserveId && f.DisputedAt == c.AnchorAt && f.AmountRejectedAt == c.AnchorAt)
                    .Select(f => new { FinalAmount = f.ReviewedFinalAmount, Reason = f.AmountDisputeReason }).FirstOrDefault() : null,
                ReserveCode = references.Where(r => r.Kind == c.Kind && r.Id == c.ReserveId).Select(r => r.Code).FirstOrDefault()
            }).ToListAsync(ct);
    }
}
