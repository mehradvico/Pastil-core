using Application.Common.Dto.Result;
using Application.Services.Order.ShippingSrv.Dto;
using Application.Services.Order.ShippingSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Api.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class StoreClosedDateController : ControllerBase
    {
        private readonly IStoreClosedDateService _service;
        public StoreClosedDateController(IStoreClosedDateService service) => _service = service;

        [HttpGet("{storeId:long}")]
        [ProducesResponseType(typeof(BaseResultDto<List<string>>), 200)]
        public async Task<IActionResult> Get(long storeId, [FromQuery] DateTime from, [FromQuery] DateTime to, CancellationToken cancellationToken)
            => Ok(await _service.GetAsync(storeId, from, to, cancellationToken));

        [HttpPut("{storeId:long}")]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public async Task<IActionResult> Put(long storeId, [FromBody] StoreClosedDateChangeDto change, CancellationToken cancellationToken)
            => Ok(await _service.ChangeAsync(storeId, change, cancellationToken));
    }
}
