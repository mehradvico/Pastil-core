using Application.Common.Dto.Result;
using Application.Services.Accounting.UserPetSrv.Dto;
using Application.Services.Accounting.UserPetSrv.Iface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers
{
    /// <summary>
    /// پت‌های کاربران
    /// </summary>
    ///
    [Area("Admin")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class UserPetController : ControllerBase
    {
        private IUserPetService UserPetService;
        public UserPetController(IUserPetService UserPetService)
        {
            this.UserPetService = UserPetService;
        }
        /// <summary>
        ///  اطلاعات پت 
        /// </summary>
        /// <param name="id">شناسه</param>
        /// <returns>
        /// </returns>
        [HttpGet("{id}")]
        [ProducesResponseType(typeof(BaseResultDto<UserPetVDto>), 200)]
        public async Task<IActionResult> Get(long id)
        {
            var result = await UserPetService.FindAsyncVDto(id, includeInactive: true);
            return Ok(result);
        }
        /// <summary>
        ///  جستجو
        /// </summary>
        /// <returns></returns> 

        [HttpGet]
        [ProducesResponseType(typeof(UserPetSearchDto), 200)]
        public IActionResult Get([FromQuery] UserPetInputDto dto, [FromQuery] string? ownerQuery = null)
        {
            var searchDto = UserPetService.SearchForAdmin(dto, ownerQuery);
            return Ok(searchDto);
        }
    }
}
