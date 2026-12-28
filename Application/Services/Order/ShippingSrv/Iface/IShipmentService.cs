using Application.Common.Dto.Result;
using Application.Services.Order.ShippingSrv.Dto;
using Entities.Entities;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.Order.ShippingSrv.Iface
{
    public interface IShipmentService
    {
        Task StagePaidTipaxShipmentsAsync(ProductOrder order, CancellationToken cancellationToken = default);

        Task<BaseResultDto> CancelTipaxBeforeRefundAsync(string orderId, bool seller, CancellationToken cancellationToken);
        Task CreateForPaidOrderAsync(
            ProductOrder productOrder,
            CancellationToken cancellationToken = default);

        Task CancelForOrderAsync(
            string productOrderId,
            CancellationToken cancellationToken = default);

        Task<BaseResultDto> ConfirmBySellerAsync(
            long storeId,
            long productOrderStoreId,
            CancellationToken cancellationToken = default);

        Task<BaseResultDto> MarkReadyBySellerAsync(
            long storeId,
            long productOrderStoreId,
            CancellationToken cancellationToken = default);

        Task<BaseResultDto<List<SellerShipmentVDto>>> GetAwaitingForStoreAsync(
            long storeId,
            CancellationToken cancellationToken = default);

        Task<BaseResultDto<List<AdminShipmentVDto>>> GetForOrderAsync(
            string productOrderId,
            CancellationToken cancellationToken = default);

        Task<BaseResultDto> ExtendSellerDeadlineAsync(
            long shipmentId,
            int minutes,
            long adminUserId,
            CancellationToken cancellationToken = default);

        Task<int> ProcessUnconfirmedAsync(CancellationToken cancellationToken = default);
        Task AskReceivedAsync(CancellationToken cancellationToken = default);

        Task ProcessScheduledCourierActionsAsync(CancellationToken cancellationToken = default);

        Task ReportNotReceivedAsync(
            string productOrderId,
            CancellationToken cancellationToken = default);

        Task HandleMiareWebhookAsync(
            string payload,
            CancellationToken cancellationToken = default);

        Task<int> ReconcileMiareTripsAsync(CancellationToken cancellationToken = default);
    }
}
