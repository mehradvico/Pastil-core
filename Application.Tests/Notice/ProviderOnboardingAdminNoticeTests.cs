using Application.Services.Setting.NoticeSrv;
using Entities.Entities;
using Entities.Entities.ProviderField;
using Xunit;

namespace Application.Tests.Notice;

public class ProviderOnboardingAdminNoticeTests
{
    // A missing status/kind/latest-event check would turn draft or superseded history into alerts.
    [Fact]
    public void Retry_candidates_include_only_latest_pending_submissions_of_supported_kinds()
    {
        var older = Submission(10, 1);
        var edited = Submission(11, 1, eventStatus: "NeedsEdit");
        var resubmitted = Submission(12, 1);
        var rows = new[] { older, edited, resubmitted, Submission(20, 2, kind: "Agency"),
            Submission(30, 3, applicationStatus: "Approved"), Submission(40, 4, applicationStatus: "Rejected"),
            Submission(50, 5, eventStatus: "Draft"), Submission(60, 6, kind: "Other"),
            Submission(70, 7, applicationStatus: "NeedsEdit") };

        var pending = ProviderOnboardingAdminNotice.PendingSubmissions(rows.AsQueryable(), Array.Empty<Entities.Entities.Notice>().AsQueryable());

        Assert.Equal(new long[] { 12, 20 }, pending.OrderBy(x => x.Id).Select(x => x.Id).ToArray());
    }

    // Dedupe must be per submission, not per application; a later resubmission needs another alert.
    [Fact]
    public void Existing_notice_acknowledges_only_its_exact_submission_event()
    {
        var rows = new[] { Submission(12, 1), Submission(20, 2) }.AsQueryable();
        var notices = new[] { new Entities.Entities.Notice { DeduplicationKey = "ProviderOnboarding.Submitted:1:10" },
            new Entities.Entities.Notice { DeduplicationKey = "ProviderOnboarding.Submitted:2:20" } }.AsQueryable();

        var pending = ProviderOnboardingAdminNotice.PendingSubmissions(rows, notices);

        Assert.Equal(12, Assert.Single(pending).Id);
    }

    [Theory]
    [InlineData("Provider", "/admin/provider/onboarding?kind=Provider&applicationId=41")]
    [InlineData("Agency", "/admin/provider/onboarding?kind=Agency&applicationId=41")]
    public void Submission_payload_navigates_to_the_exact_application_without_private_fields(string kind, string expectedUrl)
    {
        var submission = Submission(90, 41, kind: kind);
        var application = submission.Application;
        application.FirstName = "سارا";
        application.LastName = "احمدی";
        application.BusinessName = "مرکز سلامت";
        application.RoleLabel = "Clinic";
        application.NationalCode = "private-national-code";
        application.BirthDate = "private-birth-date";
        application.CardNumber = "private-card-number";
        application.Iban = "private-iban";
        application.DetailsJson = "private-documents-and-finances";

        var notice = ProviderOnboardingAdminNotice.BuildSubmissionNotice(submission);
        var type = ProviderOnboardingAdminNotice.CreateNoticeType(kind);
        var renderedUrl = type.NavigationTemplate.Replace("{referenceId}", "41");

        Assert.NotNull(notice);
        Assert.Equal(expectedUrl, NoticeNavigationResolver.Resolve(renderedUrl, notice.Label,
            notice.ReferenceType, notice.ReferenceId, notice.Metadata));
        Assert.Equal("ProviderOnboarding.Submitted:41:90", notice.DeduplicationKey);
        Assert.Equal("ProviderOnboarding", notice.ReferenceType);
        Assert.Equal(41, notice.ReferenceId);
        Assert.Equal(NoticeImportance.Important, type.Importance);
        Assert.True(type.IsActive);
        Assert.Equal(new[] { "applicantName", "businessName", "kind", "role" }, notice.Metadata.Keys.OrderBy(x => x).ToArray());
        Assert.Equal("سارا احمدی", notice.Metadata["applicantName"]);
        Assert.Equal("مرکز سلامت", notice.Metadata["businessName"]);
        Assert.Equal("Clinic", notice.Metadata["role"]);
        Assert.DoesNotContain("private-", System.Text.Json.JsonSerializer.Serialize(notice));
    }

    [Theory]
    [InlineData("Approved", "PendingReview", "Provider")]
    [InlineData("Rejected", "PendingReview", "Provider")]
    [InlineData("Draft", "Draft", "Provider")]
    [InlineData("NeedsEdit", "NeedsEdit", "Agency")]
    [InlineData("PendingReview", "PendingReview", "Other")]
    public void Non_submission_history_cannot_produce_a_payload(string applicationStatus, string eventStatus, string kind)
        => Assert.Null(ProviderOnboardingAdminNotice.BuildSubmissionNotice(
            Submission(1, 1, kind, applicationStatus, eventStatus)));

    private static ProviderOnboardingEvent Submission(long id, long applicationId, string kind = "Provider",
        string applicationStatus = "PendingReview", string eventStatus = "PendingReview") => new()
    {
        Id = id, ApplicationId = applicationId, ActorUserId = 9, Status = eventStatus,
        Application = new ProviderOnboardingApplication { Id = applicationId, UserId = 9,
            Kind = kind, Status = applicationStatus }
    };
}
