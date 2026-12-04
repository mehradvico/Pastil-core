namespace Application.Services.ReservationTransferSrv;

public interface IVenueCallActivity
{
    bool HasParticipants(string kind, long reserveId);
}
