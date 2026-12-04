using Entities.Entities;
using Microsoft.EntityFrameworkCore;

namespace Persistence.Context;

internal static class TransferSettlementMapping
{
    internal static void Configure(ModelBuilder builder)
    {
        var row = builder.Entity<ReservationTransferSettlement>();
        row.ToTable("ReservationTransferSettlements");
        row.HasIndex(x => new { x.Kind, x.ReserveId, x.TransferId });
        row.HasIndex(x => new { x.CashProviderId, x.Kind, x.CashSettlementId });
        row.HasIndex(x => x.PaymentId).IsUnique().HasFilter("[PaymentId] IS NOT NULL");
        row.HasOne<ReservationTransfer>().WithOne().HasForeignKey<ReservationTransferSettlement>(x => x.TransferId).OnDelete(DeleteBehavior.NoAction);
        row.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.NoAction);
        row.HasOne<Settlement>().WithMany().HasForeignKey(x => x.CashSettlementId).OnDelete(DeleteBehavior.NoAction);
    }
}
