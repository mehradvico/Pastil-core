using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.ConsultationSrvs.ConsultationOwnerSrv
{
    public enum ConsultationOwnerKind
    {
        /// <summary>ارائه‌دهنده‌ی مستقل</summary>
        Provider = 0,
        /// <summary>کلینیک مستقل</summary>
        Clinic = 1,
        /// <summary>مربی مستقل</summary>
        Coach = 2,
    }

    /// <summary>
    /// مالکِ سامانه‌ی مشاوره‌ی آنلاین فوری: ارائه‌دهنده، کلینیک یا مربی. بسته/خرید/بازه‌ی رزرو هر کدام دقیقاً یک مالک دارند
    /// (ستون‌های ProviderId / ClinicId / CoachId؛ CHECK در دیتابیس) و همه‌ی سرویس‌ها فقط با همین کلید کار می‌کنند.
    /// </summary>
    public readonly record struct ConsultationOwner(ConsultationOwnerKind Kind, long Id)
    {
        public static ConsultationOwner Provider(long id) => new(ConsultationOwnerKind.Provider, id);
        public static ConsultationOwner Clinic(long id) => new(ConsultationOwnerKind.Clinic, id);
        public static ConsultationOwner Coach(long id) => new(ConsultationOwnerKind.Coach, id);

        /// <summary>مالک از روی سه ستون یک ردیف؛ اگر هیچ‌کدام پر نباشد (داده‌ی خراب) null.</summary>
        public static ConsultationOwner? From(long? providerId, long? clinicId, long? coachId)
        {
            if (clinicId.HasValue) return Clinic(clinicId.Value);
            if (coachId.HasValue) return Coach(coachId.Value);
            if (providerId.HasValue) return Provider(providerId.Value);
            return null;
        }

        public static ConsultationOwner? Of(ConsultationPackage p) => From(p.ProviderId, p.ClinicId, p.CoachId);
        public static ConsultationOwner? Of(ConsultationPurchase p) => From(p.ProviderId, p.ClinicId, p.CoachId);
    }

    public static class ConsultationOwners
    {
        public static IQueryable<ConsultationPackage> ForOwner(this IQueryable<ConsultationPackage> query, ConsultationOwner owner)
        {
            var id = owner.Id;
            return owner.Kind switch
            {
                ConsultationOwnerKind.Clinic => query.Where(s => s.ClinicId == id),
                ConsultationOwnerKind.Coach => query.Where(s => s.CoachId == id),
                _ => query.Where(s => s.ProviderId == id),
            };
        }

        public static IQueryable<ConsultationPurchase> ForOwner(this IQueryable<ConsultationPurchase> query, ConsultationOwner owner)
        {
            var id = owner.Id;
            return owner.Kind switch
            {
                ConsultationOwnerKind.Clinic => query.Where(s => s.ClinicId == id),
                ConsultationOwnerKind.Coach => query.Where(s => s.CoachId == id),
                _ => query.Where(s => s.ProviderId == id),
            };
        }

        public static IQueryable<ConsultationAvailability> ForOwner(this IQueryable<ConsultationAvailability> query, ConsultationOwner owner)
        {
            var id = owner.Id;
            return owner.Kind switch
            {
                ConsultationOwnerKind.Clinic => query.Where(s => s.ClinicId == id),
                ConsultationOwnerKind.Coach => query.Where(s => s.CoachId == id),
                _ => query.Where(s => s.ProviderId == id),
            };
        }

        public static void Assign(this ConsultationPackage row, ConsultationOwner owner)
        {
            row.ProviderId = owner.Kind == ConsultationOwnerKind.Provider ? owner.Id : null;
            row.ClinicId = owner.Kind == ConsultationOwnerKind.Clinic ? owner.Id : null;
            row.CoachId = owner.Kind == ConsultationOwnerKind.Coach ? owner.Id : null;
        }

        public static void Assign(this ConsultationPurchase row, ConsultationOwner owner)
        {
            row.ProviderId = owner.Kind == ConsultationOwnerKind.Provider ? owner.Id : null;
            row.ClinicId = owner.Kind == ConsultationOwnerKind.Clinic ? owner.Id : null;
            row.CoachId = owner.Kind == ConsultationOwnerKind.Coach ? owner.Id : null;
        }

        public static void Assign(this ConsultationAvailability row, ConsultationOwner owner)
        {
            row.ProviderId = owner.Kind == ConsultationOwnerKind.Provider ? owner.Id : null;
            row.ClinicId = owner.Kind == ConsultationOwnerKind.Clinic ? owner.Id : null;
            row.CoachId = owner.Kind == ConsultationOwnerKind.Coach ? owner.Id : null;
        }

        public static Task<ConsultationOwner> ResolvePublicAsync(IDataBaseContext context, ConsultationOwner owner) => Task.FromResult(owner);

        public static Task<bool> ExistsAsync(IDataBaseContext context, ConsultationOwner owner)
        {
            var id = owner.Id;
            return owner.Kind switch
            {
                ConsultationOwnerKind.Clinic => context.Clinics.AsNoTracking().AnyAsync(s => s.Id == id && !s.Deleted),
                ConsultationOwnerKind.Coach => context.Coaches.AsNoTracking().AnyAsync(s => s.Id == id && !s.Deleted),
                _ => context.Providers.AsNoTracking().AnyAsync(s => s.Id == id && !s.Deleted),
            };
        }

        /// <summary>مرکز برای خرید باز است: حذف‌نشده، فعال و تأییدشده.</summary>
        public static Task<bool> IsOpenAsync(IDataBaseContext context, ConsultationOwner owner)
        {
            var id = owner.Id;
            return owner.Kind switch
            {
                ConsultationOwnerKind.Clinic => context.Clinics.AsNoTracking().AnyAsync(s => s.Id == id && !s.Deleted && s.Active && s.Approved),
                ConsultationOwnerKind.Coach => context.Coaches.AsNoTracking().AnyAsync(s => s.Id == id && !s.Deleted && s.Active && s.Approved),
                _ => context.Providers.AsNoTracking().AnyAsync(s => s.Id == id && !s.Deleted && s.Active && s.Approved),
            };
        }

        public static async Task<string> NameAsync(IDataBaseContext context, ConsultationOwner owner)
        {
            var id = owner.Id;
            return owner.Kind switch
            {
                ConsultationOwnerKind.Clinic => await context.Clinics.AsNoTracking().Where(s => s.Id == id).Select(s => s.Name).FirstOrDefaultAsync(),
                ConsultationOwnerKind.Coach => await context.Coaches.AsNoTracking().Where(s => s.Id == id).Select(s => s.Name).FirstOrDefaultAsync(),
                _ => await context.Providers.AsNoTracking().Where(s => s.Id == id).Select(s => (s.User.FirstName + " " + s.User.LastName).Trim()).FirstOrDefaultAsync(),
            };
        }

        public static async Task<long?> OwnerUserIdAsync(IDataBaseContext context, ConsultationOwner owner)
        {
            var id = owner.Id;
            return owner.Kind switch
            {
                ConsultationOwnerKind.Clinic => await context.Clinics.AsNoTracking().Where(s => s.Id == id && !s.Deleted).Select(s => (long?)s.OwnerId).FirstOrDefaultAsync(),
                ConsultationOwnerKind.Coach => await context.Coaches.AsNoTracking().Where(s => s.Id == id && !s.Deleted).Select(s => (long?)s.OwnerId).FirstOrDefaultAsync(),
                _ => await context.Providers.AsNoTracking().Where(s => s.Id == id && !s.Deleted).Select(s => (long?)s.UserId).FirstOrDefaultAsync(),
            };
        }

        public static async Task<bool> IsOwnerAsync(IDataBaseContext context, long userId, ConsultationOwner owner)
            => await OwnerUserIdAsync(context, owner) == userId;

        /// <summary>اعضای فعال و تأییدشده‌ی تیم (بدون مالک).</summary>
        public static async Task<List<long>> MemberUserIdsAsync(IDataBaseContext context, ConsultationOwner owner)
        {
            var id = owner.Id;
            return owner.Kind switch
            {
                ConsultationOwnerKind.Clinic => await context.ClinicUsers.AsNoTracking()
                    .Where(s => s.ClinicId == id && s.Active && s.UserAccept == true && !s.Deleted).Select(s => s.UserId).ToListAsync(),
                ConsultationOwnerKind.Coach => await context.CoachUsers.AsNoTracking()
                    .Where(s => s.CoachId == id && s.Active && s.UserAccept == true && !s.Deleted).Select(s => s.UserId).ToListAsync(),
                _ => new List<long>(),
            };
        }

        /// <summary>نمایندگان مجاز مشاوره: مالک + همه‌ی اعضای فعال و تأییدشده‌ی تیم (بدون تکرار).</summary>
        public static async Task<List<long>> AgentUserIdsAsync(IDataBaseContext context, ConsultationOwner owner)
        {
            var members = await MemberUserIdsAsync(context, owner);
            var ownerId = await OwnerUserIdAsync(context, owner);
            if (ownerId.HasValue)
                members.Add(ownerId.Value);
            return members.Distinct().ToList();
        }

        /// <summary>مراکزی که کاربر مالک یا عضو فعال و تأییدشده‌شان است، به تفکیک نوع.</summary>
        public static async Task<AgentOwnerIds> OwnerIdsOfAgentAsync(IDataBaseContext context, long userId)
        {
            var providers = context.Providers.AsNoTracking().Where(s => s.UserId == userId && !s.Deleted).Select(s => s.Id);
            var clinics = context.Clinics.AsNoTracking().Where(s => s.OwnerId == userId && !s.Deleted).Select(s => s.Id)
                .Union(context.ClinicUsers.AsNoTracking().Where(s => s.UserId == userId && s.Active && s.UserAccept == true && !s.Deleted).Select(s => s.ClinicId));
            var coaches = context.Coaches.AsNoTracking().Where(s => s.OwnerId == userId && !s.Deleted).Select(s => s.Id)
                .Union(context.CoachUsers.AsNoTracking().Where(s => s.UserId == userId && s.Active && s.UserAccept == true && !s.Deleted).Select(s => s.CoachId));
            return new AgentOwnerIds(await providers.ToListAsync(), await clinics.ToListAsync(), await coaches.ToListAsync());
        }

        /// <summary>فقط مراکزی که کاربر «مالک» آن‌هاست (تخصیص خرید به همکار فقط با مالک)، به تفکیک نوع.</summary>
        public static async Task<AgentOwnerIds> OwnedIdsAsync(IDataBaseContext context, long userId)
            => new AgentOwnerIds(
                await context.Providers.AsNoTracking().Where(s => s.UserId == userId && !s.Deleted).Select(s => s.Id).ToListAsync(),
                await context.Clinics.AsNoTracking().Where(s => s.OwnerId == userId && !s.Deleted).Select(s => s.Id).ToListAsync(),
                await context.Coaches.AsNoTracking().Where(s => s.OwnerId == userId && !s.Deleted).Select(s => s.Id).ToListAsync());
    }

    public sealed class AgentOwnerIds
    {
        public AgentOwnerIds(List<long> providers, List<long> clinics, List<long> coaches)
        {
            Providers = providers;
            Clinics = clinics;
            Coaches = coaches;
        }

        public List<long> Providers { get; }
        public List<long> Clinics { get; }
        public List<long> Coaches { get; }

        public bool Contains(ConsultationOwner owner) => owner.Kind switch
        {
            ConsultationOwnerKind.Clinic => Clinics.Contains(owner.Id),
            ConsultationOwnerKind.Coach => Coaches.Contains(owner.Id),
            _ => Providers.Contains(owner.Id),
        };

        public bool Contains(ConsultationPurchase p)
        {
            var owner = ConsultationOwner.Of(p);
            return owner.HasValue && Contains(owner.Value);
        }

        public IEnumerable<ConsultationOwner> All() =>
            Providers.Select(ConsultationOwner.Provider)
                .Concat(Clinics.Select(ConsultationOwner.Clinic))
                .Concat(Coaches.Select(ConsultationOwner.Coach));

        /// <summary>خریدهایی که مالکشان یکی از این مراکز است.</summary>
        public IQueryable<ConsultationPurchase> Filter(IQueryable<ConsultationPurchase> query)
        {
            var providers = Providers;
            var clinics = Clinics;
            var coaches = Coaches;
            return query.Where(p => (p.ProviderId != null && providers.Contains(p.ProviderId.Value))
                                    || (p.ClinicId != null && clinics.Contains(p.ClinicId.Value))
                                    || (p.CoachId != null && coaches.Contains(p.CoachId.Value)));
        }
    }
}
