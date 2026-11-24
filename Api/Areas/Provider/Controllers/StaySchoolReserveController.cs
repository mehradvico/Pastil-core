using Application.Common.Interface;
using Application.Services.ReserveCompleteSrv;
using Application.Services.PansionSrvs.PansionReserveSrv.Dto;
using Application.Services.PansionSrvs.PansionReserveSrv.Iface;
using Application.Services.SchoolSrvs.SchoolReserveSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Provider.Controllers
{
    [Area("Provider"), Route("api/[area]/[controller]"), ApiController, Authorize]
    public class StaySchoolReserveController : ControllerBase
    {
        private readonly StaySchoolReserveCompletion _service;
        private readonly ICurrentUserHelper _user;
        private readonly IPansionReserveService _pansion;
        private readonly ISchoolReserveService _school;
        private readonly Application.Services.SchoolSrvs.SchoolTeachingSrv.ISchoolTeachingService _teaching;
        public StaySchoolReserveController(StaySchoolReserveCompletion service, ICurrentUserHelper user,
            IPansionReserveService pansion, ISchoolReserveService school,
            Application.Services.SchoolSrvs.SchoolTeachingSrv.ISchoolTeachingService teaching)
        { _service = service; _user = user; _pansion = pansion; _school = school; _teaching = teaching; }
        private long Actor => _user.CurrentUser.UserId;

        [HttpGet("{kind}/{id:long}")]
        public async Task<IActionResult> Get(string kind, long id) => Ok(await _service.GetAsync(kind, id, Actor));

        [HttpPut("{kind}/{id:long}/complete")]
        public async Task<IActionResult> Complete(string kind, long id, ReserveCompleteDto dto)
        {
            if (kind == "pansion") return Ok(await _pansion.UpdatePansionReserveStatusDto(new PansionReserveStatusDto
            { Id = id, StatusId = 48, Completion = dto }, Actor));
            if (kind != "school") return BadRequest();
            var scope = await _service.ScopeAsync(kind, id);
            if (!await _service.OwnsVenueAsync(kind, scope.VenueId, Actor, true)) return Forbid();
            var result = await _school.CompleteByProviderAsync(id, scope.VenueId, dto, Actor);
            if (result.IsSuccess) await _teaching.IssueCertificateIfEnabledAsync(id, Actor);
            return Ok(result);
        }

        [HttpPut("{kind}/{id:long}/reschedule")]
        public async Task<IActionResult> Reschedule(string kind, long id, StaySchoolRescheduleDto dto) =>
            Ok(await _service.RescheduleAsync(kind, id, Actor, dto));

        [HttpGet("catalog/{kind}/{venueId:long}")]
        public async Task<IActionResult> Catalog(string kind, long venueId) => Ok(await _service.CatalogAsync(kind, venueId, Actor));

        [HttpPost("catalog/{kind}/{venueId:long}")]
        public async Task<IActionResult> AddCatalog(string kind, long venueId, ExtraPackageInput dto) =>
            Ok(await _service.SaveCatalogAsync(kind, venueId, Actor, null, dto));

        [HttpPut("catalog/{kind}/{venueId:long}/{packageId:long}")]
        public async Task<IActionResult> EditCatalog(string kind, long venueId, long packageId, ExtraPackageInput dto) =>
            Ok(await _service.SaveCatalogAsync(kind, venueId, Actor, packageId, dto));
    }
}
