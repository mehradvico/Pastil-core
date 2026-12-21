using Application.Common.Dto.Result;
using Application.Services.ConsultationSrvs.ConsultationOwnerSrv;
using Application.Services.FinanceSrvs.FinancePansionSrv.Dto;
using Application.Services.FinanceSrvs.FinancePansionSrv.Iface;
using Application.Services.FinanceSrvs.FinanceStoreSrv.Dto;
using Application.Services.FinanceSrvs.SettlementSrv;
using Application.Services.FinanceSrvs.UserBankCardSrv.Dto;
using Application.Services.FinanceSrvs.UserBankCardSrv.Iface;
using Application.Services.ProviderSrvs.ProviderFinanceSrv.Dto;
using Application.Services.ProviderSrvs.ProviderFinanceSrv.Iface;
using Entities.Entities;
using Entities.Entities.PansionField;
using Entities.Entities.SchoolField;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using IFinanceStoreService = Application.Services.FinanceSrvs.FinanceStoreSrv.Iface.IFinanceStoreService;

namespace Application.Services.ProviderSrvs.ProviderFinanceSrv
{
    /// <summary>
    /// حسابداری ارائه‌دهنده‌محور. مانده‌ها با همان تعریفِ ردیف‌های قابل تسویه (SettlementSources) از دیتابیس تجمیع می‌شوند و
    /// ریز ردیف‌ها از سرویس‌های مالی موجود (FinancePansion/FinanceStore) می‌آید تا یک عدد در دو جا دو جور نشان داده نشود.
    /// درصدها این‌جا محاسبه نمی‌شوند؛ از سهم‌های ثبت‌شده‌ی هر ردیف می‌خوانیم.
    /// </summary>
    public class ProviderFinanceService : IProviderFinanceService
    {
        private const int UnassignedVenueLimit = 50;

        private readonly IDataBaseContext _context;
        private readonly IFinanceStoreService _financeStore;
        private readonly IUserBankCardService _bankCards;

        public ProviderFinanceService(
            IDataBaseContext context,
            IFinanceStoreService financeStore,
            IUserBankCardService bankCards)
        {
            _context = context;
            _financeStore = financeStore;
            _bankCards = bankCards;
        }


        private sealed class Totals
        {
            public int Count { get; set; }
            public int UnsettledCount { get; set; }
            public double ServiceAmount { get; set; }
            public double FinalProviderShare { get; set; }
            public double ProviderShare { get; set; }
            public double SiteShare { get; set; }
            public double DeliveryPrice { get; set; }
            public double SettledShare { get; set; }
            public double UnsettledShare { get; set; }

            public void Add(double providerShare, double siteShare, bool permitted, double deliveryPrice = 0)
            {
                Count++;
                ServiceAmount += providerShare + siteShare;
                FinalProviderShare += providerShare;
                ProviderShare += providerShare;
                SiteShare += siteShare;
                DeliveryPrice += deliveryPrice;
                if (permitted)
                    SettledShare += providerShare;
                else
                {
                    UnsettledShare += providerShare;
                    UnsettledCount++;
                }
            }

            public void Add(Totals other)
            {
                if (other == null) return;
                Count += other.Count;
                UnsettledCount += other.UnsettledCount;
                ServiceAmount += other.ServiceAmount;
                FinalProviderShare += other.FinalProviderShare;
                ProviderShare += other.ProviderShare;
                SiteShare += other.SiteShare;
                DeliveryPrice += other.DeliveryPrice;
                SettledShare += other.SettledShare;
                UnsettledShare += other.UnsettledShare;
            }
        }

        private sealed class StoreData
        {
            public List<StoreOrderRow> Rows { get; set; } = new List<StoreOrderRow>();
            public Dictionary<string, OrderSpan> Spans { get; set; } = new Dictionary<string, OrderSpan>();
        }

        private sealed class SettlementStat
        {
            public double Paid { get; set; }
            public int Count { get; set; }
            public DateTime? Last { get; set; }
        }


