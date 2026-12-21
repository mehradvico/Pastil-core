using Application.Common.Dto.Input;
using Application.Common.Enumerable;
using Application.Common.Interface;
using Application.Services.ConsultationSrvs.ConsultationOwnerSrv;
using Application.Services.VenueReservationSrv.Dto;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.VenueReservationSrv
{
    internal static class VenueReservationList
    {
        internal static IQueryable<VenueReservationListItem> OnlineRows(IDataBaseContext context, SettlementKindEnum kind,
            long? venueId, long? providerId, long? bookerId, long? userPetId, long? assigneeUserId, bool? unassigned,
            int? status, int? decision, bool? onlyPaid, bool? isCancel, DateTime? dateFrom, DateTime? dateTo, string search,
            bool? needsAdminAction = null)
        {
            var now = DateTime.Now;
            var query = ConsultationReservationQuery.Classify(context.ConsultationPurchases.AsNoTracking())
                .Where(r => r.Kind == kind);

            if (venueId.HasValue) query = query.Where(r => r.VenueId == venueId);
            if (providerId.HasValue) query = query.Where(r => r.Purchase.ProviderId == providerId ||
                (r.Purchase.ClinicId != null && r.Purchase.Clinic.ProviderId == providerId) ||
                (r.Purchase.CoachId != null && r.Purchase.Coach.ProviderId == providerId));
            if (bookerId.HasValue) query = query.Where(r => r.Purchase.UserId == bookerId);
            if (userPetId.HasValue) query = query.Where(r => r.Purchase.Pets.Any(pet => pet.UserPetId == userPetId));
            if (assigneeUserId.HasValue) query = query.Where(r => r.Purchase.AgentUserId == assigneeUserId);
            if (unassigned == true) query = query.Where(r => r.Purchase.AgentUserId == null);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim();
                query = query.Where(r => r.Purchase.PurchaseCode == q || r.Purchase.User.FirstName.Contains(q) ||
                    r.Purchase.User.LastName.Contains(q) || r.Purchase.User.Mobile.Contains(q) ||
                    r.Purchase.PackageName.Contains(q) || r.VenueName.Contains(q));
            }

            var online = query.Select(r => new VenueReservationListItem
            {
                Id = r.Purchase.Id,
                IsOnline = true,
                ReserveCode = r.Purchase.PurchaseCode,
                VenueName = r.VenueName,
                ServiceName = r.Purchase.PackageName,
                BookerName = ((r.Purchase.User.FirstName ?? "") + " " + (r.Purchase.User.LastName ?? "")).Trim(),
                BookerMobile = r.Purchase.User.Mobile,
                PetName = r.Purchase.Pets.OrderBy(p => p.Id).Select(p => p.UserPet.Name).FirstOrDefault(),
                CreateDate = r.Purchase.CreateDate,
                DoDate = r.Purchase.ScheduledStart ?? r.Purchase.StartDate,
                PaymentPrice = r.Purchase.PaymentPrice,
                Status = r.Purchase.Status == (int)ConsultationPurchaseStatusEnum.Completed ? 2
                    : r.Purchase.PaidDate.HasValue || r.Purchase.Status == (int)ConsultationPurchaseStatusEnum.Paid ||
                        r.Purchase.Status == (int)ConsultationPurchaseStatusEnum.Active ? 1 : 0,
                OnlineStatus = r.Purchase.Status,
                NeedsAdminAction = r.Purchase.IsChatReservation && r.Purchase.Status == (int)ConsultationPurchaseStatusEnum.Paid &&
                    r.Purchase.StartDeadline != null && r.Purchase.StartDeadline <= now,
                OwnerDecision = 0,
                IsReserved = r.Purchase.PaidDate.HasValue || r.Purchase.Status == (int)ConsultationPurchaseStatusEnum.Paid ||
                    r.Purchase.Status == (int)ConsultationPurchaseStatusEnum.Active || r.Purchase.Status == (int)ConsultationPurchaseStatusEnum.Completed,
                IsCancel = r.Purchase.Status == (int)ConsultationPurchaseStatusEnum.Cancelled ||
                    r.Purchase.Status == (int)ConsultationPurchaseStatusEnum.Refunded || r.Purchase.Status == (int)ConsultationPurchaseStatusEnum.Expired,
                CancelledByBooker = false,
            });
            if (status.HasValue) online = online.Where(r => r.Status == status);
            if (decision.HasValue) online = online.Where(r => r.OwnerDecision == decision);
            if (onlyPaid == true) online = online.Where(r => r.IsReserved);
            if (isCancel.HasValue) online = online.Where(r => r.IsCancel == isCancel);
            if (needsAdminAction == true) online = online.Where(r => r.NeedsAdminAction);
            if (dateFrom.HasValue) online = online.Where(r => r.DoDate >= dateFrom.Value.Date);
            if (dateTo.HasValue)
            {
                var end = dateTo.Value.Date.AddDays(1);
                online = online.Where(r => r.DoDate < end);
            }
            return online;
        }

        internal static async Task<VenueReservationListPage> PageAsync(IQueryable<VenueReservationListItem> rows, BaseInputDto input, CancellationToken ct)
        {
            var size = Math.Min(input.PageSize, 100);
            var total = await rows.CountAsync(ct);
            var ordered = input.SortBy == SortEnum.Old
                ? rows.OrderBy(r => r.CreateDate).ThenBy(r => r.IsOnline).ThenBy(r => r.Id)
                : rows.OrderByDescending(r => r.CreateDate).ThenByDescending(r => r.IsOnline).ThenByDescending(r => r.Id);
            return new VenueReservationListPage
            {
                PageIndex = input.PageIndex,
                PageSize = size,
                TotalCount = total,
                List = await ordered.Skip((input.PageIndex - 1) * size).Take(size).ToListAsync(ct),
            };
        }
    }
}
