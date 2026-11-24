using Application.Services.SchoolSrvs.SchoolCourseSrv;
using Application.Services.SchoolSrvs.SchoolCourseSrv.Dto;
using Application.Services.SchoolSrvs.SchoolOwnershipSrv;
using Application.Services.SchoolSrvs.SchoolSrv;
using Application.Services.SchoolSrvs.SchoolSrv.Dto;
using Entities.Entities;
using Entities.Entities.SchoolField;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Application.Tests.Coach;

/// <summary>مالکیت مدرسه از ارائه‌دهنده و نقش فعال مدرسه در دیتابیس خوانده می‌شود.</summary>
public class SchoolOwnershipTests : IClassFixture<CoachLocalDbFixture>
{
    private readonly CoachLocalDbFixture _fixture;

    public SchoolOwnershipTests(CoachLocalDbFixture fixture) => _fixture = fixture;

    private SchoolOwnershipService NewOwnership() => new(_fixture.NewContext());





    private async Task GrantSchoolRoleAsync(long providerId)
    {
        using var context = _fixture.NewContext();
        var role = await context.ProviderRoles.FirstOrDefaultAsync(r => r.Label == Entities.Entities.ProviderField.ProviderRoleLabels.School);
        if (role == null)
        {
            role = new Entities.Entities.ProviderField.ProviderRole { Name = "School", Label = Entities.Entities.ProviderField.ProviderRoleLabels.School, Active = true };
            context.ProviderRoles.Add(role);
            await context.SaveChangesAsync();
        }
        context.ProviderRoleAssignments.Add(new Entities.Entities.ProviderField.ProviderRoleAssignment { ProviderId = providerId, ProviderRoleId = role.Id, Approved = true });
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task ProviderWithSchoolRole_OwnsSchools_WithProviderOwnership()
    {
        if (!_fixture.Available) return;
        var seed = _fixture.Seed();
        var ownership = NewOwnership();

        // بدون نقش و بدون نمایندگی: پیام روشن (نه ۴۰۳ خالی)
        Assert.Equal(Resource.Notification.SchoolNeedsProviderRole, (await ownership.ResolveOwnerForNewSchoolAsync(seed.OwnerUserId)).Error);

        await GrantSchoolRoleAsync(seed.ProviderId);
        var owner = await ownership.ResolveOwnerForNewSchoolAsync(seed.OwnerUserId);
        Assert.True(owner.Ok);
        Assert.Equal(seed.ProviderId, owner.ProviderId);

        long schoolId, courseId;
        using (var context = _fixture.NewContext())
        {
            var school = new School { Name = "Provider school", ProviderId = seed.ProviderId, Active = true, StateId = seed.StateId, CityId = seed.CityId, AddressValue = "a" };
            context.Schools.Add(school);
            await context.SaveChangesAsync();
            var course = new SchoolCourse { Name = "Course", SchoolId = school.Id, CourseTypeId = 1, Price = 1000, Active = true };
            context.SchoolCourses.Add(course);
            await context.SaveChangesAsync();
            (schoolId, courseId) = (school.Id, course.Id);
        }

        Assert.Equal(schoolId, await ownership.SchoolOfSchoolAsync(schoolId, seed.OwnerUserId));
        Assert.Equal(schoolId, await ownership.SchoolOfCourseAsync(courseId, seed.OwnerUserId));
        Assert.Null(await ownership.SchoolOfSchoolAsync(schoolId, seed.OtherUserId, approvedOnly: false));

        var schools = new SchoolService(_fixture.NewContext(), _fixture.Mapper, FakeProxy<Application.Services.CommonSrv.PushNotificationSrv.Iface.IPushNotificationService>.Create().Instance, Microsoft.Extensions.Logging.Abstractions.NullLogger<SchoolService>.Instance);
        Assert.Contains(schoolId, schools.Search(new SchoolInputDto { OwnerUserId = seed.OwnerUserId, PageIndex = 1, PageSize = 50 }).List.Select(s => s.Id));

        // ارائه‌دهنده‌ی غیرفعال: نوشتن بسته، خواندن مال خودش آزاد
        using (var ctx = _fixture.NewContext())
            await ctx.Providers.Where(p => p.Id == seed.ProviderId).ExecuteUpdateAsync(s => s.SetProperty(p => p.Active, false));
        Assert.Null(await ownership.SchoolOfSchoolAsync(schoolId, seed.OwnerUserId));
        Assert.Equal(schoolId, await ownership.SchoolOfSchoolAsync(schoolId, seed.OwnerUserId, approvedOnly: false));
    }


}
