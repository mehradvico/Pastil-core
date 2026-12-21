using Application.Services.AgencySrvs.AgencySrv;
using Application.Services.AgencySrvs.AgencySrv.Dto;
using Application.Services.ConsultationSrvs.ConsultationOwnerSrv;
using Application.Services.FinanceSrvs.SettlementSrv;
using Application.Services.ProviderSrvs.ProviderFinanceSrv;
using Entities.Entities;
using Entities.Entities.ClinicField;
using Entities.Entities.CoachField;
using Entities.Entities.ProviderField;
using Entities.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Persistence.Context;
using Xunit;

namespace Application.Tests;

/// <summary>
/// بدون دیتابیس: ToQueryString مدل EF را می‌سازد و کوئری را به SQL ترجمه می‌کند؛ اگر عبارتی قابل ترجمه نباشد
/// (مثلاً Distinct/GroupBy اشتباه) همین‌جا InvalidOperationException می‌دهد، نه در محیط واقعی.
/// </summary>
public class ProviderFinanceQueryTranslationTests
{
    private static DataBaseContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<DataBaseContext>()
            .UseSqlServer("Server=(local);Database=TranslationOnly;Integrated Security=true;TrustServerCertificate=true", sql => sql.UseNetTopologySuite())
            .Options;
        return new DataBaseContext(options);
    }

    private static readonly long[] Ids = { 1, 2, 3 };
    private static readonly string[] OrderIds = { "a", "b" };

    [Fact]
    public void ProviderGroupQueries_TranslateToSql()
    {
        using var context = CreateContext();
        Assert.Contains("GROUP BY", ProviderFinanceQueries.ProviderPansionReserveGroups(context, Ids).ToQueryString());
        Assert.Contains("GROUP BY", ProviderFinanceQueries.ProviderConsultationGroups(context, Ids).ToQueryString());
        Assert.Contains("GROUP BY", ProviderFinanceQueries.ProviderSchoolReserveGroups(context, Ids).ToQueryString());
    }

    [Fact]
    public void VenueConsultationQueries_TranslateToSql()
    {
        using var context = CreateContext();
        Assert.Contains("GROUP BY", ProviderFinanceQueries.ClinicConsultationGroups(context, Ids).ToQueryString());
        Assert.Contains("GROUP BY", ProviderFinanceQueries.CoachConsultationGroups(context, Ids).ToQueryString());
        Assert.NotEmpty(SettlementSources.ClinicConsultationPurchases(context, Ids).Where(p => !p.Permitted).ToQueryString());
        Assert.NotEmpty(SettlementSources.CoachConsultationPurchases(context, Ids).Where(p => !p.Permitted).ToQueryString());
    }

    [Fact]
    public void ConsultationAttribution_UsesRecordedVenueAndKeepsUnassignedProviderPurchases()
    {
        var clinic = new Clinic { Id = 11, Name = "Clinic" };
        var coach = new Coach { Id = 21, Name = "Coach" };
        var clinicProvider = new Provider
        {
            Id = 2, User = new User(), Clinics = new[] { clinic },
            Coaches = Array.Empty<Coach>(), RoleAssignments = Array.Empty<ProviderRoleAssignment>(),
        };
        var mixedProvider = new Provider
        {
            Id = 3, User = new User(), Clinics = new[] { clinic },
            Coaches = new[] { coach }, RoleAssignments = Array.Empty<ProviderRoleAssignment>(),
        };
        var purchases = new[]
        {
            new ConsultationPurchase { CoachId = coach.Id, Coach = coach },
            new ConsultationPurchase { ClinicId = clinic.Id, Clinic = clinic },
            new ConsultationPurchase { ProviderId = clinicProvider.Id, Provider = clinicProvider },
            new ConsultationPurchase { ProviderId = mixedProvider.Id, Provider = mixedProvider },
        };

        var rows = ConsultationReservationQuery.Classify(purchases.AsQueryable()).ToArray();

        Assert.Equal(new[] { SettlementKindEnum.Coach, SettlementKindEnum.Clinic, SettlementKindEnum.Clinic, SettlementKindEnum.Consultation },
            rows.Select(row => row.Kind).ToArray());
        Assert.Equal(new long?[] { coach.Id, clinic.Id, null, null }, rows.Select(row => row.VenueId).ToArray());
        Assert.Equal((long?)mixedProvider.Id, rows[3].Purchase.ProviderId);
    }

    [Fact]
    public void StoreAndSettlementQueries_TranslateToSql()
    {
        using var context = CreateContext();
        Assert.Contains("DISTINCT", ProviderFinanceQueries.StoreOrderRows(context, Ids).ToQueryString());
        Assert.Contains("GROUP BY", ProviderFinanceQueries.OrderSpans(context, OrderIds).ToQueryString());
        Assert.Contains("GROUP BY", ProviderFinanceQueries.SettlementStats(context, Ids).ToQueryString());
    }

    [Fact]
    public void SettlementSources_TranslateToSql()
    {
        using var context = CreateContext();
        Assert.NotEmpty(SettlementSources.ProviderPansionReserves(context, Ids).Where(r => !r.Permitted).ToQueryString());
        Assert.NotEmpty(SettlementSources.ProviderConsultationPurchases(context, Ids).Where(p => !p.Permitted).ToQueryString());
        Assert.NotEmpty(SettlementSources.ProviderSchoolReserves(context, Ids).Where(r => !r.Permitted).ToQueryString());
        Assert.NotEmpty(SettlementSources.StoreOrders(context, Ids).Where(o => !o.Permitted).ToQueryString());
    }

    [Fact]
    public void AgencyQueries_TranslateToSql()
    {
        using var context = CreateContext();
        var input = new AgencyInputDto { Q = "x", Available = true, Approved = true, ProviderRoleId = 1, ProviderId = 2 };
        Assert.Contains("UNION ALL", AgencyQueries.Combined(context, input).ToQueryString());
        Assert.NotEmpty(AgencyQueries.Stores(context, input).ToQueryString());
        // فیلتر مخصوص نمایندگی، فروشگاه‌ها را حذف می‌کند
        foreach (var sort in new[] { Application.Common.Enumerable.SortEnum.New, Application.Common.Enumerable.SortEnum.Old, Application.Common.Enumerable.SortEnum.MorePriority })
            Assert.Contains("OFFSET", AgencyQueries.Order(AgencyQueries.Combined(context, input), sort, DateTime.Now).Skip(20).Take(20).ToQueryString());
        Assert.NotEmpty(AgencyQueries.Groomers(context, input).ToQueryString());
        // فیلتر مخصوص نمایندگی، آرایشگاه را حذف نمی‌کند ولی فروشگاه/پانسیون/مدرسه را حذف می‌کند
        Assert.NotEmpty(AgencyQueries.Pansions(context, input).ToQueryString());
        Assert.NotEmpty(AgencyQueries.Schools(context, input).ToQueryString());
        Assert.Contains("UNION ALL", AgencyQueries.Combined(context, new AgencyInputDto()).ToQueryString());
        foreach (var kind in new[] { AgencyKindEnum.Clinic, AgencyKindEnum.Coach, AgencyKindEnum.Store, AgencyKindEnum.Pansion, AgencyKindEnum.School, AgencyKindEnum.Groomer })
            Assert.NotEmpty(AgencyQueries.Combined(context, new AgencyInputDto { Kind = kind }).ToQueryString());
    }
}
