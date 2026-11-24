using Application.Services.FinanceSrvs.FinanceReportSrv;
using Entities.Entities;
using Entities.Entities.ClinicField;
using Entities.Entities.CoachField;
using Entities.Entities.GroomerField;
using Entities.Entities.PansionField;
using Entities.Entities.PastilAIField;
using Entities.Entities.SchoolField;
using System;
using System.Linq;
using Xunit;

namespace Application.Tests;

public class CompletedRevenueQueriesTests
{
    [Fact]
    public void Store_counts_only_paid_delivered_orders_including_legacy_receipts()
    {
        ProductOrder Order(bool paid = true, bool? received = true, long status = 18, long state = 19, bool deleted = false)
            => new() { IsPaid = paid, UserReceived = received, ProductOrderStatusId = status,
                ProductOrderStateId = state, Deleted = deleted, PaymentPrice = 100, SiteShare = 7 };
        var facts = CompletedRevenueQueries.Orders(new[] { Order(), Order(paid: false), Order(received: null),
            Order(received: false), Order(status: 17), Order(state: 21), Order(deleted: true) }.AsQueryable()).ToList();
        Assert.Equal(2, facts.Count); // Delivered legacy orders may predate UserReceived.
        Assert.Equal(100, facts[0].GrossAmount);
        Assert.Equal(7, facts[0].SiteShare);
    }

    [Fact]
    public void Clinic_uses_final_bill_including_venue_collection_and_saved_commission()
    {
        var rows = new[] {
            new ClinicReserve { IsReserved = true, Status = 2, Price = 900, PaymentPrice = 100, FinalAmount = 1500, SiteShare = 120 },
            new ClinicReserve { IsReserved = true, Status = 1, PaymentPrice = 100, SiteShare = 8 },
            new ClinicReserve { IsReserved = false, Status = 2 },
            new ClinicReserve { IsReserved = true, Status = 2, IsCancel = true }
        };
        var fact = Assert.Single(CompletedRevenueQueries.Clinics(rows.AsQueryable()));
        Assert.Equal(1500, fact.GrossAmount);
        Assert.Equal(120, fact.SiteShare);
    }

    [Fact]
    public void Completion_date_controls_period_and_legacy_timestamp_falls_back_to_creation()
    {
        var start = new DateTime(2026, 11, 22);
        var rows = new[] {
            new CompletedRevenueFact { CompletedAt = start.AddTicks(-1) },
            new CompletedRevenueFact { CompletedAt = start },
            new CompletedRevenueFact { CompletedAt = start.AddDays(1).AddTicks(-1) },
            new CompletedRevenueFact { CompletedAt = start.AddDays(1) }
        };
        Assert.Equal(2, CompletedRevenueQueries.InPeriod(rows.AsQueryable(), start, start.AddDays(1)).Count());
        var created = start.AddDays(-5);
        var legacy = new ClinicReserve { IsReserved = true, Status = 2, CreateDate = created, Price = 400 };
        var fact = Assert.Single(CompletedRevenueQueries.Clinics(new[] { legacy }.AsQueryable()));
        Assert.Equal(created, fact.CompletedAt);
        Assert.Equal(400, fact.GrossAmount);
    }

    [Fact]
    public void Ai_requires_successful_paid_activation_and_excludes_club_gifts()
    {
        PastilAiSubscription Subscription(PastilAiSubscriptionStatus status = PastilAiSubscriptionStatus.Active,
            bool success = true, long? gift = null) => new() {
                Id = 11, UserId = 9, PaymentId = 3, ClubRewardRedemptionId = gift, Status = status,
                StartDateUtc = new DateTime(2026, 11, 21, 21, 0, 0), PriceSnapshot = 80, RebatePrice = 20,
                Payment = new Entities.Entities.Payment { Id = 3, UserId = 9, IsSuccess = success, CallBackTypeLabel = "PastilAI", CallBackId = "11" }
            };
        var rows = new[] { Subscription(), Subscription(PastilAiSubscriptionStatus.Expired),
            Subscription(PastilAiSubscriptionStatus.PendingPayment), Subscription(PastilAiSubscriptionStatus.Cancelled),
            Subscription(success: false), Subscription(gift: 5) };
        var facts = CompletedRevenueQueries.Ai(rows.AsQueryable()).ToList();
        Assert.Equal(2, facts.Count);
        Assert.All(facts, f => { Assert.Equal(80, f.GrossAmount); Assert.Equal(80, f.SiteShare);
            Assert.Equal(new DateTime(2026, 11, 22, 0, 30, 0), f.CompletedAt); });
    }