        public async Task<ProviderFinanceSearchVDto> SearchAsync(ProviderFinanceInputDto input)
        {
            input ??= new ProviderFinanceInputDto();
            var pageIndex = Math.Max(1, input.PageIndex);
            var pageSize = Math.Clamp(input.PageSize, 1, 200);

            var providersQuery = _context.Providers.AsNoTracking().Where(p => !p.Deleted);
            if (!string.IsNullOrWhiteSpace(input.Q))
            {
                var q = input.Q.Trim();
                providersQuery = providersQuery.Where(p => p.User.Mobile.Contains(q) || p.User.FirstName.Contains(q) || p.User.LastName.Contains(q));
            }

            var providers = await providersQuery
                .Select(p => new { p.Id, p.UserId, p.Active, p.User.FirstName, p.User.LastName, p.User.Mobile })
                .ToListAsync();
            var providerIds = providers.Select(p => p.Id).ToList();

            var storeMap = await _context.Stores.AsNoTracking()
                .Where(s => s.ProviderId != null && providerIds.Contains(s.ProviderId.Value))
                .Select(s => new { s.Id, ProviderId = s.ProviderId.Value, s.Deleted })
                .ToListAsync();
            var groomerMap = await _context.Groomers.AsNoTracking()
                .Where(g => g.ProviderId != null && providerIds.Contains(g.ProviderId.Value))
                .Select(g => new { g.Id, ProviderId = g.ProviderId.Value, g.Deleted })
                .ToListAsync();

            var clinicMap = await _context.Clinics.AsNoTracking()
                .Where(g => g.ProviderId != null && providerIds.Contains(g.ProviderId.Value))
                .Select(g => new { g.Id, ProviderId = g.ProviderId.Value, g.Deleted })
                .ToListAsync();
            var coachMap = await _context.Coaches.AsNoTracking()
                .Where(g => g.ProviderId != null && providerIds.Contains(g.ProviderId.Value))
                .Select(g => new { g.Id, ProviderId = g.ProviderId.Value, g.Deleted })
                .ToListAsync();

            var groomerTotals = await GroomerTotalsAsync(groomerMap.Select(g => g.Id).ToList());
            var clinicTotals = await ClinicTotalsAsync(clinicMap.Select(g => g.Id).ToList());
            var coachTotals = await CoachTotalsAsync(coachMap.Select(g => g.Id).ToList());

            var providerSchoolTotals = await ProviderSchoolTotalsAsync(providerIds);
            var providerPansionTotals = await ProviderPansionTotalsAsync(providerIds);
            var consultationTotals = await ProviderConsultationTotalsAsync(providerIds);
            var pansionCounts = await _context.Pansions.AsNoTracking()
                .Where(s => s.ProviderId != null && providerIds.Contains(s.ProviderId.Value) && !s.Deleted)
                .GroupBy(s => s.ProviderId.Value)
                .Select(g => new { ProviderId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.ProviderId, x => x.Count);
            var schoolCounts = await _context.Schools.AsNoTracking()
                .Where(s => s.ProviderId != null && providerIds.Contains(s.ProviderId.Value) && !s.Deleted)
                .GroupBy(s => s.ProviderId.Value)
                .Select(g => new { ProviderId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.ProviderId, x => x.Count);
            var storeData = await LoadStoreDataAsync(storeMap.Select(s => s.Id).ToList());
            var stats = await SettlementStatsAsync(providerIds);
            var cashBalances = await CashBalancesAsync(providerIds);

            var userIds = providers.Select(p => p.UserId).ToList();
            var usersWithCard = (await _context.UserBankCards.AsNoTracking()
                    .Where(c => userIds.Contains(c.UserId) && c.Approved && !c.Deleted)
                    .Select(c => c.UserId).Distinct().ToListAsync())
                .ToHashSet();

            var storeToProvider = storeMap.ToDictionary(s => s.Id, s => s.ProviderId);
            var rows = new List<ProviderFinanceRowVDto>();
            foreach (var p in providers)
            {

                var storePool = StorePoolTotals(storeData, storeToProvider, p.Id, out _, out _);

                stats.TryGetValue((p.Id, SettlementKindEnum.Store), out var ss);
                stats.TryGetValue((p.Id, SettlementKindEnum.Groomer), out var gs);
                stats.TryGetValue((p.Id, SettlementKindEnum.Clinic), out var cls);
                stats.TryGetValue((p.Id, SettlementKindEnum.Coach), out var cos);
                stats.TryGetValue((p.Id, SettlementKindEnum.Consultation), out var cns);
                stats.TryGetValue((p.Id, SettlementKindEnum.ProviderNet), out var netStats);

                var groomerPool = new Totals();
                foreach (var g in groomerMap.Where(g => g.ProviderId == p.Id))
                    if (groomerTotals.TryGetValue(g.Id, out var gt))
                        groomerPool.Add(gt);

                var clinicPool = new Totals();
                foreach (var g in clinicMap.Where(g => g.ProviderId == p.Id))
                    if (clinicTotals.TryGetValue(g.Id, out var gt))
                        clinicPool.Add(gt);
                var coachPool = new Totals();
                foreach (var g in coachMap.Where(g => g.ProviderId == p.Id))
                    if (coachTotals.TryGetValue(g.Id, out var gt))
                        coachPool.Add(gt);
                clinicPool.Add(consultationTotals.GetValueOrDefault((p.Id, SettlementKindEnum.Clinic)));
                coachPool.Add(consultationTotals.GetValueOrDefault((p.Id, SettlementKindEnum.Coach)));
                providerSchoolTotals.TryGetValue(p.Id, out var schoolPool);
                schoolPool ??= new Totals();
                stats.TryGetValue((p.Id, SettlementKindEnum.School), out var schs);
                providerPansionTotals.TryGetValue(p.Id, out var pansionPool);
                pansionPool ??= new Totals();
                ApplyCashBalances(cashBalances.Where(c => c.ProviderId == p.Id), groomerPool, clinicPool, coachPool, schoolPool, pansionPool);
                stats.TryGetValue((p.Id, SettlementKindEnum.Pansion), out var pns);
                consultationTotals.TryGetValue((p.Id, SettlementKindEnum.Consultation), out var consultationPool);
                consultationPool ??= new Totals();

                rows.Add(new ProviderFinanceRowVDto
                {
                    ProviderId = p.Id,
                    UserId = p.UserId,
                    Name = $"{p.FirstName} {p.LastName}".Trim(),
                    Mobile = p.Mobile,
                    Active = p.Active,
                    StoreCount = storeMap.Count(s => s.ProviderId == p.Id && !s.Deleted),
                    GroomerCount = groomerMap.Count(g => g.ProviderId == p.Id && !g.Deleted),
                    ClinicCount = clinicMap.Count(g => g.ProviderId == p.Id && !g.Deleted),
                    CoachCount = coachMap.Count(g => g.ProviderId == p.Id && !g.Deleted),
                    SchoolCount = schoolCounts.TryGetValue(p.Id, out var sc) ? sc : 0,
                    PansionCount = pansionCounts.TryGetValue(p.Id, out var pc) ? pc : 0,
                    ConsultationUnsettled = consultationPool.UnsettledShare,
                    StoreUnsettled = storePool.UnsettledShare,
                    GroomerUnsettled = groomerPool.UnsettledShare,
                    ClinicUnsettled = clinicPool.UnsettledShare,
                    CoachUnsettled = coachPool.UnsettledShare,
                    SchoolUnsettled = schoolPool.UnsettledShare,
                    PansionUnsettled = pansionPool.UnsettledShare,
                    ActivityTotals = new[] {
                        ToSummary(SettlementKindEnum.Consultation, consultationPool, cns, 0, 0),
                        ToSummary(SettlementKindEnum.Store, storePool, null, 0, 0),
                        ToSummary(SettlementKindEnum.Groomer, groomerPool, null, 0, 0),
                        ToSummary(SettlementKindEnum.Clinic, clinicPool, null, 0, 0),
                        ToSummary(SettlementKindEnum.Coach, coachPool, null, 0, 0),
                        ToSummary(SettlementKindEnum.School, schoolPool, null, 0, 0),
                        ToSummary(SettlementKindEnum.Pansion, pansionPool, null, 0, 0),
                    }.ToList(),
                    TotalUnsettled = consultationPool.UnsettledShare + storePool.UnsettledShare + groomerPool.UnsettledShare + clinicPool.UnsettledShare + coachPool.UnsettledShare + schoolPool.UnsettledShare + pansionPool.UnsettledShare,
                    TotalSettled = consultationPool.SettledShare + storePool.SettledShare + groomerPool.SettledShare + clinicPool.SettledShare + coachPool.SettledShare + schoolPool.SettledShare + pansionPool.SettledShare,
                    PaidOut = (cns?.Paid ?? 0) + (ss?.Paid ?? 0) + (gs?.Paid ?? 0) + (cls?.Paid ?? 0) + (cos?.Paid ?? 0) + (schs?.Paid ?? 0) + (pns?.Paid ?? 0) + (netStats?.Paid ?? 0),
                    LastSettlementDate = new[] { cns?.Last, ss?.Last, gs?.Last, cls?.Last, cos?.Last, schs?.Last, pns?.Last, netStats?.Last }.Max(),
                    HasApprovedCard = usersWithCard.Contains(p.UserId),
                });
            }

            if (input.HasFinalShare == true)
                rows = rows.Where(r => r.ActivityTotals.Sum(pool => pool.FinalProviderShare) > 0).ToList();
            else if (input.HasFinalShare == false)
                rows = rows.Where(r => r.ActivityTotals.Sum(pool => pool.FinalProviderShare) <= 0).ToList();

            if (input.HasUnsettled == true)
                rows = rows.Where(r => r.TotalUnsettled > 0).ToList();
            else if (input.HasUnsettled == false)
                rows = rows.Where(r => r.TotalUnsettled <= 0).ToList();

            rows = input.SortBy == Common.Enumerable.SortEnum.Old
                ? rows.OrderBy(r => r.ProviderId).ToList()
                : rows.OrderByDescending(r => r.ActivityTotals.Sum(pool => pool.FinalProviderShare)).ThenByDescending(r => r.ProviderId).ToList();

            var result = new ProviderFinanceSearchVDto
            {
                PageIndex = pageIndex,
                PageSize = pageSize,
                TotalCount = rows.Count,
                List = rows.Skip((pageIndex - 1) * pageSize).Take(pageSize).ToList(),
                UnassignedVenues = await UnassignedVenuesAsync(),
            };
            return result;
        }

        private async Task<List<ProviderUnassignedVenueVDto>> UnassignedVenuesAsync()
        {

            var stores = await _context.Stores.AsNoTracking()
                .Where(s => s.ProviderId == null && !s.Deleted)
                .OrderBy(s => s.Id).Take(UnassignedVenueLimit)
                .Select(s => new ProviderUnassignedVenueVDto { Kind = SettlementKindEnum.Store, Id = s.Id, Name = s.Name })
                .ToListAsync();
            var groomers = await _context.Groomers.AsNoTracking()
                .Where(g => g.ProviderId == null && !g.Deleted)
                .OrderBy(g => g.Id).Take(UnassignedVenueLimit)
                .Select(g => new ProviderUnassignedVenueVDto { Kind = SettlementKindEnum.Groomer, Id = g.Id, Name = g.Name })
                .ToListAsync();

            var clinics = await _context.Clinics.AsNoTracking()
                .Where(g => g.ProviderId == null && !g.Deleted)
                .OrderBy(g => g.Id).Take(UnassignedVenueLimit)
                .Select(g => new ProviderUnassignedVenueVDto { Kind = SettlementKindEnum.Clinic, Id = g.Id, Name = g.Name })
                .ToListAsync();
            var coaches = await _context.Coaches.AsNoTracking()
                .Where(g => g.ProviderId == null && !g.Deleted)
                .OrderBy(g => g.Id).Take(UnassignedVenueLimit)
                .Select(g => new ProviderUnassignedVenueVDto { Kind = SettlementKindEnum.Coach, Id = g.Id, Name = g.Name })
                .ToListAsync();
            var schools = await _context.Schools.AsNoTracking()
                .Where(g => g.ProviderId == null && !g.Deleted)
                .OrderBy(g => g.Id).Take(UnassignedVenueLimit)
                .Select(g => new ProviderUnassignedVenueVDto { Kind = SettlementKindEnum.School, Id = g.Id, Name = g.Name })
                .ToListAsync();
            var pansions = await _context.Pansions.AsNoTracking()
                .Where(g => g.ProviderId == null && !g.Deleted)
                .OrderBy(g => g.Id).Take(UnassignedVenueLimit)
                .Select(g => new ProviderUnassignedVenueVDto { Kind = SettlementKindEnum.Pansion, Id = g.Id, Name = g.Name })
                .ToListAsync();
            return stores.Concat(groomers).Concat(clinics).Concat(coaches).Concat(schools).Concat(pansions).ToList();
        }


        public async Task<BaseResultDto<ProviderFinanceDetailVDto>> GetDetailAsync(long providerId)
        {
            var provider = await _context.Providers.AsNoTracking()
                .Where(p => p.Id == providerId && !p.Deleted)
                .Select(p => new { p.Id, p.UserId, p.Active, p.User.FirstName, p.User.LastName, p.User.Mobile })
                .FirstOrDefaultAsync();
            if (provider == null)
                return new BaseResultDto<ProviderFinanceDetailVDto>(false, Resource.Notification.ProviderNotFound, null);

            var stores = await _context.Stores.AsNoTracking()
                .Where(s => s.ProviderId == providerId)
                .OrderBy(s => s.Id)
                .Select(s => new { s.Id, s.Name, s.Active, s.Deleted })
                .ToListAsync();

            var groomers = await _context.Groomers.AsNoTracking()
                .Where(g => g.ProviderId == providerId)
                .OrderBy(g => g.Id)
                .Select(g => new { g.Id, g.Name, g.Active, g.Deleted })
                .ToListAsync();

            var clinics = await _context.Clinics.AsNoTracking()
                .Where(g => g.ProviderId == providerId)
                .OrderBy(g => g.Id)
                .Select(g => new { g.Id, g.Name, g.Active, g.Deleted })
                .ToListAsync();
            var coaches = await _context.Coaches.AsNoTracking()
                .Where(g => g.ProviderId == providerId)
                .OrderBy(g => g.Id)
                .Select(g => new { g.Id, g.Name, g.Active, g.Deleted })
                .ToListAsync();

            var groomerTotals = await GroomerTotalsAsync(groomers.Select(g => g.Id).ToList());
            var clinicTotals = await ClinicTotalsAsync(clinics.Select(g => g.Id).ToList());
            var coachTotals = await CoachTotalsAsync(coaches.Select(g => g.Id).ToList());
            var storeData = await LoadStoreDataAsync(stores.Select(s => s.Id).ToList());
            var stats = await SettlementStatsAsync(new[] { providerId });

            var storeToProvider = stores.ToDictionary(s => s.Id, _ => providerId);
            var venues = new List<ProviderFinanceVenueVDto>();


            var groomerPool = new Totals();
            foreach (var g in groomers)
            {
                groomerTotals.TryGetValue(g.Id, out var t);
                t ??= new Totals();
                groomerPool.Add(t);
                venues.Add(ToVenue(SettlementKindEnum.Groomer, g.Id, g.Name, g.Active, g.Deleted, t));
            }

            var clinicPool = new Totals();
            foreach (var g in clinics)
            {
                clinicTotals.TryGetValue(g.Id, out var t);
                t ??= new Totals();
                clinicPool.Add(t);
                venues.Add(ToVenue(SettlementKindEnum.Clinic, g.Id, g.Name, g.Active, g.Deleted, t));
            }
            var coachPool = new Totals();
            foreach (var g in coaches)
            {
                coachTotals.TryGetValue(g.Id, out var t);
                t ??= new Totals();
                coachPool.Add(t);
                venues.Add(ToVenue(SettlementKindEnum.Coach, g.Id, g.Name, g.Active, g.Deleted, t));
            }

            var schoolPool = new Totals();
            var schoolRows = await _context.Schools.AsNoTracking()
                .Where(s => s.ProviderId == providerId)
                .OrderBy(s => s.Id)
                .Select(s => new { s.Id, s.Name, s.Active, s.Deleted })
                .ToListAsync();
            var schoolTotals = (await ProviderFinanceQueries.SchoolReserveGroupsBySchool(_context, providerId).ToListAsync())
                .ToDictionary(r => r.Key, r => new Totals { Count = r.Count, UnsettledCount = r.UnsettledCount, ServiceAmount = r.ServiceAmount, FinalProviderShare = r.FinalProviderShare, ProviderShare = r.ProviderShare, SiteShare = r.SiteShare, SettledShare = r.SettledShare, UnsettledShare = r.UnsettledShare });
            foreach (var s in schoolRows)
            {
                schoolTotals.TryGetValue(s.Id, out var t);
                t ??= new Totals();
                schoolPool.Add(t);
                venues.Add(ToVenue(SettlementKindEnum.School, s.Id, s.Name, s.Active, s.Deleted, t));
            }

            var pansionPool = new Totals();
            var pansionRows = await _context.Pansions.AsNoTracking()
                .Where(s => s.ProviderId == providerId)
                .OrderBy(s => s.Id)
                .Select(s => new { s.Id, s.Name, s.Active, s.Deleted })
                .ToListAsync();
            var pansionTotals = (await ProviderFinanceQueries.PansionReserveGroupsByPansion(_context, providerId).ToListAsync())
                .ToDictionary(r => r.Key, r => new Totals { Count = r.Count, UnsettledCount = r.UnsettledCount, ServiceAmount = r.ServiceAmount, FinalProviderShare = r.FinalProviderShare, ProviderShare = r.ProviderShare, SiteShare = r.SiteShare, SettledShare = r.SettledShare, UnsettledShare = r.UnsettledShare });
            foreach (var s in pansionRows)
            {
                pansionTotals.TryGetValue(s.Id, out var t);
                t ??= new Totals();
                pansionPool.Add(t);
                venues.Add(ToVenue(SettlementKindEnum.Pansion, s.Id, s.Name, s.Active, s.Deleted, t));
            }

            var storePool = StorePoolTotals(storeData, storeToProvider, providerId, out var notReceived, out var shared);
            shared = await SettlementSources.UnallocatedStoreOrders(_context, stores.Select(s => s.Id).ToList()).CountAsync();
            foreach (var s in stores)
            {
                var t = new Totals();
                foreach (var row in storeData.Rows.Where(r => r.StoreId == s.Id && storeData.Spans.TryGetValue(r.OrderId, out var span) && span.StoreCount == 1))
                    t.Add(row.StoreShare, row.SiteShare, row.Permitted, row.DeliveryPrice);
                venues.Add(ToVenue(SettlementKindEnum.Store, s.Id, s.Name, s.Active, s.Deleted, t));
            }

            stats.TryGetValue((providerId, SettlementKindEnum.Store), out var ss);
            stats.TryGetValue((providerId, SettlementKindEnum.Groomer), out var gs);
            stats.TryGetValue((providerId, SettlementKindEnum.Clinic), out var cls);
            stats.TryGetValue((providerId, SettlementKindEnum.Coach), out var cos);
            stats.TryGetValue((providerId, SettlementKindEnum.School), out var schs);
            stats.TryGetValue((providerId, SettlementKindEnum.Pansion), out var pns);
            stats.TryGetValue((providerId, SettlementKindEnum.Consultation), out var cns);
            var consultationTotals = await ProviderConsultationTotalsAsync(new[] { providerId });
            clinicPool.Add(consultationTotals.GetValueOrDefault((providerId, SettlementKindEnum.Clinic)));
            coachPool.Add(consultationTotals.GetValueOrDefault((providerId, SettlementKindEnum.Coach)));
            var consultationPool = consultationTotals.GetValueOrDefault((providerId, SettlementKindEnum.Consultation)) ?? new Totals();
            var cashBalances = await CashBalancesAsync(new[] { providerId });
            ApplyCashBalances(cashBalances, groomerPool, clinicPool, coachPool, schoolPool, pansionPool);
            foreach (var cash in cashBalances)
            {
                var venue = venues.FirstOrDefault(v => v.Id == cash.VenueId && v.Kind.ToString().Equals(cash.Kind, StringComparison.OrdinalIgnoreCase));
                if (venue == null) continue;
                venue.ItemCount += cash.Count;
                venue.ProviderShare -= cash.Amount;
                if (cash.Settled) venue.SettledShare -= cash.Amount;
                else { venue.UnsettledCount += cash.Count; venue.UnsettledShare -= cash.Amount; }
            }

            var detail = new ProviderFinanceDetailVDto
            {
                ProviderId = provider.Id,
                UserId = provider.UserId,
                Name = $"{provider.FirstName} {provider.LastName}".Trim(),
                Mobile = provider.Mobile,
                Active = provider.Active,
                PaidOut = stats.Values.Sum(s => s.Paid),
                ConsultationPool = ToSummary(SettlementKindEnum.Consultation, consultationPool, cns, 0, 0),
                StorePool = ToSummary(SettlementKindEnum.Store, storePool, ss, notReceived, shared),
                GroomerPool = ToSummary(SettlementKindEnum.Groomer, groomerPool, gs, 0, 0),
                ClinicPool = ToSummary(SettlementKindEnum.Clinic, clinicPool, cls, 0, 0),
                CoachPool = ToSummary(SettlementKindEnum.Coach, coachPool, cos, 0, 0),
                SchoolPool = ToSummary(SettlementKindEnum.School, schoolPool, schs, 0, 0),
                PansionPool = ToSummary(SettlementKindEnum.Pansion, pansionPool, pns, 0, 0),
                Venues = venues,
                Cards = GetCards(provider.UserId),
            };
            detail.StorePool.AccountingReviewRequiredCount = await SettlementSources.InconsistentStoreOrders(_context, stores.Select(s => s.Id).ToList()).CountAsync();
            return new BaseResultDto<ProviderFinanceDetailVDto>(true, detail);
        }

        private static ProviderFinanceVenueVDto ToVenue(SettlementKindEnum kind, long id, string name, bool active, bool deleted, Totals t)
            => new ProviderFinanceVenueVDto
            {
                Kind = kind,
                Id = id,
                Name = name,
                Active = active,
                Deleted = deleted,
                ItemCount = t.Count,
                UnsettledCount = t.UnsettledCount,
                ServiceAmount = t.ServiceAmount,
                FinalProviderShare = t.FinalProviderShare,
                ProviderShare = t.ProviderShare,
                SiteShare = t.SiteShare,
                DeliveryPrice = t.DeliveryPrice,
                SettledShare = t.SettledShare,
                UnsettledShare = t.UnsettledShare,
            };

        private static ProviderPoolSummaryVDto ToSummary(SettlementKindEnum kind, Totals t, SettlementStat stat, int notReceived, int shared)
            => new ProviderPoolSummaryVDto
            {
                Kind = kind,
                ItemCount = t.Count,
                UnsettledCount = t.UnsettledCount,
                ServiceAmount = t.ServiceAmount,
                FinalProviderShare = t.FinalProviderShare,
                ProviderShare = t.ProviderShare,
                SiteShare = t.SiteShare,
                DeliveryPrice = t.DeliveryPrice,
                SettledShare = t.SettledShare,
                UnsettledShare = t.UnsettledShare,
                PaidOut = stat?.Paid ?? 0,
                SettlementCount = stat?.Count ?? 0,
                LastSettlementDate = stat?.Last,
                NotReceivedCount = notReceived,
                SharedOrderCount = shared,
            };

        private List<ProviderFinanceCardVDto> GetCards(long userId)
        {
            var search = _bankCards.Search(new UserBankCardInputDto { UserId = userId, PageIndex = 1, PageSize = 50 });
            return (search.List ?? new List<UserBankCardVDto>())
                .Select(x => new ProviderFinanceCardVDto
                {
                    Id = x.Id,
                    BankName = x.BankCard?.BankName,
                    CardNumber = x.CardNumber,
                    ShebaNumber = x.ShebaNumber,
                    CardHolderName = x.CardHolderName,
                    Approved = x.Approved,
                })
                .ToList();
        }


        public async Task<BaseResultDto<ProviderTransactionSearchVDto>> GetTransactionsAsync(long providerId, ProviderTransactionInputDto input)
        {
            input ??= new ProviderTransactionInputDto();
            if (input.Kind.HasValue && !Enum.IsDefined(input.Kind.Value))
                return new BaseResultDto<ProviderTransactionSearchVDto>(false, Resource.Notification.SettlementKindInvalid, null);
            if (!await _context.Providers.AsNoTracking().AnyAsync(p => p.Id == providerId && !p.Deleted))
                return new BaseResultDto<ProviderTransactionSearchVDto>(false, Resource.Notification.ProviderNotFound, null);

            // The existing provider-only consultation endpoint still reads the original direct purchases.
            if (input.Kind == SettlementKindEnum.Consultation)
                return TransactionPage(await PendingProviderConsultationItemsAsync(providerId, input.Permitted), input);

            var items = new List<ProviderPendingItemVDto>();
            foreach (var kind in SettlementSources.ActivityKinds)
            {
                if (input.Kind.HasValue && input.Kind.Value != kind) continue;
                var rows = await GetPoolItemsAsync(providerId, kind, input.Permitted);
                foreach (var row in rows)
                {
                    row.Kind = kind;
                    if (row.VenueIds.Count == 0) row.VenueIds.Add(row.VenueId);
                }
                items.AddRange(rows);
            }

            return TransactionPage(items, input);
        }

        public async Task<BaseResultDto<ProviderTransactionSearchVDto>> GetVenueTransactionsAsync(SettlementKindEnum kind, long venueId, ProviderTransactionInputDto input)
        {
            input ??= new ProviderTransactionInputDto();
            var ids = new[] { venueId };
            var permitted = input.Permitted;
            var items = kind switch
            {
                SettlementKindEnum.Clinic => await PendingClinicItemsAsync(ids, permitted),
                SettlementKindEnum.Coach => await PendingCoachItemsAsync(ids, permitted),
                SettlementKindEnum.Groomer => await PendingGroomerItemsAsync(ids, permitted),
                SettlementKindEnum.School => await PendingSchoolItemsAsync(
                    SettlementSources.SettleableSchoolReserves(_context).Where(r => r.SchoolCourse.SchoolId == venueId), permitted),
                SettlementKindEnum.Pansion => await PendingPansionItemsAsync(
                    SettlementSources.SettleablePansionReserves(_context).Where(r => r.PansionId == venueId), permitted),
                SettlementKindEnum.Store => await PendingStoreItemsAsync(_context.Stores.Where(s => s.Id == venueId), permitted),
                _ => null,
            };
            if (items == null)
                return new BaseResultDto<ProviderTransactionSearchVDto>(false, Resource.Notification.SettlementKindInvalid, null);
            items.AddRange(await CashItemsAsync(kind, null, venueId, permitted));
            foreach (var item in items)
            {
                item.Kind = kind;
                if (item.VenueIds.Count == 0) item.VenueIds.Add(item.VenueId);
            }
            return TransactionPage(items, input);
        }

        private static BaseResultDto<ProviderTransactionSearchVDto> TransactionPage(List<ProviderPendingItemVDto> items, ProviderTransactionInputDto input)
        {
            var pageIndex = Math.Max(1, input.PageIndex);
            var pageSize = Math.Clamp(input.PageSize, 1, 100);
            var filtered = items.AsEnumerable();
            if (input.ThisMonth)
            {
                var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran"));
                var calendar = new System.Globalization.PersianCalendar();
                var start = calendar.ToDateTime(calendar.GetYear(now), calendar.GetMonth(now), 1, 0, 0, 0, 0);
                var end = calendar.AddMonths(start, 1);
                filtered = filtered.Where(i => i.CompletedAt >= start && i.CompletedAt < end);
            }
            if (input.VenueId.HasValue)
                filtered = filtered.Where(i => i.VenueIds.Contains(input.VenueId.Value));
            if (!string.IsNullOrWhiteSpace(input.Q))
            {
                var q = input.Q.Trim();
                filtered = filtered.Where(i => (i.Code?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (i.BookerFullName?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (i.VenueName?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false));
            }
            var matches = filtered.OrderByDescending(i => i.CompletedAt).ThenBy(i => i.Kind).ThenBy(i => i.VenueId)
                .ThenBy(i => i.Type).ThenBy(i => i.Id, StringComparer.Ordinal).ToList();
            var result = new ProviderTransactionSearchVDto
            {
                TotalCount = matches.Count,
                OrderCount = matches.Count(i => i.Type == "Order"),
                ReserveCount = matches.Count(i => i.Type != "Order"),
                PaymentPrice = matches.Sum(i => i.PaymentPrice),
                ServiceAmount = matches.Sum(i => i.ServiceAmount ?? i.PaymentPrice),
                FinalProviderShare = matches.Sum(i => i.FinalProviderShare ?? i.ProviderShare),
                ProviderShare = matches.Sum(i => i.ProviderShare),
                SiteShare = matches.Sum(i => i.SiteShare),
                DeliveryPrice = matches.Sum(i => i.DeliveryPrice ?? 0),
                List = matches.Skip((pageIndex - 1) * pageSize).Take(pageSize).ToList(),
            };
            return new BaseResultDto<ProviderTransactionSearchVDto>(true, result);
        }

        private Task<List<ProviderPendingItemVDto>> PendingProviderConsultationItemsAsync(long providerId, bool? permitted, SettlementKindEnum? kind = null)
        {
            var source = SettlementSources.ProviderConsultationPurchases(_context, new[] { providerId }).AsNoTracking();
            var rows = ConsultationReservationQuery.Classify(source)
                .Where(row => !kind.HasValue || row.Kind == kind.Value)
                .Select(row => new
                {
                    row.Purchase, row.Kind, row.VenueName,
                    Permitted = row.Purchase.Permitted || _context.SettlementReservations.Any(link => link.ConsultationPurchaseId == row.Purchase.Id),
                });
            return rows.Where(row => !permitted.HasValue || row.Permitted == permitted.Value)
                .Select(row => new ProviderPendingItemVDto
                {
                    Id = row.Purchase.Id.ToString(), Type = "Consultation", Kind = row.Kind,
                    VenueName = row.VenueName, Code = row.Purchase.PurchaseCode,
                    BookerFullName = (row.Purchase.User.FirstName + " " + row.Purchase.User.LastName).Trim(),
                    CompletedAt = row.Purchase.OnlineSession.EndDate ?? row.Purchase.ExpireDate ?? row.Purchase.StartDate ?? row.Purchase.CreateDate,
                    Permitted = row.Permitted, PaymentPrice = row.Purchase.PaymentPrice,
                    ServiceAmount = row.Purchase.ProviderShare + row.Purchase.SiteShare, FinalProviderShare = row.Purchase.ProviderShare,
                    ProviderShare = row.Purchase.ProviderShare, SiteShare = row.Purchase.SiteShare,
                    CommissionPercent = row.Purchase.CommissionPercent, StatusLabel = "تکمیل‌شده",
                }).ToListAsync();
        }

        private sealed record CashBalance(long ProviderId, long VenueId, string Kind, bool Settled, int Count, double Amount);

        private Task<List<CashBalance>> CashBalancesAsync(IEnumerable<long> providerIds) =>
            _context.Set<ReservationTransferSettlement>().AsNoTracking().Where(s => s.CashReceivedBy.HasValue && s.CashProviderId.HasValue && providerIds.Contains(s.CashProviderId.Value))
                .GroupBy(s => new { Provider = s.CashProviderId.Value, Venue = s.CashVenueId.Value, s.Kind, Settled = s.CashSettlementId.HasValue })
                .Select(g => new CashBalance(g.Key.Provider, g.Key.Venue, g.Key.Kind, g.Key.Settled, g.Count(), g.Sum(s => s.ReceivedAmount))).ToListAsync();

        private static void ApplyCashBalances(IEnumerable<CashBalance> balances, Totals groomer, Totals clinic, Totals coach, Totals school, Totals pansion)
        {
            foreach (var c in balances)
            {
                var pool = c.Kind switch { "groomer" => groomer, "clinic" => clinic, "coach" => coach, "school" => school, "pansion" => pansion, _ => null };
                if (pool == null) continue;
                pool.Count += c.Count;
                pool.ProviderShare -= c.Amount;
                if (c.Settled) pool.SettledShare -= c.Amount;
                else { pool.UnsettledCount += c.Count; pool.UnsettledShare -= c.Amount; }
            }
        }

        private Task<List<ProviderPendingItemVDto>> CashItemsAsync(SettlementKindEnum kind, long? providerId, long? venueId, bool? permitted)
        {
            var label = kind.ToString().ToLowerInvariant();
            return _context.Set<ReservationTransferSettlement>().AsNoTracking().Where(s => s.Kind == label && s.CashReceivedBy.HasValue &&
                (!providerId.HasValue || s.CashProviderId == providerId) && (!venueId.HasValue || s.CashVenueId == venueId) &&
                (!permitted.HasValue || s.CashSettlementId.HasValue == permitted.Value))
                .Select(s => new ProviderPendingItemVDto { Type = "TransferCash", Id = s.TransferId.ToString(), Code = s.ReserveId.ToString(),
                    VenueName = "وصول حضوری کسری پیش‌پرداخت", StatusLabel = "دریافت حضوری", CompletedAt = s.ReceivedAt,
                    VenueId = s.CashVenueId.Value, Permitted = s.CashSettlementId.HasValue, ServiceAmount = 0, FinalProviderShare = 0,
                    ProviderShare = -s.ReceivedAmount }).ToListAsync();
        }

        private async Task<List<ProviderPendingItemVDto>> GetPoolItemsAsync(long providerId, SettlementKindEnum kind, bool? permitted = false)
        {
            var items = await (kind switch
            {
                SettlementKindEnum.Consultation => PendingProviderConsultationItemsAsync(providerId, permitted, kind),
                SettlementKindEnum.Store => PendingStoreItemsAsync(_context.Stores.Where(s => s.ProviderId == providerId), permitted),
                SettlementKindEnum.Groomer => PendingGroomerItemsAsync(providerId, permitted),
                SettlementKindEnum.Clinic => PendingClinicItemsAsync(providerId, permitted),
                SettlementKindEnum.Coach => PendingCoachItemsAsync(providerId, permitted),
                SettlementKindEnum.School => PendingSchoolItemsAsync(SettlementSources.ProviderSchoolReserves(_context, providerId), permitted),
                SettlementKindEnum.Pansion => PendingPansionItemsAsync(SettlementSources.ProviderPansionReserves(_context, providerId), permitted),
                _ => Task.FromResult(new List<ProviderPendingItemVDto>()),
            });
            if (kind is SettlementKindEnum.Clinic or SettlementKindEnum.Coach)
                items.AddRange(await PendingProviderConsultationItemsAsync(providerId, permitted, kind));
            items.AddRange(await CashItemsAsync(kind, providerId, null, permitted));
            return items;
        }

        public async Task<BaseResultDto<ProviderPendingVDto>> GetPendingAsync(long providerId, SettlementKindEnum kind)
        {
            var provider = await _context.Providers.AsNoTracking()
                .Where(p => p.Id == providerId && !p.Deleted)
                .Select(p => new { p.Id, p.UserId, p.User.FirstName, p.User.LastName })
                .FirstOrDefaultAsync();
            if (provider == null)
                return new BaseResultDto<ProviderPendingVDto>(false, Resource.Notification.ProviderNotFound, null);

            if (!Enum.IsDefined(kind)) return new BaseResultDto<ProviderPendingVDto>(false, Resource.Notification.SettlementKindInvalid, null);
            var kinds = kind == SettlementKindEnum.ProviderNet ? SettlementSources.ActivityKinds : new[] { kind };
            var items = new List<ProviderPendingItemVDto>();
            foreach (var activity in kinds)
            {
                var poolItems = await GetPoolItemsAsync(providerId, activity);
                foreach (var row in poolItems) row.Kind = activity;
                items.AddRange(poolItems);
            }
            var snapshot = items.Select(i => new SettlementPreviewItem(i.Type, i.Id, i.ProviderShare, i.SiteShare, i.DeliveryPrice ?? 0, i.Kind)).ToList();
            var balance = SettlementPreviewSnapshot.GetBalance(snapshot);

            var result = new ProviderPendingVDto
            {
                PreviewToken = SettlementPreviewSnapshot.Create(provider.Id, kind, snapshot),
                Kind = kind,
                ProviderId = provider.Id,
                ProviderName = $"{provider.FirstName} {provider.LastName}".Trim(),
                ItemCount = items.Count,
                PaymentPrice = items.Sum(i => i.PaymentPrice),
                SiteShare = items.Sum(i => i.SiteShare),
                DeliveryPrice = items.Sum(i => i.DeliveryPrice ?? 0),
                ProviderShare = balance.Net,
                Credit = balance.Credit,
                Debt = balance.Debt,
                NotReceivedCount = items.Count(i => i.NotReceived),
                Items = items,
                Cards = GetCards(provider.UserId),
                Breakdown = items.GroupBy(i => i.Kind).Select(g => new ProviderPendingBreakdownVDto
                {
                    Kind = g.Key,
                    Type = g.Key == SettlementKindEnum.Store ? "Order" : g.Key.ToString(),
                    Count = g.Count(),
                    PaymentPrice = g.Sum(i => i.PaymentPrice),
                    SiteShare = g.Sum(i => i.SiteShare),
                    DeliveryPrice = g.Sum(i => i.DeliveryPrice ?? 0),
                    ProviderShare = g.Sum(i => i.ProviderShare),
                }).ToList(),
            };
            return new BaseResultDto<ProviderPendingVDto>(true, result);
        }



        /// <summary>رزروهای تکمیل‌شده‌ی تسویه‌نشده‌ی آرایشگاه‌ها؛ همان تعریف SettlementSources که تسویه می‌پردازد.</summary>
        private async Task<List<ProviderPendingItemVDto>> PendingGroomerItemsAsync(long providerId, bool? permitted = false)
        {
            var groomerIds = await _context.Groomers.AsNoTracking()
                .Where(g => g.ProviderId == providerId)
                .Select(g => g.Id)
                .ToListAsync();
            return await PendingGroomerItemsAsync(groomerIds, permitted);
        }

        private async Task<List<ProviderPendingItemVDto>> PendingGroomerItemsAsync(IReadOnlyCollection<long> groomerIds, bool? permitted)
        {
            if (groomerIds.Count == 0)
                return new List<ProviderPendingItemVDto>();

            return await SettlementSources.GroomerReserves(_context, groomerIds)
                .Where(r => !permitted.HasValue || r.Permitted == permitted.Value)
                .OrderBy(r => r.Id)
                .Select(r => new ProviderPendingItemVDto
                {
                    CompletedAt = r.DoneDate ?? r.CreateDate,
                    Id = r.Id.ToString(),
                    Permitted = r.Permitted,
                    VenueId = r.GroomerId,
                    VenueName = r.Groomer.Name,
                    Type = "Groomer",
                    Code = r.ReserveCode,
                    BookerFullName = (r.Booker.FirstName + " " + r.Booker.LastName).Trim(),
                    ServiceAmount = r.FinalAmount ?? r.Price,
                    FinalProviderShare = Math.Max(0d, (r.FinalAmount ?? r.Price) - r.RebatePrice - r.SiteShare),
                    PaymentPrice = r.PaymentPrice,
                    CommissionPercent = r.CommissionPercent,
                    SiteShare = r.SiteShare,
                    ProviderShare = r.ProviderShare,
                    StatusLabel = "Complete",
                })
                .ToListAsync();
        }

        private async Task<List<ProviderPendingItemVDto>> PendingClinicItemsAsync(long providerId, bool? permitted = false)
        {
            var clinicIds = await _context.Clinics.AsNoTracking()
                .Where(g => g.ProviderId == providerId)
                .Select(g => g.Id)
                .ToListAsync();
            return await PendingClinicItemsAsync(clinicIds, permitted);
        }

        private async Task<List<ProviderPendingItemVDto>> PendingClinicItemsAsync(IReadOnlyCollection<long> clinicIds, bool? permitted)
        {
            if (clinicIds.Count == 0)
                return new List<ProviderPendingItemVDto>();

            var items = await SettlementSources.ClinicReserves(_context, clinicIds)
                .Where(r => !permitted.HasValue || r.Permitted == permitted.Value)
                .OrderBy(r => r.Id)
                .Select(r => new ProviderPendingItemVDto
                {
                    CompletedAt = r.DoneDate ?? r.CreateDate,
                    Id = r.Id.ToString(),
                    Permitted = r.Permitted,
                    VenueId = r.ClinicId,
                    VenueName = r.Clinic.Name,
                    Type = "Clinic",
                    Code = r.ReserveCode,
                    BookerFullName = (r.Booker.FirstName + " " + r.Booker.LastName).Trim(),
                    ServiceAmount = r.FinalAmount ?? r.Price,
                    FinalProviderShare = Math.Max(0d, (r.FinalAmount ?? r.Price) - r.RebatePrice - r.SiteShare),
                    PaymentPrice = r.PaymentPrice,
                    CommissionPercent = r.CommissionPercent,
                    SiteShare = r.SiteShare,
                    ProviderShare = r.ProviderShare,
                    StatusLabel = "Complete",
                })
                .ToListAsync();
            items.AddRange(await SettlementSources.ClinicConsultationPurchases(_context, clinicIds)
                .Where(p => !permitted.HasValue || p.Permitted == permitted.Value)
                .OrderBy(p => p.Id)
                .Select(p => new ProviderPendingItemVDto
                {
                    CompletedAt = (p.OnlineSession != null ? p.OnlineSession.EndDate : null) ?? p.ExpireDate ?? p.StartDate ?? p.CreateDate,
                    Id = p.Id.ToString(),
                    Permitted = p.Permitted,
                    VenueId = p.ClinicId.Value,
                    VenueName = p.Clinic.Name,
                    Type = "Consultation",
                    Code = p.PurchaseCode,
                    BookerFullName = (p.User.FirstName + " " + p.User.LastName).Trim(),
                    ServiceAmount = p.ProviderShare + p.SiteShare,
                    FinalProviderShare = p.ProviderShare,
                    PaymentPrice = p.PaymentPrice,
                    CommissionPercent = p.CommissionPercent,
                    SiteShare = p.SiteShare,
                    ProviderShare = p.ProviderShare,
                    StatusLabel = "Complete",
                })
                .ToListAsync());
            return items;
        }
        /// <summary>ثبت‌نام‌های تسویه‌نشده‌ی مدرسه‌های ارائه‌دهنده؛ همان تعریف SettlementSources.ProviderSchoolReserves که تسویه می‌پردازد.</summary>
        private async Task<List<ProviderPendingItemVDto>> PendingSchoolItemsAsync(IQueryable<SchoolReserve> reserves, bool? permitted)
        {
            return await reserves
                .Where(r => !permitted.HasValue || r.Permitted == permitted.Value)
                .OrderBy(r => r.Id)
                .Select(r => new ProviderPendingItemVDto
                {
                    CompletedAt = r.DoneDate ?? r.CreateDate,
                    Id = r.Id.ToString(),
                    Permitted = r.Permitted,
                    VenueId = r.SchoolCourse.SchoolId,
                    VenueName = r.SchoolCourse.School.Name,
                    Type = "School",
                    Code = r.ReserveCode,
                    BookerFullName = ((r.Booker.FirstName ?? "") + " " + (r.Booker.LastName ?? "")).Trim(),
                    ServiceAmount = r.FinalAmount ?? r.Price,
                    FinalProviderShare = Math.Max(0d, (r.FinalAmount ?? r.Price) - r.RebatePrice - r.SiteShare),
                    PaymentPrice = r.PaymentPrice,
                    CommissionPercent = r.CommissionPercent,
                    SiteShare = r.SiteShare,
                    ProviderShare = r.ProviderShare,
                    StatusLabel = null,
                }).ToListAsync();
        }

        /// <summary>رزروهای تسویه‌نشده‌ی پانسیون‌های ارائه‌دهنده؛ همان تعریف SettlementSources.ProviderPansionReserves که تسویه می‌پردازد.</summary>
        private async Task<List<ProviderPendingItemVDto>> PendingPansionItemsAsync(IQueryable<PansionReserve> reserves, bool? permitted)
        {
            return await reserves
                .Where(r => !permitted.HasValue || r.Permitted == permitted.Value)
                .OrderBy(r => r.Id)
                .Select(r => new ProviderPendingItemVDto
                {
                    CompletedAt = r.DoneDate ?? r.CreateDate,
                    Id = r.Id.ToString(),
                    Permitted = r.Permitted,
                    VenueId = r.PansionId,
                    VenueName = r.Pansion.Name,
                    Type = "Pansion",
                    Code = r.ReserveCode,
                    BookerFullName = ((r.Booker.FirstName ?? "") + " " + (r.Booker.LastName ?? "")).Trim(),
                    ServiceAmount = r.FinalAmount ?? r.Price,
                    FinalProviderShare = Math.Max(0d, (r.FinalAmount ?? r.Price) - r.RebatePrice - r.SiteShare),
                    PaymentPrice = r.PaymentPrice,
                    CommissionPercent = r.CommissionPercent,
                    SiteShare = r.SiteShare,
                    ProviderShare = r.ProviderShare,
                    StatusLabel = "Complete",
                }).ToListAsync();
        }

        private async Task<List<ProviderPendingItemVDto>> PendingCoachItemsAsync(long providerId, bool? permitted = false)
        {
            var coachIds = await _context.Coaches.AsNoTracking()
                .Where(g => g.ProviderId == providerId)
                .Select(g => g.Id)
                .ToListAsync();
            return await PendingCoachItemsAsync(coachIds, permitted);
        }

        private async Task<List<ProviderPendingItemVDto>> PendingCoachItemsAsync(IReadOnlyCollection<long> coachIds, bool? permitted)
        {
            if (coachIds.Count == 0)
                return new List<ProviderPendingItemVDto>();

            var items = await SettlementSources.CoachReserves(_context, coachIds)
                .Where(r => !permitted.HasValue || r.Permitted == permitted.Value)
                .OrderBy(r => r.Id)
                .Select(r => new ProviderPendingItemVDto
                {
                    CompletedAt = r.DoneDate ?? r.CreateDate,
                    Id = r.Id.ToString(),
                    Permitted = r.Permitted,
                    VenueId = r.CoachId,
                    VenueName = r.Coach.Name,
                    Type = "Coach",
                    Code = r.ReserveCode,
                    BookerFullName = (r.Booker.FirstName + " " + r.Booker.LastName).Trim(),
                    ServiceAmount = r.FinalAmount ?? r.Price,
                    FinalProviderShare = Math.Max(0d, (r.FinalAmount ?? r.Price) - r.RebatePrice - r.SiteShare),
                    PaymentPrice = r.PaymentPrice,
                    CommissionPercent = r.CommissionPercent,
                    SiteShare = r.SiteShare,
                    ProviderShare = r.ProviderShare,
                    StatusLabel = "Complete",
                })
                .ToListAsync();
            items.AddRange(await SettlementSources.CoachConsultationPurchases(_context, coachIds)
                .Where(p => !permitted.HasValue || p.Permitted == permitted.Value)
                .OrderBy(p => p.Id)
                .Select(p => new ProviderPendingItemVDto
                {
                    CompletedAt = (p.OnlineSession != null ? p.OnlineSession.EndDate : null) ?? p.ExpireDate ?? p.StartDate ?? p.CreateDate,
                    Id = p.Id.ToString(),
                    Permitted = p.Permitted,
                    VenueId = p.CoachId.Value,
                    VenueName = p.Coach.Name,
                    Type = "Consultation",
                    Code = p.PurchaseCode,
                    BookerFullName = (p.User.FirstName + " " + p.User.LastName).Trim(),
                    ServiceAmount = p.ProviderShare + p.SiteShare,
                    FinalProviderShare = p.ProviderShare,
                    PaymentPrice = p.PaymentPrice,
                    CommissionPercent = p.CommissionPercent,
                    SiteShare = p.SiteShare,
                    ProviderShare = p.ProviderShare,
                    StatusLabel = "Complete",
                })
                .ToListAsync());
            return items;
        }

        private async Task<List<ProviderPendingItemVDto>> PendingStoreItemsAsync(IQueryable<Store> source, bool? permitted)
        {
            var stores = await source.AsNoTracking()
                .Select(s => new { s.Id, s.Name })
                .ToListAsync();

            var seen = new Dictionary<string, ProviderPendingItemVDto>();
            var items = new List<ProviderPendingItemVDto>();
            foreach (var s in stores)
            {
                var finance = _financeStore.Search(new FinanceStoreInputDto { StoreId = s.Id, Permitted = permitted });
                if (!finance.IsSuccess || finance.Data == null)
                    throw new InvalidOperationException("گزارش مالی کامل دریافت نشد؛ دوباره تلاش کنید.");
                foreach (var o in finance.Data.FinanceProductOrders)
                {
                    if (seen.TryGetValue(o.ProductOrderId, out var existing))
                    {
                        existing.VenueIds.Add(s.Id);
                        existing.VenueName += "، " + s.Name;
                        continue;
                    }
                    var item = new ProviderPendingItemVDto
                    {
                        CompletedAt = o.CompletedAt,
                        Id = o.ProductOrderId,
                        Permitted = o.Permitted,
                        VenueIds = new List<long> { s.Id },
                        VenueId = s.Id,
                        VenueName = s.Name,
                        Type = "Order",
                        Code = o.OrderCode,
                        BookerFullName = o.BuyerFullName,
                        PaymentPrice = o.PaymentPrice,
                        CommissionPercent = o.CommissionPercent,
                        SiteShare = o.SiteShare,
                        ProviderShare = o.StoreShare,
                        GoodsPrice = o.GoodsPrice,
                        DeliveryPrice = o.DeliveryPrice,
                        CommissionAmount = o.CommissionAmount,
                        NetCommissionAmount = o.NetCommissionAmount,
                        PastilFundedAmount = o.PastilFundedAmount,
                        FundingSnapshotAvailable = o.FundingSnapshotAvailable,
                        SiteFundedDiscount = o.SiteFundedDiscount,
                        ProviderFundedDiscount = o.ProviderFundedDiscount,
                        AccountingReviewRequired = o.AccountingReviewRequired,
                        StatusLabel = o.StatusLabel,
                        NotReceived = o.UserReceived == false,
                    };
                    seen[o.ProductOrderId] = item;
                    items.Add(item);
                }
            }
            return items;
        }


        /// <summary>مجموع هر نمایندگی از چهار منبع تسویه (رزرو خدمت، پانسیون، مشاوره، مدرسه).</summary>



        /// <summary>مجموع ثبت‌نام مدرسه‌های فقط-ارائه‌دهنده (بدون نمایندگی) به‌ازای هر ارائه‌دهنده؛ جزو استخر «نمایندگی» است.</summary>
        private async Task<Dictionary<long, Totals>> ProviderSchoolTotalsAsync(IReadOnlyCollection<long> providerIds)
        {
            var result = new Dictionary<long, Totals>();
            if (providerIds.Count == 0)
                return result;
            foreach (var row in await ProviderFinanceQueries.ProviderSchoolReserveGroups(_context, providerIds).ToListAsync())
            {
                result[row.Key] = new Totals
                {
                    Count = row.Count,
                    UnsettledCount = row.UnsettledCount,
                    ServiceAmount = row.ServiceAmount,
                    FinalProviderShare = row.FinalProviderShare,
                    ProviderShare = row.ProviderShare,
                    SiteShare = row.SiteShare,
                    SettledShare = row.SettledShare,
                    UnsettledShare = row.UnsettledShare,
                };
            }
            return result;
        }

        /// <summary>مجموع رزرو پانسیون‌های ارائه‌دهنده (Pansion.ProviderId) به‌ازای هر ارائه‌دهنده؛ استخر «پانسیون».</summary>
        private async Task<Dictionary<(long ProviderId, SettlementKindEnum Kind), Totals>> ProviderConsultationTotalsAsync(IReadOnlyCollection<long> providerIds)
        {
            var result = new Dictionary<(long, SettlementKindEnum), Totals>();
            if (providerIds.Count == 0)
                return result;
            foreach (var row in await ProviderFinanceQueries.ProviderConsultationGroups(_context, providerIds).ToListAsync())
            {
                result[(row.Key, row.ActivityKind)] = new Totals
                {
                    Count = row.Count,
                    UnsettledCount = row.UnsettledCount,
                    ServiceAmount = row.ServiceAmount,
                    FinalProviderShare = row.FinalProviderShare,
                    ProviderShare = row.ProviderShare,
                    SiteShare = row.SiteShare,
                    SettledShare = row.SettledShare,
                    UnsettledShare = row.UnsettledShare,
                };
            }
            return result;
        }

        private async Task<Dictionary<long, Totals>> ProviderPansionTotalsAsync(IReadOnlyCollection<long> providerIds)
        {
            var result = new Dictionary<long, Totals>();
            if (providerIds.Count == 0)
                return result;
            foreach (var row in await ProviderFinanceQueries.ProviderPansionReserveGroups(_context, providerIds).ToListAsync())
            {
                result[row.Key] = new Totals
                {
                    Count = row.Count,
                    UnsettledCount = row.UnsettledCount,
                    ServiceAmount = row.ServiceAmount,
                    FinalProviderShare = row.FinalProviderShare,
                    ProviderShare = row.ProviderShare,
                    SiteShare = row.SiteShare,
                    SettledShare = row.SettledShare,
                    UnsettledShare = row.UnsettledShare,
                };
            }
            return result;
        }

        /// <summary>مجموع هر آرایشگاه از رزروهای تکمیل‌شده.</summary>
        private async Task<Dictionary<long, Totals>> GroomerTotalsAsync(IReadOnlyCollection<long> groomerIds)
        {
            var result = new Dictionary<long, Totals>();
            if (groomerIds.Count == 0)
                return result;
            foreach (var row in await ProviderFinanceQueries.GroomerReserveGroups(_context, groomerIds).ToListAsync())
            {
                result[row.Key] = new Totals
                {
                    Count = row.Count,
                    UnsettledCount = row.UnsettledCount,
                    ServiceAmount = row.ServiceAmount,
                    FinalProviderShare = row.FinalProviderShare,
                    ProviderShare = row.ProviderShare,
                    SiteShare = row.SiteShare,
                    SettledShare = row.SettledShare,
                    UnsettledShare = row.UnsettledShare,
                };
            }
            return result;
        }

        private async Task<Dictionary<long, Totals>> ClinicTotalsAsync(IReadOnlyCollection<long> clinicIds)
        {
            var result = new Dictionary<long, Totals>();
            if (clinicIds.Count == 0)
                return result;
            var rows = (await ProviderFinanceQueries.ClinicReserveGroups(_context, clinicIds).ToListAsync())
                .Concat(await ProviderFinanceQueries.ClinicConsultationGroups(_context, clinicIds).ToListAsync());
            foreach (var row in rows)
            {
                if (!result.TryGetValue(row.Key, out var t))
                    result[row.Key] = t = new Totals();
                t.Count += row.Count;
                t.UnsettledCount += row.UnsettledCount;
                t.ServiceAmount += row.ServiceAmount;
                t.FinalProviderShare += row.FinalProviderShare;
                t.ProviderShare += row.ProviderShare;
                t.SiteShare += row.SiteShare;
                t.SettledShare += row.SettledShare;
                t.UnsettledShare += row.UnsettledShare;
            }
            return result;
        }
        private async Task<Dictionary<long, Totals>> CoachTotalsAsync(IReadOnlyCollection<long> coachIds)
        {
            var result = new Dictionary<long, Totals>();
            if (coachIds.Count == 0)
                return result;
            var rows = (await ProviderFinanceQueries.CoachReserveGroups(_context, coachIds).ToListAsync())
                .Concat(await ProviderFinanceQueries.CoachConsultationGroups(_context, coachIds).ToListAsync());
            foreach (var row in rows)
            {
                if (!result.TryGetValue(row.Key, out var t))
                    result[row.Key] = t = new Totals();
                t.Count += row.Count;
                t.UnsettledCount += row.UnsettledCount;
                t.ServiceAmount += row.ServiceAmount;
                t.FinalProviderShare += row.FinalProviderShare;
                t.ProviderShare += row.ProviderShare;
                t.SiteShare += row.SiteShare;
                t.SettledShare += row.SettledShare;
                t.UnsettledShare += row.UnsettledShare;
            }
            return result;
        }

        private async Task<StoreData> LoadStoreDataAsync(IReadOnlyCollection<long> storeIds)
        {
            var data = new StoreData();
            if (storeIds.Count == 0)
                return data;

            data.Rows = await ProviderFinanceQueries.StoreOrderRows(_context, storeIds).ToListAsync();

            var orderIds = data.Rows.Select(r => r.OrderId).Distinct().ToList();
            if (orderIds.Count == 0)
                return data;

            data.Spans = (await ProviderFinanceQueries.OrderSpans(_context, orderIds).ToListAsync()).ToDictionary(x => x.OrderId);
            return data;
        }

        /// <summary>جمع استخر فروشگاه‌های یک ارائه‌دهنده؛ سفارش چندفروشگاهیِ همان ارائه‌دهنده فقط یک‌بار شمرده می‌شود.</summary>
        private static Totals StorePoolTotals(StoreData data, IReadOnlyDictionary<long, long> storeToProvider, long providerId, out int notReceived, out int shared)
        {
            var totals = new Totals();
            notReceived = 0;
            shared = 0;
            var seen = new HashSet<string>();
            foreach (var row in data.Rows)
            {
                if (!storeToProvider.TryGetValue(row.StoreId, out var owner) || owner != providerId || !seen.Add(row.OrderId))
                    continue;
                totals.Add(row.StoreShare, row.SiteShare, row.Permitted, row.DeliveryPrice);
                if (row.Permitted)
                    continue;
                if (row.UserReceived == false)
                    notReceived++;
                if (data.Spans.TryGetValue(row.OrderId, out var span) && span.ProviderCount > 1)
                    shared++;
            }
            return totals;
        }

        private async Task<Dictionary<(long ProviderId, SettlementKindEnum Kind), SettlementStat>> SettlementStatsAsync(IReadOnlyCollection<long> providerIds)
        {
            var rows = await ProviderFinanceQueries.SettlementStats(_context, providerIds).ToListAsync();
            return rows.ToDictionary(r => (r.ProviderId, r.Kind), r => new SettlementStat { Paid = r.Paid, Count = r.Count, Last = r.Last });
        }
    }
}
