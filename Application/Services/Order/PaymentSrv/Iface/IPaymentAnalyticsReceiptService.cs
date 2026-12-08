using Application.Common.Analytics;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Order.PaymentSrv.Iface;

public interface IPaymentAnalyticsReceiptService
{
    Task<PaymentAnalyticsReceipt> FindAsync(long owner, long? paymentId, string paymentCode, CancellationToken ct);
}
