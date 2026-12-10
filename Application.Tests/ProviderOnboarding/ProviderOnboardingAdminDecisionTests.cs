using Application.Services.ProviderSrvs.ProviderOnboardingSrv;
using Application.Services.ProviderSrvs.ProviderOnboardingSrv.Dto;
using Application.Tests.Coach;
using Entities.Entities.ProviderField;
using Entities.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Application.Tests.ProviderOnboarding;

public class ProviderOnboardingAdminDecisionTests(CoachLocalDbFixture fixture) : IClassFixture<CoachLocalDbFixture>
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Approve_ReturnsConflictAndPreservesPendingRequestWhenApplicantIsUnavailable(bool deletedAccountExists)
    {
        if (!fixture.Available) return;
        await using var db = fixture.NewContext();
        var applicantId = long.MaxValue;
        if (deletedAccountExists)
        {
            var applicant = new User { Deleted = true };
            db.Users.Add(applicant);
            await db.SaveChangesAsync();
            applicantId = applicant.Id;
        }

        var request = new ProviderOnboardingApplication { UserId = applicantId, Status = "PendingReview" };
        db.ProviderOnboardingApplications.Add(request);
        await db.SaveChangesAsync();

        await using var reviewDb = fixture.NewContext();
        var service = new ProviderOnboardingAdminService(reviewDb, null!, NullLoggerFactory.Instance);
        var result = await service.DecideAsync(1, request.Id, new OnboardingDecision { Status = "Approved", Note = "" });

        Assert.Equal(ProviderOnboardingStatus.Conflict, result.Status);
        Assert.NotNull(result.Value);
        var stored = await db.ProviderOnboardingApplications.AsNoTracking().SingleAsync(x => x.Id == request.Id);
        Assert.Equal("PendingReview", stored.Status);
        Assert.Null(stored.ProviderId);
        Assert.False(await db.Providers.AnyAsync(x => x.UserId == applicantId));
        Assert.False(await db.ProviderOnboardingEvents.AnyAsync(x => x.ApplicationId == request.Id));
    }
}
