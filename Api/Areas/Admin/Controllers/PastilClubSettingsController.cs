using Application.Common.Dto.Result;
using Application.Common.Interface;
using Application.Services.PastilClubSrvs.LoyaltySrv;
using Entities.Entities.PastilClubField;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Admin.Controllers
{
    /// <summary>سطح‌ها و امتیاز درصدی کلاب</summary>
    [Area("Admin"), Route("api/[area]/[controller]"), ApiController, Authorize]
    public class PastilClubSettingsController : ControllerBase
    {
        private readonly IClubLoyaltyService _loyalty;
        private readonly ICurrentUserHelper _currentUser;
        public PastilClubSettingsController(IClubLoyaltyService loyalty, ICurrentUserHelper currentUser)
        { _loyalty = loyalty; _currentUser = currentUser; }

        /// <summary>مشاهده تنظیمات سطح و امتیاز درصدی</summary>
        [HttpGet]
        public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
            Ok(new BaseResultDto<ClubLoyaltySettings>(true, await _loyalty.SettingsAsync(cancellationToken)));

        /// <summary>ویرایش تنظیمات سطح و امتیاز درصدی</summary>
        [HttpPut]
        public async Task<IActionResult> Put(ClubLoyaltySettings input, CancellationToken cancellationToken) =>
            Ok(await _loyalty.UpdateSettingsAsync(input, _currentUser.CurrentUser.UserId, cancellationToken));
    }
}
