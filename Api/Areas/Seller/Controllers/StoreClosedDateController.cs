using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.Order.ShippingSrv.Dto;
using Application.Services.Order.ShippingSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Api.Areas.Seller.Controllers
{
    [Area("Seller")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class StoreClosedDateController : ControllerBase
    {
        private readonly IStoreClosedDateService _service;
        private readonly ICurrentUserHelper _currentUser;
        public StoreClosedDateController(IStoreClosedDateService service, ICurrentUserHelper currentUser)
        {
            _service = service;
            _currentUser = currentUser;
        }

        [HttpGet]
        [ProducesResponseType(typeof(BaseResultDto<List<string>>), 200)]
        public async Task<IActionResult> Get([FromQuery] DateTime from, [FromQuery] DateTime to, CancellationToken cancellationToken)
        {
            var storeId = _currentUser.CurrentUser?.StoreId ?? 0;
            return Ok(storeId <= 0
                ? new BaseResultDto<List<string>>(false, Resource.Notification.AccessDenied, null)
                : await _service.GetAsync(storeId, from, to, cancellationToken));
        }

        [HttpPut]
        [ProducesResponseType(typeof(BaseResultDto), 200)]
        public async Task<IActionResult> Put([FromBody] StoreClosedDateChangeDto change, CancellationToken cancellationToken)
        {
            var storeId = _currentUser.CurrentUser?.StoreId ?? 0;
            return Ok(storeId <= 0
                ? new BaseResultDto(false, Resource.Notification.AccessDenied)
                : await _service.ChangeAsync(storeId, change, cancellationToken));
        }
    }
}
