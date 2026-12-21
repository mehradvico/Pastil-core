using System;

namespace Application.Services.TripSrv.TripSrv.Dto
{
    public sealed record TripProgressEventVDto(string Kind, bool IsReturnLeg, DateTimeOffset OccurredAt);
}