    [Fact]
    public void Trip_must_be_paid_and_completed()
    {
        var rows = new[] { new Trip { IsPaid = true, TripStatusId = 78, PaymentPrice = 100, SiteShare = 10 },
            new Trip { IsPaid = true, TripStatusId = 76 }, new Trip { IsPaid = false, TripStatusId = 78 } };
        Assert.Equal(10, Assert.Single(CompletedRevenueQueries.Trips(rows.AsQueryable())).SiteShare);
    }

    [Fact]
    public void Other_four_venue_kinds_use_their_own_completion_status_and_final_bill()
    {
        var coaches = new[] {
            new CoachReserve { IsReserved = true, Status = 2, FinalAmount = 1000, PaymentPrice = 50, SiteShare = 80 },
            new CoachReserve { IsReserved = true, Status = 1 }, new CoachReserve { IsReserved = true, Status = 2, IsCancel = true } };
        var groomers = new[] {
            new GroomerReserve { IsReserved = true, Status = 2, FinalAmount = 1000, PaymentPrice = 50, SiteShare = 80 },
            new GroomerReserve { IsReserved = false, Status = 2 }, new GroomerReserve { IsReserved = true, Status = 1 } };
        var pansions = new[] {
            new PansionReserve { IsReserved = true, StatusId = 48, FinalAmount = 1000, PaymentPrice = 50, SiteShare = 80 },
            new PansionReserve { IsReserved = true, StatusId = 47 }, new PansionReserve { IsReserved = true, StatusId = 48, IsCancel = true } };
        var schools = new[] {
            new SchoolReserve { IsReserved = true, StatusId = 3, FinalAmount = 1000, PaymentPrice = 50, SiteShare = 80 },
            new SchoolReserve { IsReserved = true, StatusId = 5 }, new SchoolReserve { IsReserved = false, StatusId = 3 } };
        var facts = new[] { Assert.Single(CompletedRevenueQueries.Coaches(coaches.AsQueryable())),
            Assert.Single(CompletedRevenueQueries.Groomers(groomers.AsQueryable())),
            Assert.Single(CompletedRevenueQueries.Pansions(pansions.AsQueryable())),
            Assert.Single(CompletedRevenueQueries.Schools(schools.AsQueryable())) };
        Assert.All(facts, f => { Assert.Equal(1000, f.GrossAmount); Assert.Equal(80, f.SiteShare); });
    }

    [Fact]
    public void Ai_wallet_only_activation_is_a_paid_purchase_even_with_zero_gateway_amount()
    {
        var subscription = new PastilAiSubscription { Id = 4, UserId = 7, PaymentId = 8,
            Status = PastilAiSubscriptionStatus.Active, StartDateUtc = DateTime.UtcNow,
            PriceSnapshot = 150, WalletPrice = 150, FromWallet = true,
            Payment = new Entities.Entities.Payment { Id = 8, UserId = 7, Amount = 0, IsSuccess = true,
                CallBackTypeLabel = "PastilAI", CallBackId = "4" } };
        Assert.Equal(150, Assert.Single(CompletedRevenueQueries.Ai(new[] { subscription }.AsQueryable())).GrossAmount);
        subscription.Payment.IsSuccess = null;
        Assert.Empty(CompletedRevenueQueries.Ai(new[] { subscription }.AsQueryable()));
    }
}
