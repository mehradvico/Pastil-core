using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Helpers;
using Application.Services.ConsultationSrvs.ConsultationAdminSrv.Dto;
using Application.Services.ConsultationSrvs.ConsultationOwnerSrv;
using Application.Services.ConsultationSrvs.ConsultationPurchaseSrv;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ConsultationSrvs.ConsultationAdminSrv
{
    public partial class ConsultationAdminService
    {
        public async Task<BaseResultDto<ConsultationPurchaseAdminVDto>> ReassignChatAsync(long adminUserId, long id, ConsultationChatReassignDto dto)
        {
            try
            {
                if (dto == null || dto.TargetPackageId <= 0 || dto.ExpectedRevision < 0 ||
                    string.IsNullOrWhiteSpace(dto.Reason) || dto.Reason.Trim().Length > 1000)
                    return new(false, Resource.Notification.InvalidData, null);

                await using (var transaction = _context.CurrentTransaction == null
                    ? await _context.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null)
                {
                    var purchase = await _context.ConsultationPurchases.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
                    var now = DateTime.Now;
                    if (purchase == null || !purchase.IsChatReservation || purchase.ChannelId != (int)OnlineSessionChannelEnum.Chat ||
                        purchase.Status != (int)ConsultationPurchaseStatusEnum.Paid || purchase.OnlineSessionId.HasValue ||
                        purchase.ChatReservationRevision != dto.ExpectedRevision || purchase.Permitted)
                        return new(false, Resource.Notification.ResourceManager.GetString("ConsultationReservationChanged"), null);

                    var target = await _context.ConsultationPackages.AsNoTracking().FirstOrDefaultAsync(p => p.Id == dto.TargetPackageId &&
                        !p.Deleted && p.Active && p.Approved && p.Price > 0 && p.ChannelId == (int)OnlineSessionChannelEnum.Chat);
                    var sourceOwner = ConsultationOwner.Of(purchase);
                    var targetOwner = target == null ? null : ConsultationOwner.Of(target);
                    if (target == null || !sourceOwner.HasValue || !targetOwner.HasValue ||
                        sourceOwner.Value.Kind != targetOwner.Value.Kind || target.DurationMinutes != purchase.DurationMinutes ||
                        !ConsultationPurchaseRules.IsChatReservation(target.ChannelId, target.ClinicId, target.CoachId) ||
                        !await ConsultationOwners.IsOpenAsync(_context, targetOwner.Value))
                        return new(false, Resource.Notification.InvalidData, null);

                    if (dto.TargetAgentUserId.HasValue && (dto.TargetAgentUserId == purchase.UserId ||
                        !(await ConsultationOwners.AgentUserIdsAsync(_context, targetOwner.Value)).Contains(dto.TargetAgentUserId.Value)))
                        return new(false, Resource.Notification.AccessDenied, null);

                    var venueCommission = target.ClinicId.HasValue
                        ? await _context.Clinics.AsNoTracking().Where(c => c.Id == target.ClinicId.Value).Select(c => c.CommissionPercent).FirstAsync()
                        : await _context.Coaches.AsNoTracking().Where(c => c.Id == target.CoachId.Value).Select(c => c.CommissionPercent).FirstAsync();
                    var commission = VenueCommission.Resolve(target.CommissionPercent, venueCommission);
                    var shares = ConsultationPurchaseRules.ComputeShares(purchase.PaymentPrice, commission);
                    var deadline = now + ConsultationRules.ChatResponseDeadline;
                    var revision = checked(purchase.ChatReservationRevision + 1);
                    var affected = await _context.ConsultationPurchases
                        .Where(p => p.Id == id && p.IsChatReservation && p.Status == (int)ConsultationPurchaseStatusEnum.Paid &&
                            p.ChatReservationRevision == dto.ExpectedRevision && p.OnlineSessionId == null)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(p => p.ConsultationPackageId, target.Id)
                            .SetProperty(p => p.ProviderId, target.ProviderId)
                            .SetProperty(p => p.ClinicId, target.ClinicId)
                            .SetProperty(p => p.CoachId, target.CoachId)
                            .SetProperty(p => p.PackageName, target.Name)
                            .SetProperty(p => p.AgentUserId, dto.TargetAgentUserId)
                            .SetProperty(p => p.StartDeadline, (DateTime?)deadline)
                            .SetProperty(p => p.ChatReservationRevision, revision)
                            .SetProperty(p => p.CommissionPercent, commission)
                            .SetProperty(p => p.SiteShare, shares.Site)
                            .SetProperty(p => p.ProviderShare, shares.Provider));
                    if (affected == 0)
                        return new(false, Resource.Notification.ResourceManager.GetString("ConsultationReservationChanged"), null);

                    await _context.ConsultationChatTransfers.AddAsync(new ConsultationChatTransfer
                    {
                        ConsultationPurchaseId = id, Revision = revision,
                        SourcePackageId = purchase.ConsultationPackageId, TargetPackageId = target.Id,
                        SourceAgentUserId = purchase.AgentUserId, TargetAgentUserId = dto.TargetAgentUserId,
                        AdminUserId = adminUserId, Reason = dto.Reason.Trim(), CreateDate = now,
                        PreviousDeadline = purchase.StartDeadline, StartDeadline = deadline
                    });
                    await _context.SaveChangesAsync();
                    if (transaction != null) await transaction.CommitAsync();
                }

                // شکست پوش، انتقال ثبت‌شده را شکست‌خورده نشان نمی‌دهد؛ job اعلان خرید تلاش مجدد دارد.
                try { if (_notifications != null) await _notifications.NotifyPurchasedAsync(id); } catch { }
                return await GetPurchaseAsync(id);
            }
            catch (Exception ex)
            {
                return new(false, ExceptionResultHelper.ToClientMessage(ex), null);
            }
        }

        public async Task<BaseResultDto<List<ConsultationChatTransferVDto>>> GetChatTransfersAsync(long id)
        {
            var rows = await _context.ConsultationChatTransfers.AsNoTracking().Where(t => t.ConsultationPurchaseId == id)
                .OrderByDescending(t => t.Revision).Select(t => new ConsultationChatTransferVDto
                {
                    Id = t.Id, Revision = t.Revision, SourcePackageId = t.SourcePackageId, TargetPackageId = t.TargetPackageId,
                    SourceAgentUserId = t.SourceAgentUserId, TargetAgentUserId = t.TargetAgentUserId, AdminUserId = t.AdminUserId,
                    Reason = t.Reason, CreateDate = t.CreateDate, PreviousDeadline = t.PreviousDeadline, StartDeadline = t.StartDeadline
                }).ToListAsync();
            return new(true, rows);
        }
    }
}
