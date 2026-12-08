using Application.Services.ReserveCompleteSrv.Dto;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Api.Areas.Provider.Controllers;

internal static class ReserveInvoiceActionResults
{
    public static IActionResult ToActionResult(this ControllerBase controller, ReserveInvoiceResult result) => result.Status switch
    {
        ReserveInvoiceStatus.Success when result.Value is ReserveInvoiceDownload download =>
            controller.File(download.Content, download.ContentType, download.DownloadName),
        ReserveInvoiceStatus.Success => controller.Ok(result.Value),
        ReserveInvoiceStatus.Invalid => controller.BadRequest(result.Value),
        ReserveInvoiceStatus.Missing when result.Value is not null => controller.NotFound(result.Value),
        ReserveInvoiceStatus.Missing => controller.NotFound(),
        ReserveInvoiceStatus.Forbidden => controller.Forbid(),
        ReserveInvoiceStatus.Changed => controller.Conflict(result.Value),
        ReserveInvoiceStatus.Busy => controller.StatusCode(StatusCodes.Status429TooManyRequests, result.Value),
        ReserveInvoiceStatus.Unavailable => controller.StatusCode(StatusCodes.Status503ServiceUnavailable, result.Value),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };
}
