using Application.Common.Analytics;
using Application.Common.Interface;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System.Globalization;

namespace Api.Areas.EndUser.Controllers;

[Area("EndUser")]
[Route("api/[area]/[controller]")]
[ApiController]
[Authorize]
public sealed class PaymentAnalyticsReceiptController(IDataBaseContext db,ICurrentUserHelper user) : ControllerBase
{
    public sealed class Locator { public string? PaymentId {get;set;} public string? PaymentCode {get;set;} }
    [HttpPost]
    [ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> Post([FromBody] Locator? locator,CancellationToken ct)
    {
        Response.Headers.CacheControl="no-store";
        var owner=user.CurrentUser?.UserId??0;
        if(owner<=0)return Unauthorized();
        if(locator is null||(locator.PaymentId is null)==(locator.PaymentCode is null))return BadRequest();
        var rows=db.Payments.AsNoTracking().Where(payment=>payment.UserId==owner&&payment.IsSuccess==true&&payment.GatewayStatus=="APPLIED"&&payment.AppliedDate!=null);
        if(locator.PaymentId is not null){var id=PaymentAnalyticsReceiptRules.CanonicalPaymentId(locator.PaymentId);if(id is null)return BadRequest();var number=long.Parse(id,CultureInfo.InvariantCulture);rows=rows.Where(payment=>payment.Id==number);}
        else {if(!PaymentAnalyticsReceiptRules.ValidPaymentCode(locator.PaymentCode))return BadRequest();rows=rows.Where(payment=>payment.PaymentCode==locator.PaymentCode);}
        var matches=await rows.Take(2).Select(payment=>new {payment.Id,payment.UserId,payment.IsSuccess,payment.GatewayStatus,payment.AppliedDate,payment.CallBackTypeLabel,payment.ProductOrderId,payment.CallBackId}).ToListAsync(ct);
        // Targets are projected only for internal ownership/canonicalization; the response never includes them.
        var row=matches.Count==1?matches[0]:null;
        if(row is null)return NotFound();
        var receiptPayment=new Entities.Entities.Payment{Id=row.Id,UserId=row.UserId,IsSuccess=row.IsSuccess,
            GatewayStatus=row.GatewayStatus,AppliedDate=row.AppliedDate,CallBackTypeLabel=row.CallBackTypeLabel,
            ProductOrderId=row.ProductOrderId,CallBackId=row.CallBackId};
        if(!PaymentAnalyticsCanonicalReceiptRules.SupportedTarget(receiptPayment))return NotFound();
        var reserveId=long.TryParse(row.CallBackId,NumberStyles.None,CultureInfo.InvariantCulture,out var parsedReserve)?parsedReserve:0;
        var ownsActualTarget=row.CallBackTypeLabel switch
        {
            "ProductOrder"=>await db.ProductOrders.AsNoTracking().AnyAsync(order=>order.Id==row.ProductOrderId&&order.UserId==owner,ct),
            "ClinicReserve"=>await db.ClinicReserves.AsNoTracking().AnyAsync(reserve=>reserve.Id==reserveId&&reserve.BookerId==owner,ct),
            "GroomerReserve"=>await db.GroomerReserves.AsNoTracking().AnyAsync(reserve=>reserve.Id==reserveId&&reserve.BookerId==owner,ct),
            "CoachReserve"=>await db.CoachReserves.AsNoTracking().AnyAsync(reserve=>reserve.Id==reserveId&&reserve.BookerId==owner,ct),
            "SchoolReserve"=>await db.SchoolReserves.AsNoTracking().AnyAsync(reserve=>reserve.Id==reserveId&&reserve.BookerId==owner,ct),
            "PansionReserve"=>await db.PansionReserves.AsNoTracking().AnyAsync(reserve=>reserve.Id==reserveId&&reserve.BookerId==owner,ct),
            _=>false
        };
        if(!ownsActualTarget)return NotFound();
        var canonical=await PaymentAnalyticsCanonicalReceiptRules.CanonicalCandidates(db.Payments.AsNoTracking(),receiptPayment,owner)
            .Select(candidate=>candidate.Id).FirstOrDefaultAsync(ct);
        // A subsequent legitimate debt/retry receipt is money movement, not a second business conversion.
        if(canonical!=receiptPayment.Id)return NotFound();
        var receipt=PaymentAnalyticsReceiptRules.Create(receiptPayment,owner,DateTimeOffset.UtcNow);
        // Preserve the same generic response for absent, foreign, unapplied, unsupported, late and noncanonical receipts.
        return receipt is null?NotFound():Ok(receipt);
    }
}


