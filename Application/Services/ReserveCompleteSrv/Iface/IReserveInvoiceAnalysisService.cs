using Application.Common.Dto.Input;
using Application.Services.ReserveCompleteSrv;
using Application.Services.ReserveCompleteSrv.Dto;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReserveCompleteSrv.Iface;

#nullable enable

public interface IReserveInvoiceAnalysisService
{
    Task<ReserveInvoiceResult> AnalyzeAsync(string kind, long reserveId, ReserveInvoiceActor actor, UploadedFile? image, string currency, UploadedFile? file, long? invoiceId, string? contentSha256, CancellationToken cancellationToken);
}
