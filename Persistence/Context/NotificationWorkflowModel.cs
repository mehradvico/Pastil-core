using Entities.Entities;
using Entities.Entities.CoachField;
using Entities.Entities.NotificationWorkflowField;
using Entities.Entities.PansionField;
using Entities.Entities.Security;
using Microsoft.EntityFrameworkCore;

namespace Persistence.Context
{
    internal static class NotificationWorkflowModel
    {
        public static void Configure(ModelBuilder model)
        {
            model.Entity<CoachTrainingSession>(e =>
            {
                e.HasIndex(x => new { x.CoachReserveId, x.SessionNumber }).IsUnique();
                e.HasIndex(x => new { x.Cancelled, x.ScheduledAt });
                e.HasOne<CoachReserve>().WithMany().HasForeignKey(x => x.CoachReserveId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne<User>().WithMany().HasForeignKey(x => x.RecordedByUserId).OnDelete(DeleteBehavior.Restrict);
                e.ToTable(t => t.HasCheckConstraint("CK_CoachTrainingSessions_Number", "[SessionNumber] > 0"));
            });
            model.Entity<PansionStayEvent>(e =>
            {
                e.Property(x => x.Text).HasMaxLength(1000);
                e.Property(x => x.ReportDate).HasColumnType("date");
                e.HasIndex(x => new { x.PansionReserveId, x.Kind, x.ReportDate }).IsUnique();
                e.HasIndex(x => x.PansionReserveId).IsUnique().HasDatabaseName("IX_PansionStayEvents_OneArrival").HasFilter("[Kind] = 1");
                e.HasIndex(x => x.CreatedAtUtc);
                e.HasOne<PansionReserve>().WithMany().HasForeignKey(x => x.PansionReserveId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne<Picture>().WithMany().HasForeignKey(x => x.PictureId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne<User>().WithMany().HasForeignKey(x => x.RecordedByUserId).OnDelete(DeleteBehavior.Restrict);
                e.ToTable(t => t.HasCheckConstraint("CK_PansionStayEvents_KindPicture", "[Kind] = 1 OR ([Kind] = 2 AND [PictureId] IS NOT NULL)"));
            });
            model.Entity<OrderDeliveryResolution>(e =>
            {
                e.Property(x => x.ProductOrderId).HasMaxLength(450).IsRequired();
                e.Property(x => x.Result).HasMaxLength(500).IsRequired();
                e.HasIndex(x => new { x.ProductOrderId, x.ReportedAt }).IsUnique();
                e.HasIndex(x => x.ResolvedAtUtc);
                e.HasOne<ProductOrder>().WithMany().HasForeignKey(x => x.ProductOrderId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne<User>().WithMany().HasForeignKey(x => x.ResolvedByAdminId).OnDelete(DeleteBehavior.Restrict);
            });
            model.Entity<NotificationCampaign>(e =>
            {
                e.Property(x => x.DeduplicationKey).HasMaxLength(120).IsRequired();
                e.Property(x => x.Title).HasMaxLength(100).IsRequired();
                e.Property(x => x.Body).HasMaxLength(500).IsRequired();
                e.Property(x => x.HolidayFrom).HasColumnType("date");
                e.Property(x => x.HolidayTo).HasColumnType("date");
                e.HasIndex(x => x.DeduplicationKey).IsUnique();
                e.HasIndex(x => new { x.Active, x.StartsAtUtc, x.EndsAtUtc });
                e.HasOne<Pet>().WithMany().HasForeignKey(x => x.PetTypeId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedByAdminId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne<User>().WithMany().HasForeignKey(x => x.ApprovedByAdminId).OnDelete(DeleteBehavior.Restrict);
                e.ToTable(t =>
                {
                    t.HasCheckConstraint("CK_NotificationCampaigns_Window", "[EndsAtUtc] > [StartsAtUtc]");
                    t.HasCheckConstraint("CK_NotificationCampaigns_Kind", "([Kind] = 1 AND [HolidayFrom] IS NOT NULL AND [HolidayTo] IS NOT NULL AND [HolidayTo] >= [HolidayFrom]) OR ([Kind] = 2 AND [PetTypeId] IS NOT NULL)");
                    t.HasCheckConstraint("CK_NotificationCampaigns_Approval", "[Active] = 0 OR ([ApprovedAtUtc] IS NOT NULL AND [ApprovedByAdminId] IS NOT NULL)");
                });
            });
        }
    }
}
