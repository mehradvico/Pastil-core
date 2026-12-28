using Application.Common.Interface;
using Application.Services.ReservationReviewSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.EndUser.Controllers;

[Area("EndUser"), Route("api/[area]/[controller]"), ApiController, Authorize]
public sealed class BookingReviewController(IDataBaseContext db, ICurrentUserHelper currentUser) : ControllerBase
{
    [HttpGet("{kind}/{id:long}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Get(string kind, long id)
    {
        var row = await new CustomerBookingReviews(db).ForCustomerAsync(kind, id, currentUser.CurrentUser.UserId);
        return Ok(new { eligible = row?.Eligible == true, submitted = row?.Submitted == true,
            venueId = row?.VenueId, venue = row?.Venue });
    }
}
