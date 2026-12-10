using Application.Common.Dto.Input;
using Application.Services.ReserveCompleteSrv;
using Application.Services.ReserveCompleteSrv.Dto;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.ReserveCompleteSrv.Iface;

#nullable enable

public interface IReserveInvoiceService
{
    Task<ReserveInvoiceResult> MetadataAsync(string kind, long reserveId, ReserveInvoiceActor actor, CancellationToken cancellationToken);

    Task<ReserveInvoiceResult> ReadAsync(string kind, long reserveId, ReserveInvoiceActor actor, CancellationToken cancellationToken, long? invoiceId = null);

    Task<ReserveInvoiceResult> DocumentsAsync(string kind, long reserveId, ReserveInvoiceActor actor, CancellationToken cancellationToken);

    Task<ReserveInvoiceResult> AddDocumentFileAsync(string kind, long reserveId, ReserveInvoiceActor actor, UploadedFile? file,
        string? corners, long? parentInvoiceId, CancellationToken cancellationToken);

    Task<ReserveInvoiceResult> UploadAsync(string kind, long reserveId, ReserveInvoiceActor actor, UploadedFile? image, UploadedFile? file, CancellationToken cancellationToken, string? corners = null);

    Task<ReserveInvoiceResult> ConfirmFinancialsAsync(string kind, long reserveId, ReserveInvoiceActor actor, ReserveInvoiceFinancialConfirm? request, CancellationToken cancellationToken);

    Task<ReserveInvoiceResult> DeleteAsync(string kind, long reserveId, ReserveInvoiceActor actor, CancellationToken cancellationToken, long? invoiceId = null);
}
