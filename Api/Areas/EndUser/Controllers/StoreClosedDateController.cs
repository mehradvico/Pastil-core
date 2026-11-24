using Application.Common.Dto.Result;
using Application.Services.Order.ShippingSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Api.Areas.EndUser.Controllers
{
    [Area("EndUser")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class StoreClosedDateController : ControllerBase
    {
        private readonly IStoreClosedDateService _service;
        public StoreClosedDateController(IStoreClosedDateService service) => _service = service;

        [HttpGet]
        [ProducesResponseType(typeof(BaseResultDto<List<string>>), 200)]
        public async Task<IActionResult> Get([FromQuery] long storeId, [FromQuery] DateTime from, [FromQuery] DateTime to, CancellationToken cancellationToken)
            => Ok(await _service.GetAsync(storeId, from, to, cancellationToken));
    }
}
