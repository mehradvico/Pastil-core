namespace Application.Services.ReserveCompleteSrv.Dto;

#nullable enable

public sealed record ReserveInvoiceDownload(byte[] Content, string ContentType, string? DownloadName);
