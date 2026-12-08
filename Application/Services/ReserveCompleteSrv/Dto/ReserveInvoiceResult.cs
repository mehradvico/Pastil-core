using Application.Services.ReserveCompleteSrv;

namespace Application.Services.ReserveCompleteSrv.Dto;

#nullable enable

public enum ReserveInvoiceStatus
{
    Success,
    Invalid,
    Missing,
    Forbidden,
    Changed,
    Busy,
    Unavailable
}

public sealed record ReserveInvoiceResult(ReserveInvoiceStatus Status, object? Value = null)
{
    public static ReserveInvoiceResult Invalid(InvoiceDataException exception) =>
        new(ReserveInvoiceStatus.Invalid, new { isSuccess = false, errorCode = exception.Code, message = exception.Message });
}
