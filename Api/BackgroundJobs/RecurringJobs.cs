using Application.Services.Accounting.UserTokenSrv.Iface;
using Application.Services.ReminderSrvs.ReminderSrv.Iface;
using Application.Services.Setting.NoticeSrv.Iface;
using Hangfire;
using Utility.BackgroundTask.Iface;

namespace Api.BackgroundJobs;

internal static class RecurringJobs
{
    public static void RegisterRecurringJobs(this WebApplication app)
    {
        var recurringJobManager = app.Services.GetRequiredService<IRecurringJobManager>();
        recurringJobManager.AddOrUpdate<AndroidReleaseNotificationJob>(
            "CustomerAndroidReleasePush", job => job.RunAsync(CancellationToken.None), Cron.Minutely);
        recurringJobManager.AddOrUpdate<Api.BackgroundJobs.HesabfaSyncJob>(
            "HesabfaAccountingReconciliation", job => job.RunAsync(CancellationToken.None), Cron.Minutely);
        recurringJobManager.AddOrUpdate<Application.Services.ReservationReviewSrv.ReservationRefundNoticeJob>(
            "ReservationRefundAdminNotice", job => job.RunAsync(CancellationToken.None), "* * * * *");
        recurringJobManager.AddOrUpdate<Api.BackgroundJobs.ProviderOnboardingNoticeJob>(
            "ProviderOnboardingAdminNotice", job => job.RunAsync(), Cron.Minutely);
        recurringJobManager.AddOrUpdate<Api.BackgroundJobs.MessageAutomationJob>(
            "MessageAutomationRemainingPushes", service => service.RunAsync(CancellationToken.None), "*/5 * * * *");
        recurringJobManager.AddOrUpdate<Api.BackgroundJobs.ReservationAutomationJob>(
            "ReservationSmsAutomation", service => service.RunAsync(CancellationToken.None), "* * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.PastilClubSrvs.LoyaltySrv.ClubPendingPointJob>(
            "PastilClubActivatePendingPoints", x => x.RunAsync(), Cron.Hourly);
        recurringJobManager.AddOrUpdate<INoticeService>("ArchiveNotices", x => x.ArchiveExpiredAsync(), Cron.Hourly);
        recurringJobManager.AddOrUpdate<Application.Services.ConsultationSrvs.ConsultationPurchaseSrv.Iface.IConsultationPurchaseService>(
            "ConsultationExpireOverdue", x => x.ExpireOverdueAsync(), Cron.Minutely);
        recurringJobManager.AddOrUpdate<Application.Services.ConsultationSrvs.ConsultationSessionSrv.Iface.IConsultationSessionService>(
            "ConsultationCompleteExpired", x => x.CompleteExpiredAsync(), Cron.Minutely);
        recurringJobManager.AddOrUpdate<Application.Services.ConsultationSrvs.ConsultationNotificationSrv.Iface.IConsultationNotificationService>(
            "ConsultationNotifyPurchases", x => x.NotifyPendingPurchasesAsync(), Cron.Minutely);
        recurringJobManager.AddOrUpdate<Application.Services.ConsultationSrvs.ConsultationNotificationSrv.Iface.IConsultationNotificationService>(
            "ConsultationEndingSoon", x => x.NotifyEndingSoonAsync(), Cron.Minutely);
        recurringJobManager.AddOrUpdate<Application.Services.ConsultationSrvs.ConsultationNotificationSrv.Iface.IConsultationNotificationService>(
            "ConsultationNotifyUnclaimed", x => x.NotifyUnclaimedAsync(), Cron.Minutely);
        recurringJobManager.AddOrUpdate<Application.Services.ConsultationSrvs.ConsultationNotificationSrv.Iface.IConsultationNotificationService>(
            "ConsultationOverdueChatReservations", x => x.NotifyOverdueChatReservationsAsync(), Cron.Minutely);
        recurringJobManager.AddOrUpdate<Application.Services.ConsultationSrvs.ConsultationNotificationSrv.Iface.IConsultationNotificationService>(
            "ConsultationBookingReminders", x => x.NotifyBookingRemindersAsync(), Cron.Minutely);
        recurringJobManager.AddOrUpdate<ConsultationOpeningReminderJob>(
            "ConsultationOpeningReminders", job => job.RunAsync(CancellationToken.None), Cron.Minutely);
        recurringJobManager.AddOrUpdate<Application.Services.Order.PaymentSrv.Iface.IPaymentService>(
            "PaymentReconcileUnconfirmed", x => x.ReconcileUnconfirmedAsync(), "*/5 * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.ReserveDebtSrv.IReserveDebtService>(
            "ReserveDebtAutoCollect", x => x.AutoCollectAsync(), "*/5 * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.ReserveDebtSrv.IReserveDebtService>(
            "ReserveDebtReminders", x => x.SendDebtRemindersAsync(), "*/15 * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.Order.ProductOrderSrv.Iface.IProductOrderService>(
            "ProductOrderAutoDelivery", x => x.AutoConfirmDeliveriesAsync(), "*/5 * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.Order.RebateSrv.Iface.IRebateService>(
            "ExpireAutomaticVenueDiscounts", x => x.DeactivateExpiredAutomaticAsync(), Cron.Minutely);
        var tehranTimeZone = TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");
        recurringJobManager.AddOrUpdate<Api.BackgroundJobs.DailyTelegramFeedJob>(
            "PastilFeedDailyReport", job => job.RunAsync(tehranTimeZone.Id, null!, CancellationToken.None), "0 0 * * *",
            new RecurringJobOptions { TimeZone = tehranTimeZone });
        recurringJobManager.AddOrUpdate<Api.BackgroundJobs.TelegramUserMilestoneJob>(
            "PastilFeedUserMilestones", job => job.RunAsync(null!, CancellationToken.None), Cron.Minutely);
        recurringJobManager.AddOrUpdate<Application.Services.Order.ShippingSrv.Iface.IShipmentService>(
            "ShipmentSellerConfirmSweep",
            service => service.ProcessUnconfirmedAsync(CancellationToken.None),
            "*/5 * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.Order.ShippingSrv.Iface.IShipmentService>(
            "ShipmentScheduledCourierActions", service => service.ProcessScheduledCourierActionsAsync(CancellationToken.None), Cron.Minutely);
        recurringJobManager.AddOrUpdate<Application.Services.Order.ShippingSrv.Iface.IShipmentService>(
            "MiareReceiptQuestions", service => service.AskReceivedAsync(CancellationToken.None), Cron.Minutely);
        recurringJobManager.AddOrUpdate<Application.Services.Order.ShippingSrv.Iface.IShipmentService>(
            "MiareTripReconcile",
            service => service.ReconcileMiareTripsAsync(CancellationToken.None),
            "*/5 * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.Order.ShippingSrv.TipaxShipmentService>(
            "TipaxShipmentReconcile", service => service.ReconcileAsync(CancellationToken.None), "*/5 * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.Order.CartSrv.Iface.IAbandonedCartReminderService>(
            "AbandonedCartPush",
            service => service.SendPushRemindersAsync(CancellationToken.None),
            "*/10 * * * *",
            new RecurringJobOptions { TimeZone = tehranTimeZone });
        recurringJobManager.RemoveIfExists("AbandonedCartSms");
        recurringJobManager.AddOrUpdate<Application.Services.MarketingSrv.IPaymentReminderService>(
            "FailedPaymentReminder",
            service => service.SendFailedPaymentRemindersAsync(CancellationToken.None),
            "*/5 * * * *",
            new RecurringJobOptions { TimeZone = tehranTimeZone });
        recurringJobManager.AddOrUpdate<Application.Services.MarketingSrv.IPaymentReminderService>(
            "UnpaidReserveReminder",
            service => service.SendUnpaidReserveRemindersAsync(CancellationToken.None),
            "*/5 * * * *",
            new RecurringJobOptions { TimeZone = tehranTimeZone });
        recurringJobManager.RemoveIfExists("MemoryDailyReminder");
        recurringJobManager.AddOrUpdate<IReminderService>(
            "Reminder",
            service => service.SyncReminderAsync(),
            Cron.Minutely,
            new RecurringJobOptions { TimeZone = tehranTimeZone });
        recurringJobManager.AddOrUpdate<Application.Services.CommonSrv.PushNotificationSrv.Iface.IPushNotificationService>(
            "PushNotificationDispatch",
            service => service.SendPushGroupAsync(100),
            Cron.Minutely);
        recurringJobManager.AddOrUpdate<Api.BackgroundJobs.AdminRegistrationSmsJob>(
            "AdminRegistrationSmsDispatch", service => service.RunAsync(), Cron.Minutely);
        recurringJobManager.AddOrUpdate<Application.Services.PansionSrvs.PansionReserveSrv.Iface.IPansionReserveApprovalService>(
            "PansionReserveExpireOverdue",
            service => service.ExpireOverdueAsync(CancellationToken.None),
            "*/5 * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.GroomerSrvs.GroomerReserveSrv.Iface.IGroomerReserveApprovalService>(
            "GroomerReserveExpireOverdue",
            service => service.ExpireOverdueAsync(CancellationToken.None),
            "*/5 * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.ClinicSrvs.ClinicReserveSrv.Iface.IClinicReserveApprovalService>(
            "ClinicReserveExpireOverdue",
            service => service.ExpireOverdueAsync(CancellationToken.None),
            "*/5 * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.CoachSrvs.CoachReserveSrv.Iface.ICoachReserveApprovalService>(
            "CoachReserveExpireOverdue",
            service => service.ExpireOverdueAsync(CancellationToken.None),
            "*/5 * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.TripSrv.TripOngoingSrv.ITripOngoingNotificationService>(
            "TripOngoingNotification",
            service => service.SyncAsync(CancellationToken.None),
            "* * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.TripSrv.TripSrv.Iface.ITripService>(
            "DispatchScheduledTrips",
            service => service.DispatchScheduledTripsAsync(),
            "* * * * *");
        recurringJobManager.RemoveIfExists("AutoCancelUnansweredInstantTrips");
        recurringJobManager.RemoveIfExists("NotifyAdminForSlowInstantTrips");
        recurringJobManager.AddOrUpdate<Application.Services.TripSrv.TripSrv.Iface.ITripService>(
            "AutoCancelUnassignedTrips",
            service => service.AutoCancelUnassignedTripsAsync(),
            "* * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.TripSrv.TripSrv.Iface.ITripService>(
            "NotifyAdminForUnassignedTrips",
            service => service.NotifyAdminForUnassignedTripsAsync(),
            "* * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.Accounting.UserTokenSrv.Iface.IUserTokenService>(
            "PurgeExpiredUserTokens",
            service => service.PurgeExpiredAsync(),
            "30 3 * * *",
            new RecurringJobOptions { TimeZone = tehranTimeZone });
        recurringJobManager.AddOrUpdate<IUserTokenService>(
            "PurgeRefreshRecoveryData", service => service.PurgeRecoveryDataAsync(), "* * * * *");
        recurringJobManager.AddOrUpdate<Application.Services.FinanceSrvs.UserBankCardSrv.Iface.IUserBankCardProtectionService>(
            "ProtectBankCardData",
            service => service.ProtectExistingAsync(),
            "40 3 * * *",
            new RecurringJobOptions { TimeZone = tehranTimeZone });
        if (Application.Common.Security.SensitiveDataProtector.IsConfigured)
            Hangfire.BackgroundJob.Enqueue<Application.Services.FinanceSrvs.UserBankCardSrv.Iface.IUserBankCardProtectionService>(service => service.ProtectExistingAsync());
        else
            app.Logger.LogWarning("Security:BankCardEncryptionKey (PASTIL_BANKCARD_ENCRYPTION_KEY) is not configured: bank cards are unencrypted and provider onboarding identity/document uploads are disabled.");
        recurringJobManager.AddOrUpdate<Application.Services.Accounting.UserPetSrv.Iface.IUserPetService>(
            "PetBirthdayPush",
            service => service.SendBirthdayPushesAsync(CancellationToken.None),
            "0 0 * * *",
            new RecurringJobOptions { TimeZone = tehranTimeZone });
        recurringJobManager.AddOrUpdate<Application.Services.Accounting.UserPetSrv.Iface.IUserPetService>(
            "CustomerBirthdayGreeting",
            service => service.SendOwnerBirthdayGreetingsAsync(CancellationToken.None),
            "*/15 9-11 * * *",
            new RecurringJobOptions { TimeZone = tehranTimeZone });
        recurringJobManager.AddOrUpdate<Application.Services.CommonSrv.PushBroadcastSrv.Iface.IPushScheduleService>(
            "PushMessageScheduleDispatch",
            service => service.DispatchDueAsync(CancellationToken.None),
            "*/5 * * * *",
            new RecurringJobOptions { TimeZone = tehranTimeZone });
        recurringJobManager.AddOrUpdate<Application.Services.Setting.SmsSrv.SmsCampaignService>(
            "SmsCampaignScheduleDispatch",
            service => service.DispatchDueAsync(CancellationToken.None),
            "* * * * *",
            new RecurringJobOptions { TimeZone = tehranTimeZone });
        recurringJobManager.AddOrUpdate<Application.Services.SchoolSrvs.SchoolReserveSrv.Iface.ISchoolReserveService>(
            "SchoolClassStartingPush",
            service => service.SendClassStartingPushesAsync(CancellationToken.None),
            "*/5 * * * *",
            new RecurringJobOptions { TimeZone = tehranTimeZone });
        recurringJobManager.AddOrUpdate<Application.Services.SchoolSrvs.SchoolCourseLiveSrv.Iface.ISchoolCourseLiveService>(
            "SchoolClassReminderPush",
            service => service.SendClassReminderPushesAsync(CancellationToken.None),
            "*/1 * * * *",
            new RecurringJobOptions { TimeZone = tehranTimeZone });
        recurringJobManager.AddOrUpdate<Application.Services.SchoolSrvs.SchoolTeachingSrv.ISchoolTeachingService>(
            "SchoolClassDayBeforeReminder",
            service => service.SendDayBeforeRemindersAsync(CancellationToken.None),
            "15 * * * *",
            new RecurringJobOptions { TimeZone = tehranTimeZone });
        recurringJobManager.RemoveIfExists("GeneratePetResanServiceTrips");
        recurringJobManager.RemoveIfExists("PetResanWalletTopUpReminder");
        Hangfire.BackgroundJob.Enqueue<Application.Services.TripSrv.TripSrv.Iface.ITripService>(service => service.GeneratePetResanServiceTripsAsync());
        recurringJobManager.AddOrUpdate<Application.Services.TripSrv.TripSrv.Iface.ITripService>(
            "SendUpcomingTripReminderPush",
            service => service.SendUpcomingTripReminderPushAsync(),
            "* * * * *");

        using (var jobScope = app.Services.CreateScope())
        {
            var backgroundTask = jobScope.ServiceProvider.GetRequiredService<IBackgroundTask>();
            backgroundTask.StartSyncSmsAsync().GetAwaiter().GetResult();
            backgroundTask.StartSyncCloseTicketAsync().GetAwaiter().GetResult();
            backgroundTask.StartSyncExpiredDiscountAsync().GetAwaiter().GetResult();
            backgroundTask.StartSyncDriverAcceptAsync().GetAwaiter().GetResult();
        }
    }
}
