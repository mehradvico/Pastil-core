using Application.Services.ReserveCompleteSrv;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers
{
    [Area("Admin"), Route("api/[area]/[controller]"), ApiController, Authorize]
    public class StaySchoolReserveController : ControllerBase
    {
        private readonly StaySchoolReserveCompletion _service;
        public StaySchoolReserveController(StaySchoolReserveCompletion service) => _service = service;
        [HttpGet("{kind}/{id:long}")]
        public async Task<IActionResult> Get(string kind, long id) => Ok(await _service.GetAsync(kind, id, null));
        [HttpPut("{kind}/{id:long}/packages")]
        public async Task<IActionResult> Packages(string kind, long id, ReserveCompletionPackageChanges changes) =>
            Ok(await _service.ChangeExtrasAsync(kind, id, changes, null));
        [HttpGet("catalog/{kind}/{venueId:long}")]
        public async Task<IActionResult> Catalog(string kind, long venueId) => Ok(await _service.CatalogAsync(kind, venueId, null));
        [HttpPost("catalog/{kind}/{venueId:long}")]
        public async Task<IActionResult> AddCatalog(string kind, long venueId, ExtraPackageInput dto) =>
            Ok(await _service.SaveCatalogAsync(kind, venueId, null, null, dto));
        [HttpPut("catalog/{kind}/{venueId:long}/{packageId:long}")]
        public async Task<IActionResult> EditCatalog(string kind, long venueId, long packageId, ExtraPackageInput dto) =>
            Ok(await _service.SaveCatalogAsync(kind, venueId, null, packageId, dto));
    }
}
