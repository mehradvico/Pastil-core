using Application.Common.Dto.Result;
using Application.Services.PastilClubSrvs.PointEventSrv;
using Application.Services.PastilClubSrvs.PointEventSrv.Dto;
using Application.Services.PastilClubSrvs.PointEventSrv.Iface;
using Application.Services.PastilClubSrvs.PointSrv.Dto;
using Entities.Entities.PastilClubField;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Application.Tests.PastilClub;

public class RegistrationReferralPointTests
{
    [Theory]
    [InlineData(20, 10, false)]
    [InlineData(20, 10, true)]
    [InlineData(0, 10, false)]
    [InlineData(20, 0, false)]
    [InlineData(20, 20, false)]
    public async Task Signup_DoesNotAwardEitherParty(long newUserId, long referrerUserId, bool business)
    {
        var events = new CapturingPointEventService();
        var service = new ClubPointIntegrationService(events, NullLogger<ClubPointIntegrationService>.Instance, null!);
        await service.RegistrationReferralCompletedAsync(newUserId, referrerUserId, business);
        Assert.Empty(events.Events);
    }

    private sealed class CapturingPointEventService : IClubPointEventService
    {
        public List<ClubPointEventDto> Events { get; } = [];

        public Task<BaseResultDto<ClubPointTransactionVDto>> AwardAsync(
            ClubPointEventDto dto,
            CancellationToken cancellationToken = default)
        {
            Events.Add(dto);
            return Task.FromResult(new BaseResultDto<ClubPointTransactionVDto>(true, null));
        }

        public Task<BaseResultDto<ClubPointTransactionVDto>> ReverseAsync(
            ClubPointEventDto dto,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new BaseResultDto<ClubPointTransactionVDto>(true, null));
    }
}
