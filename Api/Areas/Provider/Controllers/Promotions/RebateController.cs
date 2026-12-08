using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.Order.RebateSrv.Dto;
using Application.Services.Order.RebateSrv.Iface;
using Entities.Entities.PastilClubField;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Provider.Controllers
{
    /// <summary>کدهای تخفیف اختصاصی مرکزهای متعلق به نمایندهٔ جاری.</summary>
    [Area("Provider")]
    [Route("api/[area]/[controller]")]
    [ApiController]
    [Authorize]
    public class RebateController : ControllerBase
    {
        private readonly IRebateService _rebates;
        private readonly IProviderRebateAccessService _access;
        private readonly ICurrentUserHelper _currentUser;

        public RebateController(IRebateService rebates, IProviderRebateAccessService access, ICurrentUserHelper currentUser)
        {
            _rebates = rebates;
            _access = access;
            _currentUser = currentUser;
        }

        [HttpGet("{targetType}/{targetId:long}")]
        public async Task<IActionResult> Get(ClubRewardTargetTypeEnum targetType, long targetId, [FromQuery] RebateInputDto input)
        {
            if (!await _access.OwnsAsync(targetType, targetId, _currentUser.CurrentUser.UserId)) return NotFound(new BaseResultDto(false, Resource.Notification.NothingFound));
            input.TargetType = targetType;
            input.TargetId = targetId;
            input.UserId = null;
            return Ok(_rebates.SearchByTarget(input));
        }

        [HttpGet("{targetType}/{targetId:long}/ScopeOptions")]
        public async Task<IActionResult> ScopeOptions(ClubRewardTargetTypeEnum targetType, long targetId)
        {
            if (!await _access.OwnsAsync(targetType, targetId, _currentUser.CurrentUser.UserId)) return NotFound(new BaseResultDto(false, Resource.Notification.NothingFound));
            return Ok(await _rebates.GetScopeOptionsAsync(targetType, targetId));
        }

        [HttpPost("{targetType}/{targetId:long}")]
        public async Task<IActionResult> Post(ClubRewardTargetTypeEnum targetType, long targetId, RebateDto dto)
        {
            if (!await _access.OwnsAsync(targetType, targetId, _currentUser.CurrentUser.UserId, approvedOnly: true)) return NotFound(new BaseResultDto(false, Resource.Notification.NothingFound));
            dto.UserId = null;
            dto.SiteFundedPercent = 0m;
            dto.ProviderFundedPercent = 100m;
            return Ok(await _rebates.InsertForTargetAsync(dto, targetType, targetId));
        }

        [HttpPut("{targetType}/{targetId:long}/{id:long}/Active")]
        public async Task<IActionResult> Active(ClubRewardTargetTypeEnum targetType, long targetId, long id, [FromQuery] bool active)
        {
            if (!await _access.OwnsAsync(targetType, targetId, _currentUser.CurrentUser.UserId, approvedOnly: true) || !await _access.CouponBelongsAsync(id, targetType, targetId))
                return NotFound(new BaseResultDto(false, Resource.Notification.NothingFound));
            return Ok(await _rebates.SetActiveAsync(id, active));
        }

        [HttpDelete("{targetType}/{targetId:long}/{id:long}")]
        public async Task<IActionResult> Delete(ClubRewardTargetTypeEnum targetType, long targetId, long id)
        {
            if (!await _access.OwnsAsync(targetType, targetId, _currentUser.CurrentUser.UserId, approvedOnly: true) || !await _access.CouponBelongsAsync(id, targetType, targetId))
                return NotFound(new BaseResultDto(false, Resource.Notification.NothingFound));
            return Ok(await _rebates.DeleteForStoreAsync(id, null));
        }
    }
}
