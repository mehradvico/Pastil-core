using Application.Common.Enumerable;
using Application.Services.AgencySrvs.AgencySrv.Dto;
using Application.Services.AgencySrvs.AgencySrv.Iface;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Application.Common.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.AgencySrvs.AgencySrv
{
    public class AgencyService : IAgencyService
    {
        private const string InitialRatingsSetting = "ProviderShowcaseInitialRatings";
        private static readonly JsonSerializerOptions ShowcaseJsonOptions = new(JsonSerializerDefaults.Web);
        private readonly IDataBaseContext _context;
        private readonly ILogger<AgencyService> _logger;

        public AgencyService(IDataBaseContext context, ILogger<AgencyService> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<AgencySearchVDto> SearchAsync(AgencyInputDto input)
        {
            var pageIndex = Math.Max(1, input.PageIndex);
            var pageSize = Math.Clamp(input.PageSize, 1, 200);
            var take = (int)Math.Min(int.MaxValue, (long)pageIndex * pageSize);
            var now = DateTime.Now;
            var total = 0;
            var candidates = new List<AgencyRow>();

            foreach (var source in AgencyQueries.Sources(_context, input))
            {
                try
                {
                    var count = await source.CountAsync();
                    var rows = await AgencyQueries.Order(source, input.SortBy, now)
                        .Take(take).AsNoTracking().ToListAsync();
                    total += count;
                    candidates.AddRange(rows);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Agency list: one center kind failed to load and was skipped");
                }
            }

            var ordered = input.SortBy switch
            {
                SortEnum.Old => candidates.OrderBy(r => r.Id).ThenBy(r => r.Kind),
                SortEnum.MorePriority => candidates
                    .OrderBy(r => r.GoldAccountDate.HasValue && r.GoldAccountDate.Value > now ? 0 :
                        r.SilverAccountDate.HasValue && r.SilverAccountDate.Value > now ? 1 : 2)
                    .ThenByDescending(r => r.Id).ThenBy(r => r.Kind),
                _ => candidates.OrderByDescending(r => r.Id).ThenBy(r => r.Kind),
            };
            var skip = (int)Math.Min(int.MaxValue, (long)(pageIndex - 1) * pageSize);
            var list = ordered.Skip(skip).Take(pageSize)
                .Select(r => r.ToView()).ToList();

            return new AgencySearchVDto { PageIndex = pageIndex, PageSize = pageSize, TotalCount = total, List = list };
        }

        public async Task<IReadOnlyList<AgencyShowcaseVDto>> GetShowcaseAsync(int pageSize, CancellationToken cancellationToken)
        {
            var limit = Math.Clamp(pageSize, 1, 50);
            var input = new AgencyInputDto { Available = true, Approved = true };
            var sources = new[]
            {
                AgencyQueries.Clinics(_context, input),
                AgencyQueries.Groomers(_context, input),
                AgencyQueries.Coaches(_context, input),
                AgencyQueries.Pansions(_context, input),
                AgencyQueries.Schools(_context, input, websiteOnly: true),
            };
            var candidates = new List<ShowcaseCandidate>();

            foreach (var source in sources)
            {
                var identified = source
                    .Where(row => row.ProviderId > 0 || row.OwnerId > 0)
                    .Select(row => new
                    {
                        Branch = row,
                        User = row.ProviderUserId ?? (row.OwnerId > 0 ? row.OwnerId : (long?)null),
                        JoinedAt = row.ProviderCreatedAt > DateTime.MinValue
                            ? row.ProviderCreatedAt
                            : row.BranchCreatedAt > DateTime.MinValue ? row.BranchCreatedAt : null,
                    });
                var branchIds = identified
                    .GroupBy(row => new { row.User, Provider = row.User == null ? row.Branch.ProviderId : null })
                    .Select(group => group.Min(row => row.Branch.Id));

                // Fetch display fields by key after limiting the candidates.
                var branches = await identified
                    .Where(row => branchIds.Contains(row.Branch.Id))
                    .OrderBy(row => row.JoinedAt == null)
                    .ThenBy(row => row.JoinedAt)
                    .ThenBy(row => row.Branch.Id)
                    .Take(limit)
                    .Where(row => _context.Cities.Any(city => city.Id == row.Branch.CityId))
                    .Select(row => new ShowcaseCandidate(row.User, row.User == null ? row.Branch.ProviderId : null, row.JoinedAt,
                        new AgencyShowcaseVDto(row.Branch.Kind, row.Branch.Id, row.Branch.Name,
                            _context.Neighborhoods.Where(neighborhood => neighborhood.Id == row.Branch.NeighborhoodId)
                                .Select(neighborhood => neighborhood.Name).FirstOrDefault() ?? row.Branch.AddressValue,
                            _context.Cities.Where(city => city.Id == row.Branch.CityId)
                                .Select(city => city.Name).FirstOrDefault(),
                            row.Branch.RateAvg,
                            _context.Pictures.Where(picture => picture.Id == row.Branch.PictureId)
                                .Select(picture => picture.Url + "/" + picture.Name).FirstOrDefault(),
                            _context.Pictures.Where(picture => picture.Id == row.Branch.IconId)
                                .Select(picture => picture.Url + "/" + picture.Name).FirstOrDefault())))
                    .TagWith("Pastil.Agency.Showcase.Branches")
                    .ToListAsync(cancellationToken);
                candidates.AddRange(branches);
            }

            var seen = new HashSet<(long? User, long? Provider)>();
            var showcase = new List<AgencyShowcaseVDto>();
            foreach (var candidate in candidates.OrderBy(row => row.JoinedAt == null)
                .ThenBy(row => row.JoinedAt).ThenBy(row => row.Branch.Kind).ThenBy(row => row.Branch.Id))
            {
                if (seen.Add((candidate.UserId, candidate.ProviderId)))
                    showcase.Add(candidate.Branch);
            }
            if (showcase.Count == 0)
                return showcase;

            var services = await LoadShowcaseServicesAsync(showcase, cancellationToken);
            var initialRatings = await LoadInitialRatingsAsync(cancellationToken);
            return showcase.Select(branch =>
            {
                var key = (branch.Kind, branch.Id);
                return branch with
                {
                    Services = services.GetValueOrDefault(key) ?? Array.Empty<string>(),
                    InitialRating = branch.RateAvg <= 0 && initialRatings.TryGetValue(key, out var rating) ? rating : null,
                };
            }).ToList();
        }

        private async Task<Dictionary<(int, long), decimal>> LoadInitialRatingsAsync(CancellationToken cancellationToken)
        {
            var value = await _context.AdminSettings.AsNoTracking()
                .Where(row => row.Label == InitialRatingsSetting)
                .Select(row => row.Value)
                .FirstOrDefaultAsync(cancellationToken);
            var initialRatings = new Dictionary<(int, long), decimal>();
            if (string.IsNullOrWhiteSpace(value))
                return initialRatings;

            try
            {
                foreach (var rating in JsonSerializer.Deserialize<ShowcaseRating[]>(value, ShowcaseJsonOptions) ?? Array.Empty<ShowcaseRating>())
                    if (rating.Rating is 4.6m or 4.7m)
                        initialRatings.TryAdd((rating.Kind, rating.Id), rating.Rating);
            }
            catch (JsonException exception)
            {
                _logger.LogWarning(exception, "Provider showcase initial ratings could not be read");
            }
            return initialRatings;
        }

        private async Task<Dictionary<(int, long), string[]>> LoadShowcaseServicesAsync(
            IReadOnlyList<AgencyShowcaseVDto> showcase, CancellationToken cancellationToken)
        {
            var services = new Dictionary<(int, long), string[]>();
            long[] Ids(AgencyKindEnum kind) => showcase.Where(branch => branch.Kind == (int)kind).Select(branch => branch.Id).ToArray();

            async Task Load(AgencyKindEnum kind, Func<long[], IQueryable<ShowcaseService>> select)
            {
                var ids = Ids(kind);
                if (ids.Length == 0)
                    return;

                var names = await select(ids).ToListAsync(cancellationToken);
                foreach (var group in names.GroupBy(service => service.VenueId))
                {
                    services[((int)kind, group.Key)] = group.Select(service => service.Name?.Trim())
                        .Where(name => !string.IsNullOrEmpty(name))
                        .Distinct()
                        .Take(3)
                        .ToArray();
                }
            }

            await Load(AgencyKindEnum.Clinic, ids => _context.ClinicServices
                .Where(service => ids.Contains(service.ClinicId) && service.Active && service.Approved
                    && !service.Deleted && service.Packages.Any(package => package.Active && !package.Deleted))
                .OrderByDescending(service => service.Assistance.ShowToSite).ThenBy(service => service.Id)
                .Select(service => new ShowcaseService(service.ClinicId, service.Assistance.Name)));
            await Load(AgencyKindEnum.Groomer, ids => _context.GroomerServices
                .Where(service => ids.Contains(service.GroomerId) && service.Active && service.Approved
                    && !service.Deleted && service.Packages.Any(package => package.Active && !package.Deleted))
                .OrderByDescending(service => service.Assistance.ShowToSite).ThenBy(service => service.Id)
                .Select(service => new ShowcaseService(service.GroomerId, service.Assistance.Name)));
            await Load(AgencyKindEnum.Coach, ids => _context.CoachServices
                .Where(service => ids.Contains(service.CoachId) && service.Active && service.Approved
                    && !service.Deleted && service.Packages.Any(package => package.Active && !package.Deleted))
                .OrderByDescending(service => service.Assistance.ShowToSite).ThenBy(service => service.Id)
                .Select(service => new ShowcaseService(service.CoachId, service.Assistance.Name)));
            await Load(AgencyKindEnum.School, ids => _context.SchoolCourses
                .Where(course => ids.Contains(course.SchoolId) && course.Active && !course.Deleted)
                .OrderByDescending(course => course.Id)
                .Select(course => new ShowcaseService(course.SchoolId, course.Name)));

            var pansionIds = Ids(AgencyKindEnum.Pansion);
            if (pansionIds.Length > 0)
            {
                var pansions = await _context.Pansions.Where(branch => pansionIds.Contains(branch.Id))
                    .Select(branch => new { branch.Id, branch.IsDaycare, branch.OffersNormalBoarding, branch.IsInfectious, branch.IsNonInfectiousCare })
                    .ToListAsync(cancellationToken);
                foreach (var branch in pansions)
                {
                    var names = new List<string>();
                    if (branch.IsDaycare)
                        names.Add("مهد پت");
                    else
                    {
                        if (branch.OffersNormalBoarding) names.Add("پانسیون عادی");
                        if (branch.IsInfectious) names.Add("پانسیون عفونی");
                        if (branch.IsNonInfectiousCare) names.Add("پانسیون درمانی");
                    }
                    services[((int)AgencyKindEnum.Pansion, branch.Id)] = names.ToArray();
                }
            }
            return services;
        }

        private record ShowcaseCandidate(long? UserId, long? ProviderId, DateTime? JoinedAt, AgencyShowcaseVDto Branch);
        private record ShowcaseService(long VenueId, string Name);
        private record ShowcaseRating(int Kind, long Id, decimal Rating);
    }
}
