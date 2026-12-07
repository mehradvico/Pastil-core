using Entities.Entities;
using Entities.Entities.ServiceCatalogField;
using Entities.Entities.GroomerField;
using Entities.Entities.ClinicField;
using Entities.Entities.CoachField;
using Entities.Entities.CommonField;
using Entities.Entities.LocationField;
using Entities.Entities.PansionField;
using Entities.Entities.PetResanServiceField;
using Entities.Entities.SchoolField;
using Entities.Entities.PastilMatchField;
using Entities.Entities.PastilAIField;
using Entities.Entities.PastilClubField;
using Entities.Entities.ProviderField;
using Entities.Entities.Security;
using Entities.Entities.ShippingField;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Data;
using Persistence.Security;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Persistence.Context
{
    public class DataBaseContext : DbContext, IDataBaseContext
    {
        public DbSet<ReservationAutomationSetting> ReservationAutomationSettings { get; set; }
        public DbSet<ReservationAutomationRule> ReservationAutomationRules { get; set; }
        public DbSet<ReservationAutomationFact> ReservationAutomationFacts { get; set; }
        public DbSet<ReservationAutomationCase> ReservationAutomationCases { get; set; }
        public DbSet<ReservationAutomationDelivery> ReservationAutomationDeliveries { get; set; }
        public DbSet<VenueChangeLog> VenueChangeLogs { get; set; }
        public DbSet<ReservationCancellationRequest> ReservationCancellationRequests { get; set; }
        public DbSet<ReservationRefundRequest> ReservationRefundRequests { get; set; }
        public DbSet<ReservationTimeChange> ReservationTimeChanges { get; set; }
        public DbSet<ReservationTransfer> ReservationTransfers { get; set; }
        public DbSet<Entities.Entities.NotificationWorkflowField.CoachTrainingSession> CoachTrainingSessions { get; set; }
        public DbSet<Entities.Entities.NotificationWorkflowField.PansionStayEvent> PansionStayEvents { get; set; }
        public DbSet<Entities.Entities.NotificationWorkflowField.OrderDeliveryResolution> OrderDeliveryResolutions { get; set; }
        public DbSet<Entities.Entities.NotificationWorkflowField.NotificationCampaign> NotificationCampaigns { get; set; }

        public DataBaseContext(DbContextOptions options) : base(options)
        {
            ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        }

        public Task<IDbContextTransaction> BeginTransactionAsync(IsolationLevel isolationLevel, CancellationToken cancellationToken = default)
        {
            return Database.BeginTransactionAsync(isolationLevel, cancellationToken);
        }

        public async Task<long> GetNextPaymentCodeNumberAsync(CancellationToken cancellationToken = default)
        {
            return await GetNextSequenceValueAsync("PaymentCodeSequence", cancellationToken);
        }

        public async Task<long> GetNextBusinessCodeNumberAsync(CancellationToken cancellationToken = default)
        {
            return await GetNextSequenceValueAsync("BusinessCodeSequence", cancellationToken);
        }

        public async Task AcquireTransactionLockAsync(string resource, int timeoutMilliseconds = 10000, CancellationToken cancellationToken = default)
        {
            if (Database.CurrentTransaction == null)
                throw new InvalidOperationException("AcquireTransactionLockAsync requires an active transaction.");

            // Owner = Transaction: قفل خودکار با Commit/Rollback آزاد می‌شود. اگر در زمان تعیین‌شده
            // گرفته نشد (کد بازگشتی منفی) استثنا می‌دهیم تا کار بدون قفل ادامه پیدا نکند.
            await Database.ExecuteSqlInterpolatedAsync($@"
DECLARE @lockResult int;
EXEC @lockResult = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = {timeoutMilliseconds};
IF @lockResult < 0 THROW 51000, 'Could not acquire application lock.', 1;", cancellationToken);
        }

        private async Task<long> GetNextSequenceValueAsync(string sequenceName, CancellationToken cancellationToken)
        {
            var connection = Database.GetDbConnection();
            var shouldCloseConnection = connection.State != ConnectionState.Open;

            if (shouldCloseConnection)
                await connection.OpenAsync(cancellationToken);

            try
            {
                await using var command = connection.CreateCommand();
                command.CommandText = $"SELECT NEXT VALUE FOR dbo.{sequenceName};";
                command.Transaction = Database.CurrentTransaction?.GetDbTransaction();
                var result = await command.ExecuteScalarAsync(cancellationToken);
                return Convert.ToInt64(result);
            }
            finally
            {
                if (shouldCloseConnection)
                    await connection.CloseAsync();
            }
        }

        public override int SaveChanges()
        {
            return SaveChanges(true);
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            NormalizeSlugs();
            foreach (var wallet in PendingWalletsWithoutCode())
                wallet.TransactionCode = CreateWalletTransactionCode(wallet, GetNextSequenceValue("BusinessCodeSequence"));

            try
            {
                return base.SaveChanges(acceptAllChangesOnSuccess);
            }
            catch (DbUpdateException exception) when (IsDuplicateSlug(exception))
            {
                throw new ValidationException(
                    "Slug ساخته‌شده تکراری است. مقدار Label را تغییر دهید.",
                    exception);
            }
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return SaveChangesAsync(true, cancellationToken);
        }

        public override async Task<int> SaveChangesAsync(
            bool acceptAllChangesOnSuccess,
            CancellationToken cancellationToken = default)
        {
            NormalizeSlugs();
            foreach (var wallet in PendingWalletsWithoutCode())
                wallet.TransactionCode = CreateWalletTransactionCode(
                    wallet,
                    await GetNextSequenceValueAsync("BusinessCodeSequence", cancellationToken));

            try
            {
                return await base.SaveChangesAsync(
                    acceptAllChangesOnSuccess,
                    cancellationToken);
            }
            catch (DbUpdateException exception) when (IsDuplicateSlug(exception))
            {
                throw new ValidationException(
                    "Slug ساخته‌شده تکراری است. مقدار Label را تغییر دهید.",
                    exception);
            }
        }

        private void NormalizeSlugs()
        {
            // فقط موجودیت‌هایی که واقعاً در همین SaveChanges درج/ویرایش می‌شن رو نرمال‌سازی کن.
            // قبلاً همه‌ی ISlugEntity های ردیابی‌شده (حتی Unchanged) رو شامل می‌شد؛ این یعنی
            // وقتی مثلاً ذخیره‌ی یک Post باعث می‌شد دسته‌بندی‌های اجدادش (برای Many-to-Many)
            // دوباره به Context متصل بشن، همون دسته‌بندی‌های دست‌نخورده هم Slug‌شون از روی
            // Label دوباره محاسبه و در دیتابیس نوشته می‌شد - و اگه یه Label قدیمی/باگ‌دار
            // (مثل مقدار placeholder تکراری) داشت، ذخیره‌ی یک پست کاملاً بی‌ربط با خطای
            // "Slug تکراری" شکست می‌خورد.
            foreach (var entry in ChangeTracker.Entries<ISlugEntity>()
                         .Where(x => x.State is EntityState.Added or EntityState.Modified))
            {
                var normalizedSlug = SlugNormalizer.Normalize(entry.Entity.GetSlugSource());

                if (!string.Equals(entry.Entity.Slug, normalizedSlug, StringComparison.Ordinal))
                    entry.Entity.Slug = normalizedSlug;
            }
        }

        // هر ردیف کیف پولی که در همین SaveChanges درج می‌شود و هنوز کد ندارد (همه‌ی مسیرها: شارژ، پرداخت، بازگشت وجه، دستی)
        private List<Wallet> PendingWalletsWithoutCode()
        {
            return ChangeTracker.Entries<Wallet>()
                .Where(entry => entry.State == EntityState.Added && string.IsNullOrWhiteSpace(entry.Entity.TransactionCode))
                .Select(entry => entry.Entity)
                .ToList();
        }

        private static string CreateWalletTransactionCode(Wallet wallet, long sequenceNumber)
        {
            var createdAt = wallet.CreateDate == default ? DateTime.Now : wallet.CreateDate;
            return BusinessCodeFormatter.Format("WLT", createdAt, sequenceNumber);
        }

        private long GetNextSequenceValue(string sequenceName)
        {
            var connection = Database.GetDbConnection();
            var shouldCloseConnection = connection.State != ConnectionState.Open;

            if (shouldCloseConnection)
                connection.Open();

            try
            {
                using var command = connection.CreateCommand();
                command.CommandText = $"SELECT NEXT VALUE FOR dbo.{sequenceName};";
                command.Transaction = Database.CurrentTransaction?.GetDbTransaction();
                return Convert.ToInt64(command.ExecuteScalar());
            }
            finally
            {
                if (shouldCloseConnection)
                    connection.Close();
            }
        }

        private static bool IsDuplicateSlug(DbUpdateException exception)
        {
            return exception.InnerException is SqlException sqlException &&
                   sqlException.Number is 2601 or 2627 &&
                   sqlException.Message.Contains("Slug", StringComparison.OrdinalIgnoreCase);
        }

        public DbSet<Address> Addresses { get; set; }
        public DbSet<AdminSetting> AdminSettings { get; set; }
        public DbSet<AssistanceGroup> AssistanceGroups { get; set; }
        public DbSet<Assistance> Assistances { get; set; }
        public DbSet<AssistanceQuestionnaire> AssistanceQuestionnaires { get; set; }
        public DbSet<Bank> Banks { get; set; }
        public DbSet<BankCard> BankCards { get; set; }
        public DbSet<Banner> Banners { get; set; }
        public DbSet<BaseDetail> BaseDetails { get; set; }
        public DbSet<Brand> Brands { get; set; }
        public DbSet<Cargo> Cargoes { get; set; }
        public DbSet<Cart> Carts { get; set; }
        public DbSet<CartItem> CartItems { get; set; }
        public DbSet<CartStore> CartStores { get; set; }
        public DbSet<Category> Categories { get; set; }
        public DbSet<City> Cities { get; set; }
        public DbSet<ClubReward> ClubRewards { get; set; }
        public DbSet<ClubPointAccount> ClubPointAccounts { get; set; }
        public DbSet<ClubOrderPointSnapshot> ClubOrderPointSnapshots { get; set; }
        public DbSet<ClubLoyaltySettings> ClubLoyaltySettings { get; set; }
        public DbSet<ClubPointRule> ClubPointRules { get; set; }
        public DbSet<ClubPointTransaction> ClubPointTransactions { get; set; }
        public DbSet<ClubRewardTemplate> ClubRewardTemplates { get; set; }
        public DbSet<ClubRewardTarget> ClubRewardTargets { get; set; }
        public DbSet<ClubRewardPetType> ClubRewardPetTypes { get; set; }
        public DbSet<ClubRewardOffer> ClubRewardOffers { get; set; }
        public DbSet<ClubRewardRedemption> ClubRewardRedemptions { get; set; }
        public DbSet<ClubCoupon> ClubCoupons { get; set; }
        public DbSet<ClubFreeDeliveryBenefit> ClubFreeDeliveryBenefits { get; set; }
        public DbSet<ClubPromotionalWalletCredit> ClubPromotionalWalletCredits { get; set; }
        public DbSet<ClubPromotionalCreditUsage> ClubPromotionalCreditUsages { get; set; }
        public DbSet<ClubRewardPastilAITarget> ClubRewardPastilAITargets { get; set; }
        public DbSet<ClubRewardCostTransaction> ClubRewardCostTransactions { get; set; }
        public DbSet<Code> Codes { get; set; }
        public DbSet<CodeGroup> CodeGroups { get; set; }
        public DbSet<Comment> Comments { get; set; }
        public DbSet<CommentLike> CommentLikes { get; set; }
        public DbSet<ReserveInvoice> ReserveInvoices { get; set; }
        public DbSet<ReserveExtraPackage> ReserveExtraPackages { get; set; }
        public DbSet<ReserveExtraPackageItem> ReserveExtraPackageItems { get; set; }
        public DbSet<ReservePackageAdjustment> ReservePackageAdjustments { get; set; }
        public DbSet<ClinicReserveMessage> ClinicReserveMessages { get; set; }
        public DbSet<CoachReserveMessage> CoachReserveMessages { get; set; }
        public DbSet<ClinicReserveMessageAttachment> ClinicReserveMessageAttachments { get; set; }
        public DbSet<CoachReserveMessageAttachment> CoachReserveMessageAttachments { get; set; }
        public DbSet<ClinicReserveMessageReaction> ClinicReserveMessageReactions { get; set; }
        public DbSet<CoachReserveMessageReaction> CoachReserveMessageReactions { get; set; }
        public DbSet<OnlineSession> OnlineSessions { get; set; }
        public DbSet<OnlineSessionMessage> OnlineSessionMessages { get; set; }
        public DbSet<ConsultationPackage> ConsultationPackages { get; set; }
        public DbSet<ConsultationPurchase> ConsultationPurchases { get; set; }
        public DbSet<ConsultationChatTransfer> ConsultationChatTransfers { get; set; }
        public DbSet<ConsultationPurchasePet> ConsultationPurchasePets { get; set; }
        public DbSet<ConsultationAvailability> ConsultationAvailabilities { get; set; }
        public DbSet<PetMicrochipRequest> PetMicrochipRequests { get; set; }
        public DbSet<Provider> Providers { get; set; }
        public DbSet<ProviderOnboardingApplication> ProviderOnboardingApplications { get; set; }
        public DbSet<ProviderOnboardingDocument> ProviderOnboardingDocuments { get; set; }
        public DbSet<ProviderOnboardingEvent> ProviderOnboardingEvents { get; set; }
        public DbSet<ProviderRole> ProviderRoles { get; set; }
        public DbSet<ProviderRoleAssignment> ProviderRoleAssignments { get; set; }
        public DbSet<ProviderUser> ProviderUsers { get; set; }
        public DbSet<ProviderUserRole> ProviderUserRoles { get; set; }
        public DbSet<ProviderUserRolePermission> ProviderUserRolePermissions { get; set; }
        public DbSet<SubscriptionPlan> SubscriptionPlans { get; set; }
        public DbSet<ProviderSubscription> ProviderSubscriptions { get; set; }
        public DbSet<AssistanceExpertise> AssistanceExpertises { get; set; }
        public DbSet<ContactUs> ContactUses { get; set; }
        public DbSet<ContactUsGroup> ContactUsGroups { get; set; }
        public DbSet<ContactUsItem> ContactUsItems { get; set; }
        public DbSet<Country> Countries { get; set; }
        public DbSet<Delivery> Deliveries { get; set; }
        public DbSet<ShippingQuote> ShippingQuotes { get; set; }
        public DbSet<ShippingSlot> ShippingSlots { get; set; }
        public DbSet<StoreWorkingHour> StoreWorkingHours { get; set; }
        public DbSet<StoreClosedDate> StoreClosedDates { get; set; }
        public DbSet<Shipment> Shipments { get; set; }
        public DbSet<ShipmentEvent> ShipmentEvents { get; set; }
        public DbSet<DeliveryDistance> DeliveryDistances { get; set; }
        public DbSet<Detail> Details { get; set; }
        public DbSet<Discount> Discounts { get; set; }
        public DbSet<DiscountGroup> DiscountGroups { get; set; }
        public DbSet<DiscussionAnswer> DiscussionAnswers { get; set; }
        public DbSet<DiscussionAnswerLike> DiscussionAnswerLikes { get; set; }
        public DbSet<DiscussionQuestion> DiscussionQuestions { get; set; }
        public DbSet<PastilAiPlan> PastilAiPlans { get; set; }
        public DbSet<PastilAiSubscription> PastilAiSubscriptions { get; set; }
        public DbSet<PastilAiConversation> PastilAiConversations { get; set; }
        public DbSet<PastilAiMessage> PastilAiMessages { get; set; }
        public DbSet<PastilAiAttachment> PastilAiAttachments { get; set; }
        public DbSet<PastilAiProviderAttempt> PastilAiProviderAttempts { get; set; }
        public DbSet<PastilAiDailyUsage> PastilAiDailyUsages { get; set; }
        public DbSet<Driver> Drivers { get; set; }
        public DbSet<DriverUser> DriverUsers { get; set; }
        public DbSet<Email> Emails { get; set; }
        public DbSet<EmailAddress> EmailAddresses { get; set; }
        public DbSet<EmailHost> EmailHosts { get; set; }
        public DbSet<EmailSetting> EmailSettings { get; set; }
        public DbSet<Feature> Features { get; set; }
        public DbSet<Expertise> Expertises { get; set; }
        public DbSet<FeatureItem> FeatureItems { get; set; }
        public DbSet<File> Files { get; set; }
        public DbSet<Gallery> Galleries { get; set; }
        public DbSet<GalleryItem> GalleryItems { get; set; }
        public DbSet<Hashtag> Hashtags { get; set; }
        public DbSet<MapKey> MapKeys { get; set; }
        public DbSet<MissingProduct> MissingProducts { get; set; }
        public DbSet<MissingProductPicture> MissingProductPictures { get; set; }
        public DbSet<ProductImageSuggestion> ProductImageSuggestions { get; set; }
        public DbSet<Merchant> Merchants { get; set; }
        public DbSet<MessageType> MessageTypes { get; set; }
        public DbSet<Neighborhood> Neighborhoods { get; set; }
        public DbSet<Newsletter> Newsletters { get; set; }
        public DbSet<Notice> Notices { get; set; }
        public DbSet<NoticeRead> NoticeReads { get; set; }
        public DbSet<NoticeType> NoticeTypes { get; set; }
        public DbSet<NotifyMessage> NotifyMessages { get; set; }
        public DbSet<OtpVerify> OtpVerifies { get; set; }
        public DbSet<Pansion> Pansions { get; set; }
        public DbSet<PansionComment> PansionComments { get; set; }
        public DbSet<PansionPet> PansionPets { get; set; }
        public DbSet<PansionPicture> PansionPictures { get; set; }
        public DbSet<Groomer> Groomers { get; set; }
        public DbSet<GroomerUser> GroomerUsers { get; set; }
        public DbSet<GroomerService> GroomerServices { get; set; }
        public DbSet<GroomerServicePackage> GroomerServicePackages { get; set; }
        public DbSet<GroomerServicePackagePicture> GroomerServicePackagePictures { get; set; }
        public DbSet<GroomerServiceUser> GroomerServiceUsers { get; set; }
        public DbSet<GroomerTime> GroomerTimes { get; set; }
        public DbSet<GroomerZone> GroomerZones { get; set; }
        public DbSet<GroomerPet> GroomerPets { get; set; }
        public DbSet<GroomerPicture> GroomerPictures { get; set; }
        public DbSet<GroomerComment> GroomerComments { get; set; }
        public DbSet<GroomerReserve> GroomerReserves { get; set; }
        public DbSet<GroomerReserveItem> GroomerReserveItems { get; set; }
        public DbSet<SettlementGroomer> SettlementGroomers { get; set; }
        public DbSet<GroomerPortfolioPost> GroomerPortfolioPosts { get; set; }
        public DbSet<GroomerPortfolioPicture> GroomerPortfolioPictures { get; set; }
        public DbSet<GroomerPortfolioLike> GroomerPortfolioLikes { get; set; }
        public DbSet<GroomerPortfolioComment> GroomerPortfolioComments { get; set; }
        public DbSet<Clinic> Clinics { get; set; }
        public DbSet<Coach> Coaches { get; set; }
        public DbSet<IdempotencyRecord> IdempotencyRecords { get; set; }
        public DbSet<UserActivityEvent> UserActivityEvents { get; set; }
        public DbSet<ClinicType> ClinicTypes { get; set; }
        public DbSet<ClinicUser> ClinicUsers { get; set; }
        public DbSet<CoachUser> CoachUsers { get; set; }
        public DbSet<ClinicService> ClinicServices { get; set; }
        public DbSet<CoachService> CoachServices { get; set; }
        public DbSet<ClinicServicePackage> ClinicServicePackages { get; set; }
        public DbSet<CoachServicePackage> CoachServicePackages { get; set; }
        public DbSet<ClinicServicePackageType> ClinicServicePackageTypes { get; set; }
        public DbSet<CoachServicePackageType> CoachServicePackageTypes { get; set; }
        public DbSet<ClinicServicePackagePicture> ClinicServicePackagePictures { get; set; }
        public DbSet<CoachServicePackagePicture> CoachServicePackagePictures { get; set; }
        public DbSet<ClinicServiceUser> ClinicServiceUsers { get; set; }
        public DbSet<CoachServiceUser> CoachServiceUsers { get; set; }
        public DbSet<ClinicTime> ClinicTimes { get; set; }
        public DbSet<CoachTime> CoachTimes { get; set; }
        public DbSet<ClinicZone> ClinicZones { get; set; }
        public DbSet<CoachZone> CoachZones { get; set; }
        public DbSet<ClinicPet> ClinicPets { get; set; }
        public DbSet<CoachPet> CoachPets { get; set; }
        public DbSet<ClinicPicture> ClinicPictures { get; set; }
        public DbSet<CoachPicture> CoachPictures { get; set; }
        public DbSet<ClinicComment> ClinicComments { get; set; }
        public DbSet<CoachComment> CoachComments { get; set; }
        public DbSet<ClinicReserve> ClinicReserves { get; set; }
        public DbSet<CoachReserve> CoachReserves { get; set; }
        public DbSet<CoachReserveItem> CoachReserveItems { get; set; }
        public DbSet<ClinicReserveItem> ClinicReserveItems { get; set; }
        public DbSet<SettlementClinic> SettlementClinics { get; set; }
        public DbSet<SettlementCoach> SettlementCoaches { get; set; }
        public DbSet<SettlementConsultation> SettlementConsultations { get; set; }
        public DbSet<PansionReserve> PansionReserves { get; set; }
        public DbSet<PetResanService> PetResanServices { get; set; }
        public DbSet<PetResanServiceSchedule> PetResanServiceSchedules { get; set; }
        public DbSet<Entities.Entities.PetResanServiceField.PetResanServicePet> PetResanServicePets { get; set; }
        public DbSet<School> Schools { get; set; }
        public DbSet<SchoolComment> SchoolComments { get; set; }
        public DbSet<SchoolCourse> SchoolCourses { get; set; }
        public DbSet<SchoolCourseSession> SchoolCourseSessions { get; set; }
        public DbSet<SchoolCourseVideo> SchoolCourseVideos { get; set; }
        public DbSet<SchoolPicture> SchoolPictures { get; set; }
        public DbSet<SchoolCoursePet> SchoolCoursePets { get; set; }
        public DbSet<Entities.Entities.ClinicField.ClinicUserExpertise> ClinicUserExpertises { get; set; }
        public DbSet<Entities.Entities.CoachField.CoachUserExpertise> CoachUserExpertises { get; set; }
        public DbSet<Entities.Entities.GroomerField.GroomerUserExpertise> GroomerUserExpertises { get; set; }
        public DbSet<SchoolCourseWaitlist> SchoolCourseWaitlists { get; set; }
        public DbSet<SchoolAttendance> SchoolAttendances { get; set; }
        public DbSet<SchoolCourseSkill> SchoolCourseSkills { get; set; }
        public DbSet<SchoolProgress> SchoolProgresses { get; set; }
        public DbSet<SchoolCertificate> SchoolCertificates { get; set; }
        public DbSet<SchoolCourseInstructor> SchoolCourseInstructors { get; set; }
        public DbSet<SchoolCourseLiveSession> SchoolCourseLiveSessions { get; set; }
        public DbSet<SchoolLiveComment> SchoolLiveComments { get; set; }
        public DbSet<Entities.Entities.PrescriptionField.OnlinePrescription> OnlinePrescriptions { get; set; }
        public DbSet<Entities.Entities.PrescriptionField.OnlinePrescriptionPicture> OnlinePrescriptionPictures { get; set; }
        public DbSet<SchoolReserve> SchoolReserves { get; set; }
        public DbSet<Park> Parks { get; set; }
        public DbSet<ParkPicture> ParkPictures { get; set; }
        public DbSet<PastilMatch> PastilMatches { get; set; }
        public DbSet<PastilMatchBlock> PastilMatchBlocks { get; set; }
        public DbSet<PastilMatchMessage> PastilMatchMessages { get; set; }
        public DbSet<PastilMatchMessageAttachment> PastilMatchMessageAttachments { get; set; }
        public DbSet<PastilMatchMessageReaction> PastilMatchMessageReactions { get; set; }
        public DbSet<PastilMatchProfile> PastilMatchProfiles { get; set; }
        public DbSet<PastilMatchProfileGoal> PastilMatchProfileGoals { get; set; }
        public DbSet<PastilMatchProfileLike> PastilMatchProfileLikes { get; set; }
        public DbSet<PastilMatchReport> PastilMatchReports { get; set; }
        public DbSet<PastilMatchReportReason> PastilMatchReportReasons { get; set; }
        public DbSet<PastilMatchRequest> PastilMatchRequests { get; set; }
        public DbSet<Payment> Payments { get; set; }
        public DbSet<Permission> Permissions { get; set; }
        public DbSet<Pet> Pets { get; set; }
        public DbSet<PetBreed> PetBreeds { get; set; }
        public DbSet<PetBreedCharacteristic> PetBreedCharacteristics { get; set; }
        public DbSet<PetTag> PetTags { get; set; }
        public DbSet<Picture> Pictures { get; set; }
        public DbSet<Post> Posts { get; set; }
        public DbSet<PostComment> PostComments { get; set; }
        public DbSet<PostFile> PostFiles { get; set; }
        public DbSet<PostPicture> PostPictures { get; set; }
        public DbSet<PriceCalculation> PriceCalculations { get; set; }
        public DbSet<Product> Products { get; set; }
        public DbSet<ProductComment> ProductComments { get; set; }
        public DbSet<ProductFeatureValue> ProductFeatureValues { get; set; }
        public DbSet<ProductFile> ProductFiles { get; set; }
        public DbSet<ProductItem> ProductItems { get; set; }
        public DbSet<ProductLike> ProductLikes { get; set; }
        public DbSet<ProductStockAlert> ProductStockAlerts { get; set; }
        public DbSet<ProductOrder> ProductOrders { get; set; }
        public DbSet<ProductOrderItem> ProductOrderItems { get; set; }
        public DbSet<ProductOrderStore> ProductOrderStores { get; set; }
        public DbSet<ProductPicture> ProductPictures { get; set; }
        public DbSet<ProductRelate> ProductRelates { get; set; }
        public DbSet<ProductReport> ProductReports { get; set; }
        public DbSet<PushMessage> PushMessages { get; set; }
        public DbSet<PushNotification> PushNotifications { get; set; }
        public DbSet<PushPattern> PushPatterns { get; set; }
        public DbSet<PushSetting> PushSettings { get; set; }
        public DbSet<PushSubscription> PushSubscriptions { get; set; }
        public DbSet<PushType> PushTypes { get; set; }
        public DbSet<Question> Questions { get; set; }
        public DbSet<Rebate> Rebate { get; set; }
        public DbSet<Reminder> Reminders { get; set; }
        public DbSet<Memory> Memories { get; set; }
        public DbSet<ReminderCycle> ReminderCycles { get; set; }
        public DbSet<ReminderType> ReminderTypes { get; set; }
        public DbSet<Role> Roles { get; set; }
        public DbSet<ScoreTransaction> ScoreTransactions { get; set; }
        public DbSet<Settlement> Settlements { get; set; }
        public DbSet<SettlementReservation> SettlementReservations { get; set; }
        public DbSet<SettlementStore> SettlementStores { get; set; }
        public DbSet<Sms> Smses { get; set; }
        public DbSet<SmsNumber> SmsNumbers { get; set; }
        public DbSet<SmsProvider> SmsProviders { get; set; }
        public DbSet<SmsSetting> SmsSettings { get; set; }
        public DbSet<State> States { get; set; }
        public DbSet<StaticPage> StaticPages { get; set; }
        public DbSet<Store> Stores { get; set; }
        public DbSet<SearchQueryLog> SearchQueryLogs { get; set; }
        public DbSet<StoreComment> StoreComments { get; set; }
        public DbSet<StoryGroup> StoryGroups { get; set; }
        public DbSet<StoryItem> StoryItems { get; set; }
        public DbSet<StoryUserLike> StoryUserLikes { get; set; }
        public DbSet<Ticket> Tickets { get; set; }
        public DbSet<TicketItem> TicketItems { get; set; }
        public DbSet<Trip> Trips { get; set; }
        public DbSet<TripAddress> TripAddresses { get; set; }
        public DbSet<TripOption> TripOptions { get; set; }
        public DbSet<TripStop> TripStops { get; set; }
        public DbSet<TripPet> TripPets { get; set; }
        public DbSet<TripDriverExclusion> TripDriverExclusions { get; set; }
        public DbSet<User> Users { get; set; }
        public DbSet<UserCurrentLocation> UserCurrentLocations { get; set; }
        public DbSet<UserBankCard> UserBankCards { get; set; }
        public DbSet<UserCategory> UserCategories { get; set; }
        public DbSet<UserPet> UserPets { get; set; }
        public DbSet<UserMemory> UserMemories { get; set; }
        public DbSet<UserPetPicture> UserPetPictures { get; set; }
        public DbSet<UserPetRecord> UserPetRecords { get; set; }
        public DbSet<UserProduct> UserProducts { get; set; }
        public DbSet<UserRebate> UserRebates { get; set; }
        public DbSet<UserToken> UserTokens { get; set; }
        public DbSet<UsedInstallationProof> UsedInstallationProofs { get; set; }
        public DbSet<Variety> Varieties { get; set; }
        public DbSet<VarietyItem> VarietyItems { get; set; }
        public DbSet<Wallet> Wallets { get; set; }
        public DbSet<WeekDay> WeekDays { get; set; }


        public IDbContextTransaction CurrentTransaction => base.Database.CurrentTransaction;


        public IDbContextTransaction BeginTransaction()
        {
            return base.Database.BeginTransaction();
        }

        public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
        {
            return base.Database.BeginTransactionAsync(cancellationToken);
        }

        public void CommitTransaction()
        {
            base.Database.CommitTransaction();
        }

        public Task CommitTransactionAsync(CancellationToken cancellationToken = default)
        {
            return base.Database.CommitTransactionAsync(cancellationToken);
        }


        public void RollbackTransaction()
        {
            base.Database.RollbackTransaction();
        }

        public Task RollbackTransactionAsync(CancellationToken cancellationToken = default)
        {
            return base.Database.RollbackTransactionAsync(cancellationToken);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            TransferSettlementMapping.Configure(modelBuilder);
            modelBuilder.Entity<ReservationAutomationSetting>(entity =>
            {
                entity.ToTable("ReservationAutomationSettings");
                entity.Property(x => x.Enabled).HasDefaultValue(false);
            });
            modelBuilder.Entity<ReservationAutomationRule>(entity =>
            {
                entity.ToTable("ReservationAutomationRules");
                entity.Property(x => x.Service).HasMaxLength(20).IsRequired();
                entity.Property(x => x.Scenario).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => new { x.Service, x.Scenario }).IsUnique();
            });
            modelBuilder.Entity<ReservationAutomationFact>(entity =>
            {
                entity.ToTable("ReservationAutomationFacts");
                entity.Property(x => x.Kind).HasMaxLength(20).IsRequired();
                entity.Property(x => x.Revision).HasMaxLength(200).IsRequired();
                entity.HasIndex(x => new { x.Kind, x.ReserveId, x.Revision }).IsUnique();
                entity.HasIndex(x => x.UpdatedAt);
            });
            modelBuilder.Entity<ReservationAutomationCase>(entity =>
            {
                entity.ToTable("ReservationAutomationCases");
                entity.Property(x => x.Kind).HasMaxLength(20).IsRequired();
                entity.Property(x => x.Revision).HasMaxLength(200).IsRequired();
                entity.Property(x => x.Scenario).HasMaxLength(40).IsRequired();
                entity.HasIndex(x => new { x.Kind, x.ReserveId, x.Revision, x.Scenario }).IsUnique();
                entity.HasIndex(x => new { x.ClosedAt, x.LastSeenAt });
                entity.HasIndex(x => new { x.PrimaryAdminId, x.ClosedAt });
            });
            modelBuilder.Entity<ReservationAutomationDelivery>(entity =>
            {
                entity.ToTable("ReservationAutomationDeliveries");
                entity.Property(x => x.Channel).HasMaxLength(8).IsRequired();
                entity.Property(x => x.Label).HasMaxLength(160).IsRequired();
                entity.Property(x => x.Error).HasMaxLength(2000);
                entity.HasIndex(x => new { x.CaseId, x.Stage, x.UserId, x.Channel }).IsUnique();
                entity.HasIndex(x => x.SmsId).IsUnique().HasFilter("[SmsId] IS NOT NULL");
                entity.HasIndex(x => x.PushNotificationId).IsUnique().HasFilter("[PushNotificationId] IS NOT NULL");
                entity.HasIndex(x => new { x.CompletedAt, x.AttemptedAt, x.CreatedAt });
                entity.HasOne<ReservationAutomationCase>().WithMany().HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<VenueChangeLog>(entity =>
            {
                entity.ToTable("VenueChangeLogs");
                entity.Property(x => x.ActorName).HasMaxLength(200);
                entity.Property(x => x.ScopeKind).IsRequired().HasMaxLength(16);
                entity.Property(x => x.Action).IsRequired().HasMaxLength(32);
                entity.Property(x => x.EntityType).IsRequired().HasMaxLength(160);
                entity.Property(x => x.EntityId).HasMaxLength(200);
                entity.Property(x => x.ChangesJson).IsRequired();
                entity.Property(x => x.Source).IsRequired().HasMaxLength(40);
                entity.HasIndex(x => new { x.ScopeKind, x.ScopeId, x.OccurredAtUtc, x.Id });
            });
            modelBuilder.Entity<ReservationTransfer>(entity =>
            {
                entity.Property(x => x.Kind).IsRequired().HasMaxLength(16);
                entity.Property(x => x.Reason).IsRequired().HasMaxLength(2000);
                entity.Property(x => x.PreviewToken).IsRequired().HasMaxLength(64);
                entity.Property(x => x.SourceJson).IsRequired();
                entity.Property(x => x.DestinationJson).IsRequired();
                entity.Property(x => x.PreviewJson).IsRequired();
                entity.HasIndex(x => new { x.Kind, x.ReserveId, x.Id });
                entity.HasIndex(x => x.PreviewToken).IsUnique();
            });
            modelBuilder.Entity<ReservationTimeChange>(entity =>
            {
                entity.Property(x => x.Kind).IsRequired().HasMaxLength(16);
                entity.Property(x => x.Status).IsRequired().HasMaxLength(16);
                entity.Property(x => x.Reason).HasMaxLength(200);
                entity.HasIndex(x => new { x.Kind, x.ReserveId, x.RequestedAt });
                entity.HasIndex(x => new { x.Kind, x.ReserveId }).IsUnique().HasFilter("[Status] = N'pending'");

            });
            modelBuilder.Entity<SchoolReserve>().Property(r => r.OwnerDecision).HasDefaultValue(0);
            modelBuilder.Entity<ReservationCancellationRequest>(entity =>
            {
                entity.Property(r => r.Kind).IsRequired().HasMaxLength(16);
                entity.Property(r => r.Status).IsRequired().HasMaxLength(16);
                entity.Property(r => r.Reason).IsRequired().HasMaxLength(1000);
                entity.Property(r => r.DecisionReason).HasMaxLength(2000);
                entity.HasIndex(r => new { r.Kind, r.ReserveId }).IsUnique().HasFilter("[Status] = N'pending'");
                entity.HasIndex(r => new { r.Kind, r.ReserveId, r.Id });
                entity.HasIndex(r => new { r.Status, r.CreatedAt });
            });
            modelBuilder.Entity<ReservationNoShow>(entity =>
            {
                entity.ToTable("ReservationNoShows");
                entity.HasKey(r => new { r.Kind, r.ReserveId });
                entity.Property(r => r.Kind).HasMaxLength(16);
                entity.Property(r => r.Reason).IsRequired().HasMaxLength(1000);
                entity.HasIndex(r => r.ReserveCreatedAt);
            });
            modelBuilder.Entity<ReservationRefundRequest>(entity =>
            {
                entity.Property(x => x.Kind).IsRequired().HasMaxLength(16);
                entity.Property(x => x.SourceKey).IsRequired().HasMaxLength(450);
                entity.Property(x => x.Reason).HasMaxLength(2000);
                entity.Property(x => x.Status).IsRequired().HasMaxLength(16);
                entity.Property(x => x.DecisionNote).HasMaxLength(2000);
                entity.HasIndex(x => x.SourceKey).IsUnique();
                entity.HasIndex(x => new { x.Kind, x.ReserveId, x.CreatedAt });
                entity.HasIndex(x => new { x.Status, x.NoticeNotifiedAt });
            });
            modelBuilder.Entity<ReserveExtraPackage>(e =>
            {
                e.Property(x => x.Kind).HasMaxLength(20).IsRequired();
                e.Property(x => x.Name).HasMaxLength(300).IsRequired();
                e.HasIndex(x => new { x.Kind, x.VenueId });
            });
            modelBuilder.Entity<ReserveExtraPackageItem>(e =>
            {
                e.Property(x => x.Kind).HasMaxLength(20).IsRequired();
                e.Property(x => x.Name).HasMaxLength(300).IsRequired();
                e.Property(x => x.RemovalReason).HasMaxLength(1000);
                e.HasIndex(x => new { x.Kind, x.ReserveId });
            });
            modelBuilder.Entity<ReserveInvoice>(entity =>
            {
                entity.Property(x => x.InvoiceCurrency).HasMaxLength(3);
                entity.Property(x => x.Subtotal).HasPrecision(18, 2);
                entity.Property(x => x.TaxAmount).HasPrecision(18, 2);
                entity.Property(x => x.DiscountAmount).HasPrecision(18, 2);
                entity.Property(x => x.FinalAmount).HasPrecision(18, 2);
                entity.Property(x => x.TaxPercent).HasPrecision(9, 4);
                entity.Property(x => x.Kind).HasMaxLength(20).IsRequired();
                entity.Property(x => x.FileName).HasMaxLength(255).IsRequired();
                entity.Property(x => x.ContentType).HasMaxLength(120).IsRequired();
                entity.Property(x => x.Content).IsRequired();
                entity.HasIndex(x => new { x.Kind, x.ReserveId }).IsUnique();
            });
            modelBuilder.Entity<ReservePackageAdjustment>(entity =>
            {
                entity.Property(x => x.Kind).HasMaxLength(20).IsRequired();
                entity.Property(x => x.PackageName).HasMaxLength(300);
                entity.Property(x => x.Action).HasMaxLength(10).IsRequired();
                entity.Property(x => x.Reason).HasMaxLength(1000);
                entity.HasIndex(x => new { x.Kind, x.ReserveId, x.CreatedAt });
            });
            NotificationWorkflowModel.Configure(modelBuilder);
            modelBuilder.Entity<ClubOrderPointSnapshot>(entity =>
            {
                entity.Property(s => s.Id).HasMaxLength(220);
                entity.Property(s => s.SourceKey).HasMaxLength(200).IsRequired();
                entity.Property(s => s.Tier).HasMaxLength(10).IsRequired();
                entity.HasIndex(s => new { s.UserId, s.CompletedAtUtc });
                entity.HasIndex(s => new { s.Awarded, s.Reversed, s.AvailableAtUtc });
                entity.HasOne<Entities.Entities.Security.User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<ClubLoyaltySettings>().Property(s => s.Id).ValueGeneratedNever();
            modelBuilder.Entity<ClubLoyaltySettings>().Property(s => s.Version).IsConcurrencyToken();
            GroomerModelConfiguration.Apply(modelBuilder);
            ClinicModelConfiguration.Apply(modelBuilder);
            CoachModelConfiguration.Apply(modelBuilder);
            modelBuilder.Entity<IdempotencyRecord>(entity =>
            {
                entity.Property(item => item.Key).HasMaxLength(300).IsRequired();
                entity.HasIndex(item => item.Key).IsUnique();
                entity.HasIndex(item => item.ExpireDate);
            });
            modelBuilder.Entity<UserActivityEvent>(entity =>
            {
                entity.Property(item => item.Type).HasMaxLength(20).IsRequired();
                entity.Property(item => item.Screen).HasMaxLength(300);
                entity.Property(item => item.Target).HasMaxLength(200);
                entity.Property(item => item.Platform).HasMaxLength(20);
                entity.HasIndex(item => new { item.UserId, item.CreateDate });
            });
            modelBuilder.HasSequence<long>("PaymentCodeSequence");
            modelBuilder.HasSequence<long>("BusinessCodeSequence");

            // شماره کارت و شبا در دیتابیس رمزشده (AES-GCM) ذخیره می‌شوند؛ تبدیل در EF شفاف است و مقدار قدیمیِ بدون پیشوند هم خوانده می‌شود.


            // دو FK به Users روی یک جدول: بدون Restrict، SQL Server خطای multiple cascade paths می‌دهد.
            modelBuilder.Entity<Pansion>().ToTable(t => t.HasCheckConstraint("CK_Pansions_Owner", "[ProviderId] IS NOT NULL"));
            modelBuilder.Entity<School>().ToTable(t => t.HasCheckConstraint("CK_Schools_Owner", "[ProviderId] IS NOT NULL"));

            modelBuilder.Entity<StoryItem>(entity =>
            {
                entity.HasOne(item => item.Clinic).WithMany().HasForeignKey(item => item.ClinicId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Coach).WithMany().HasForeignKey(item => item.CoachId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Groomer).WithMany().HasForeignKey(item => item.GroomerId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Pansion).WithMany().HasForeignKey(item => item.PansionId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.School).WithMany().HasForeignKey(item => item.SchoolId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Store).WithMany().HasForeignKey(item => item.StoreId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Provider).WithMany().HasForeignKey(item => item.ProviderId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<OnlineSession>(entity =>
            {
                entity.HasOne(item => item.InitiatorUser).WithMany().HasForeignKey(item => item.InitiatorUserId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.TargetUser).WithMany().HasForeignKey(item => item.TargetUserId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(item => new { item.TargetUserId, item.EndDate });
                entity.HasIndex(item => new { item.InitiatorUserId, item.EndDate });
            });
            // پکیج/خرید مشاوره آنلاین (طراحی: Docs/ONLINE_CONSULTATION_PACKAGES_FA.md). همه‌ی FKها Restrict: سابقه‌ی مالی حذف نمی‌شود.
            modelBuilder.Entity<ConsultationPackage>(entity =>
            {

                entity.HasOne(item => item.Provider).WithMany().HasForeignKey(item => item.ProviderId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Clinic).WithMany().HasForeignKey(item => item.ClinicId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Coach).WithMany().HasForeignKey(item => item.CoachId).OnDelete(DeleteBehavior.Restrict);
                entity.ToTable(t => t.HasCheckConstraint("CK_ConsultationPackages_Owner", "(CASE WHEN [ProviderId] IS NULL THEN 0 ELSE 1 END) + (CASE WHEN [ClinicId] IS NULL THEN 0 ELSE 1 END) + (CASE WHEN [CoachId] IS NULL THEN 0 ELSE 1 END) = 1"));
                entity.Property(item => item.Name).HasMaxLength(100);
                entity.Property(item => item.Description).HasMaxLength(500);
                entity.HasOne(item => item.Picture).WithMany().HasForeignKey(item => item.PictureId).OnDelete(DeleteBehavior.Restrict);
                // هر کلینیک زیر هر کانال هر تعداد پکیج نام‌دار می‌تواند داشته باشد؛ فقط ایندکس جست‌وجو

                entity.HasIndex(item => new { item.ProviderId, item.ChannelId });
                entity.HasIndex(item => new { item.ClinicId, item.ChannelId });
                entity.HasIndex(item => new { item.CoachId, item.ChannelId });
            });
            modelBuilder.Entity<ConsultationPurchase>(entity =>
            {
                entity.Property(item => item.PurchaseCode).HasMaxLength(40);
                entity.Property(item => item.CancelReason).HasMaxLength(500);
                entity.Property(item => item.PackageName).HasMaxLength(100);
                entity.HasIndex(item => item.PurchaseCode).IsUnique().HasFilter("[PurchaseCode] IS NOT NULL");
                entity.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.AgentUser).WithMany().HasForeignKey(item => item.AgentUserId).OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(item => item.Provider).WithMany().HasForeignKey(item => item.ProviderId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Clinic).WithMany().HasForeignKey(item => item.ClinicId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Coach).WithMany().HasForeignKey(item => item.CoachId).OnDelete(DeleteBehavior.Restrict);
                entity.ToTable(t => t.HasCheckConstraint("CK_ConsultationPurchases_Owner", "(CASE WHEN [ProviderId] IS NULL THEN 0 ELSE 1 END) + (CASE WHEN [ClinicId] IS NULL THEN 0 ELSE 1 END) + (CASE WHEN [CoachId] IS NULL THEN 0 ELSE 1 END) = 1"));
                entity.HasOne(item => item.ConsultationPackage).WithMany().HasForeignKey(item => item.ConsultationPackageId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.OnlineSession).WithMany().HasForeignKey(item => item.OnlineSessionId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Rebate).WithMany().HasForeignKey(item => item.RebateId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(item => new { item.UserId, item.Status });

                entity.HasIndex(item => new { item.Status, item.StartDeadline });
                entity.HasIndex(item => new { item.Status, item.ExpireDate });
                // شمارش هم‌پوشانی اسلات‌های رزرو یک کلینیک

                entity.HasIndex(item => new { item.ProviderId, item.Status });
                entity.HasIndex(item => new { item.ClinicId, item.Status });
                entity.HasIndex(item => new { item.CoachId, item.Status });
                entity.HasIndex(item => new { item.ProviderId, item.ScheduledStart });
                entity.HasIndex(item => new { item.ClinicId, item.ScheduledStart });
                entity.HasIndex(item => new { item.CoachId, item.ScheduledStart });
            });
            modelBuilder.Entity<ConsultationChatTransfer>(entity =>
            {
                entity.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
                entity.HasIndex(x => new { x.ConsultationPurchaseId, x.Revision }).IsUnique();
                entity.HasOne<ConsultationPurchase>().WithMany().HasForeignKey(x => x.ConsultationPurchaseId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<SettlementConsultation>(entity =>
            {
                // هر خرید مشاوره فقط در یک تسویه پرداخت می‌شود.
                entity.HasIndex(item => item.ConsultationPurchaseId).IsUnique();
                entity.HasIndex(item => item.SettlementId);
                entity.HasOne(item => item.Settlement).WithMany().HasForeignKey(item => item.SettlementId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.ConsultationPurchase).WithMany().HasForeignKey(item => item.ConsultationPurchaseId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<PetMicrochipRequest>(entity =>
            {
                entity.Property(item => item.MicrochipCode).HasMaxLength(20);
                entity.Property(item => item.PublicToken).HasMaxLength(40);
                entity.Property(item => item.ClientIp).HasMaxLength(64);
                entity.Property(item => item.FullName).HasMaxLength(100);
                entity.Property(item => item.Mobile).HasMaxLength(20);
                entity.Property(item => item.Email).HasMaxLength(200);
                entity.Property(item => item.Message).HasMaxLength(1000);
                entity.Property(item => item.AdminNote).HasMaxLength(1000);
                entity.HasIndex(item => item.PublicToken).IsUnique();
                entity.HasIndex(item => new { item.Status, item.CreateDate });
                entity.HasIndex(item => item.MicrochipCode);
                entity.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.FoundUserPet).WithMany().HasForeignKey(item => item.FoundUserPetId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<ConsultationAvailability>(entity =>
            {

                entity.HasOne(item => item.Provider).WithMany().HasForeignKey(item => item.ProviderId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Clinic).WithMany().HasForeignKey(item => item.ClinicId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Coach).WithMany().HasForeignKey(item => item.CoachId).OnDelete(DeleteBehavior.Restrict);
                entity.ToTable(t => t.HasCheckConstraint("CK_ConsultationAvailabilities_Owner", "(CASE WHEN [ProviderId] IS NULL THEN 0 ELSE 1 END) + (CASE WHEN [ClinicId] IS NULL THEN 0 ELSE 1 END) + (CASE WHEN [CoachId] IS NULL THEN 0 ELSE 1 END) = 1"));

                entity.HasIndex(item => new { item.ProviderId, item.WeekDayId });
                entity.HasIndex(item => new { item.ClinicId, item.WeekDayId });
                entity.HasIndex(item => new { item.CoachId, item.WeekDayId });
            });
            modelBuilder.Entity<OnlineSessionMessage>(entity =>
            {
                entity.Property(item => item.Content).HasMaxLength(4000);
                entity.Property(item => item.ImageUrl).HasMaxLength(2048);
                entity.Property(item => item.ImageThumbnailUrl).HasMaxLength(2048);
                entity.HasOne(item => item.OnlineSession).WithMany(session => session.Messages).HasForeignKey(item => item.OnlineSessionId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(item => item.SenderUser).WithMany().HasForeignKey(item => item.SenderUserId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(item => new { item.OnlineSessionId, item.Id });
            });

            modelBuilder.Entity<UserBankCard>(entity =>
            {
                entity.Property(item => item.CardNumber).HasConversion(
                    value => SensitiveDataProtector.Protect(value),
                    value => SensitiveDataProtector.Unprotect(value));
                entity.Property(item => item.ShebaNumber).HasConversion(
                    value => SensitiveDataProtector.Protect(value),
                    value => SensitiveDataProtector.Unprotect(value));
                entity.Property(item => item.CardNumberHash).HasMaxLength(64);
                entity.HasIndex(item => item.CardNumberHash);
            });


            modelBuilder.Entity<PansionReserve>(entity =>
            {
                entity.Property(item => item.ReserveCode).HasMaxLength(40);
                entity.HasIndex(item => item.ReserveCode).IsUnique().HasFilter("[ReserveCode] IS NOT NULL");
            });
            modelBuilder.Entity<PansionComment>(entity =>
            {
                entity.HasIndex(item => item.PansionReserveId)
                    .IsUnique()
                    .HasFilter("[PansionReserveId] IS NOT NULL");
                entity.HasOne(item => item.PansionReserve)
                    .WithMany()
                    .HasForeignKey(item => item.PansionReserveId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<ProductStockAlert>(entity =>
            {
                entity.HasIndex(item => new { item.UserId, item.ProductId })
                    .IsUnique()
                    .HasFilter("[IsActive] = 1");
                entity.HasIndex(item => item.ProductId);
                entity.HasOne(item => item.User)
                    .WithMany()
                    .HasForeignKey(item => item.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Product)
                    .WithMany()
                    .HasForeignKey(item => item.ProductId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.NotifiedStore)
                    .WithMany()
                    .HasForeignKey(item => item.NotifiedStoreId)
                    .OnDelete(DeleteBehavior.SetNull);
            });
            modelBuilder.Entity<ProductOrder>(entity =>
            {
                entity.Property(item => item.OrderCode).HasMaxLength(40);
                entity.Property(item => item.UserReceiveNote).HasMaxLength(500);
                entity.HasIndex(item => item.OrderCode).IsUnique().HasFilter("[OrderCode] IS NOT NULL");
            });


            modelBuilder.Entity<Pansion>(entity =>
            {
                entity.Property(item => item.DailyCommissionPercent).HasPrecision(5, 2);
                entity.Property(item => item.HourlyCommissionPercent).HasPrecision(5, 2);
            });
            modelBuilder.Entity<Store>()
                .Property(item => item.CommissionPercent)
                .HasPrecision(5, 2);
            modelBuilder.Entity<SchoolCourse>(entity =>
            {
                entity.Property(item => item.CommissionPercent).HasPrecision(18, 2);
                entity.HasOne(item => item.PrerequisiteCourse).WithMany().HasForeignKey(item => item.PrerequisiteCourseId).OnDelete(DeleteBehavior.Restrict);
            });
            // نقش/تخصص اعضای تیم کلینیک/مربی/آرایشگاه (۲۰۲۶-۱۰-۲۸)
            modelBuilder.Entity<Entities.Entities.ClinicField.ClinicUserExpertise>(entity =>
            {
                entity.HasOne(i => i.ClinicUser).WithMany(u => u.Expertises).HasForeignKey(i => i.ClinicUserId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(i => i.Expertise).WithMany().HasForeignKey(i => i.ExpertiseId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(i => new { i.ClinicUserId, i.ExpertiseId }).IsUnique();
            });
            modelBuilder.Entity<Entities.Entities.ClinicField.ClinicUser>()
                .HasOne(u => u.Expertise).WithMany().HasForeignKey(u => u.ExpertiseId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Entities.Entities.CoachField.CoachUserExpertise>(entity =>
            {
                entity.HasOne(i => i.CoachUser).WithMany(u => u.Expertises).HasForeignKey(i => i.CoachUserId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(i => i.Expertise).WithMany().HasForeignKey(i => i.ExpertiseId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(i => new { i.CoachUserId, i.ExpertiseId }).IsUnique();
            });
            modelBuilder.Entity<Entities.Entities.CoachField.CoachUser>()
                .HasOne(u => u.Expertise).WithMany().HasForeignKey(u => u.ExpertiseId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Entities.Entities.GroomerField.GroomerUserExpertise>(entity =>
            {
                entity.HasOne(i => i.GroomerUser).WithMany(u => u.Expertises).HasForeignKey(i => i.GroomerUserId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(i => i.Expertise).WithMany().HasForeignKey(i => i.ExpertiseId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(i => new { i.GroomerUserId, i.ExpertiseId }).IsUnique();
            });
            modelBuilder.Entity<Entities.Entities.GroomerField.GroomerUser>()
                .HasOne(u => u.Expertise).WithMany().HasForeignKey(u => u.ExpertiseId).OnDelete(DeleteBehavior.Restrict);
            // ویژگی‌های تکمیلی مدرسه: همه Restrict تا مسیر حذف آبشاری چندگانه (دوره ← جلسه/ثبت‌نام) پیش نیاید
            modelBuilder.Entity<SchoolCourseWaitlist>(entity =>
            {
                entity.HasOne(i => i.SchoolCourse).WithMany().HasForeignKey(i => i.SchoolCourseId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(i => i.User).WithMany().HasForeignKey(i => i.UserId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(i => i.UserPet).WithMany().HasForeignKey(i => i.UserPetId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(i => new { i.SchoolCourseId, i.UserPetId }).IsUnique().HasFilter("[Deleted] = 0");
            });
            modelBuilder.Entity<SchoolAttendance>(entity =>
            {
                entity.HasOne(i => i.SchoolCourseSession).WithMany().HasForeignKey(i => i.SchoolCourseSessionId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(i => i.SchoolReserve).WithMany().HasForeignKey(i => i.SchoolReserveId).OnDelete(DeleteBehavior.Restrict);
                entity.Property(i => i.Note).HasMaxLength(500);
                entity.HasIndex(i => new { i.SchoolCourseSessionId, i.SchoolReserveId }).IsUnique();
            });
            modelBuilder.Entity<SchoolCourseSkill>(entity =>
            {
                entity.HasOne(i => i.SchoolCourse).WithMany(c => c.Skills).HasForeignKey(i => i.SchoolCourseId).OnDelete(DeleteBehavior.Restrict);
                entity.Property(i => i.Name).IsRequired().HasMaxLength(100);
            });
            modelBuilder.Entity<SchoolProgress>(entity =>
            {
                entity.HasOne(i => i.SchoolReserve).WithMany().HasForeignKey(i => i.SchoolReserveId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(i => i.SchoolCourseSkill).WithMany().HasForeignKey(i => i.SchoolCourseSkillId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(i => i.SchoolCourseSession).WithMany().HasForeignKey(i => i.SchoolCourseSessionId).OnDelete(DeleteBehavior.Restrict);
                entity.Property(i => i.Note).HasMaxLength(500);
            });
            modelBuilder.Entity<SchoolCertificate>(entity =>
            {
                entity.HasOne(i => i.SchoolReserve).WithMany().HasForeignKey(i => i.SchoolReserveId).OnDelete(DeleteBehavior.Restrict);
                entity.Property(i => i.Code).IsRequired().HasMaxLength(20);
                entity.HasIndex(i => i.Code).IsUnique();
                entity.HasIndex(i => i.SchoolReserveId).IsUnique();
            });
            modelBuilder.Entity<SchoolCourseInstructor>(entity =>
            {
                entity.HasOne(i => i.SchoolCourse).WithMany(c => c.Instructors).HasForeignKey(i => i.SchoolCourseId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(i => i.User).WithMany().HasForeignKey(i => i.UserId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(i => new { i.SchoolCourseId, i.UserId }).IsUnique().HasFilter("[Deleted] = 0");
            });
            modelBuilder.Entity<SchoolComment>()
                .HasOne(i => i.SchoolCourse).WithMany().HasForeignKey(i => i.SchoolCourseId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<ConsultationPackage>()
                .Property(item => item.CommissionPercent)
                .HasPrecision(5, 2);
            modelBuilder.Entity<ConsultationPurchasePet>(entity =>
            {
                entity.HasOne(item => item.ConsultationPurchase).WithMany(item => item.Pets).HasForeignKey(item => item.ConsultationPurchaseId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(item => item.UserPet).WithMany().HasForeignKey(item => item.UserPetId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(item => new { item.ConsultationPurchaseId, item.UserPetId }).IsUnique();
            });
            modelBuilder.Entity<ConsultationPurchase>()
                .Property(item => item.CommissionPercent)
                .HasPrecision(5, 2);

            modelBuilder.Entity<Store>(entity =>
            {
                entity.Property(item => item.ReferralCode)
                    .IsRequired()
                    .HasMaxLength(10);
                entity.HasIndex(item => item.ReferralCode)
                    .IsUnique();
            });
            modelBuilder.Entity<User>(entity =>
            {
                entity.Property(item => item.ReferralCode)
                    .HasMaxLength(10);
                entity.Property(item => item.UsedReferralCode)
                    .HasMaxLength(10);
                entity.Property(item => item.RegistrationReferralOtherText)
                    .HasMaxLength(User.ReferralOtherTextMaxLength);
                entity.HasIndex(item => item.ReferralCode)
                    .IsUnique()
                    .HasFilter("[ReferralCode] IS NOT NULL");
                entity.HasIndex(item => new
                {
                    item.RegistrationReferralSource,
                    item.ReferredByUserId,
                    item.ReferredByClinicId,
                    item.ReferredByStoreId
                });
                entity.HasOne<User>()
                    .WithMany()
                    .HasForeignKey(item => item.ReferredByUserId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.ReferredByClinic)
                    .WithMany()
                    .HasForeignKey(item => item.ReferredByClinicId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne<Groomer>().WithMany().HasForeignKey(item => item.ReferredByGroomerId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne<Coach>().WithMany().HasForeignKey(item => item.ReferredByCoachId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Store>()
                    .WithMany()
                    .HasForeignKey(item => item.ReferredByStoreId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<Driver>().Property(item => item.CommissionPercent).HasPrecision(5, 2);
            modelBuilder.Entity<Entities.Entities.PrescriptionField.OnlinePrescription>(entity =>
            {
                entity.Property(item => item.Text).HasMaxLength(4000);
                // برای هر رزرو / هر خرید مشاوره فقط یک نسخه‌ی فعال

                entity.HasIndex(item => item.ClinicReserveId).IsUnique().HasFilter("[ClinicReserveId] IS NOT NULL AND [Deleted] = 0");
                entity.HasIndex(item => item.ConsultationPurchaseId).IsUnique().HasFilter("[ConsultationPurchaseId] IS NOT NULL AND [Deleted] = 0");
                entity.HasOne(item => item.ClinicReserve).WithMany().HasForeignKey(item => item.ClinicReserveId).OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(item => item.ConsultationPurchase).WithMany().HasForeignKey(item => item.ConsultationPurchaseId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.AuthorUser).WithMany().HasForeignKey(item => item.AuthorUserId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<Entities.Entities.PrescriptionField.OnlinePrescriptionPicture>(entity =>
            {
                entity.HasOne(item => item.OnlinePrescription).WithMany(item => item.Pictures).HasForeignKey(item => item.OnlinePrescriptionId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(item => item.Picture).WithMany().HasForeignKey(item => item.PictureId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<Reminder>(entity =>
            {
                entity.Property(item => item.CustomText).HasMaxLength(500);
                entity.HasIndex(item => new
                {
                    item.UserPetId,
                    item.ReminderTypeId,
                    item.ReminderCycleId,
                    item.StartDate
                });
                // یکتا نیست: کاربر می‌تواند برای یک پت با همان نوع/چرخه/روز، یادآورهای متعدد (با متن/ساعت متفاوت) بسازد.
            });
            modelBuilder.Entity<PastilMatchMessage>()
                .HasOne(item => item.Park)
                .WithMany()
                .HasForeignKey(item => item.ParkId)
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<ReminderCycle>(entity =>
            {
                // Persistence به Application ارجاع ندارد؛ 3 = ReminderCycleUnitEnum.Month (چرخه‌های قدیمی همیشه ماهانه بودند)
                entity.Property(item => item.UnitId).HasDefaultValue(3);
                entity.ToTable(table =>
                {
                    table.HasCheckConstraint("CK_ReminderCycle_Cycle", "[Cycle] > 0");
                    table.HasCheckConstraint("CK_ReminderCycle_Unit", "[UnitId] IN (1, 2, 3)");
                });
            });
            modelBuilder.Entity<PushNotification>()
                .HasIndex(item => new
                {
                    item.IsSend,
                    item.Status,
                    item.NextAttemptDate,
                    item.SendDate
                });
            modelBuilder.Entity<ClubPointAccount>(entity =>
            {
                entity.ToTable(table =>
                {
                    table.HasCheckConstraint("CK_ClubPointAccount_AvailablePoint", "[AvailablePoint] >= 0");
                    table.HasCheckConstraint("CK_ClubPointAccount_DebtPoint", "[DebtPoint] >= 0");
                });
                entity.Property(item => item.RowVersion).IsRowVersion();
                entity.HasIndex(item => item.UserId).IsUnique();
                entity.HasOne(item => item.User)
                    .WithOne(item => item.ClubPointAccount)
                    .HasForeignKey<ClubPointAccount>(item => item.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ClubPointRule>(entity =>
            {
                entity.Property(item => item.Name).IsRequired().HasMaxLength(200);
                entity.Property(item => item.Description).HasMaxLength(1000);
                entity.HasIndex(item => item.EventType).IsUnique();
                entity.ToTable(table =>
                    table.HasCheckConstraint("CK_ClubPointRule_PointAmount", "[PointAmount] > 0"));
            });

            modelBuilder.Entity<ClubPointTransaction>(entity =>
            {
                entity.Property(item => item.Description).HasMaxLength(1000);
                entity.Property(item => item.IdempotencyKey).IsRequired().HasMaxLength(250);
                entity.HasIndex(item => item.IdempotencyKey).IsUnique();
                entity.HasIndex(item => new { item.UserId, item.CreateDate });
                entity.HasIndex(item => new { item.UserId, item.PointRuleId, item.CreateDate });
                entity.HasIndex(item => new { item.SourceType, item.SourceId });
                entity.HasOne(item => item.User)
                    .WithMany()
                    .HasForeignKey(item => item.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.PointAccount)
                    .WithMany(item => item.Transactions)
                    .HasForeignKey(item => item.PointAccountId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.PointRule)
                    .WithMany(item => item.Transactions)
                    .HasForeignKey(item => item.PointRuleId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.ParentTransaction)
                    .WithMany()
                    .HasForeignKey(item => item.ParentTransactionId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ClubRewardTemplate>(entity =>
            {
                entity.Property(item => item.Name).IsRequired().HasMaxLength(200);
                entity.Property(item => item.Title).IsRequired().HasMaxLength(250);
                entity.Property(item => item.ShortDescription).HasMaxLength(500);
                entity.Property(item => item.Description).HasMaxLength(4000);
                entity.Property(item => item.Terms).HasMaxLength(4000);
                entity.Property(item => item.BenefitValue).HasPrecision(18, 2);
                entity.Property(item => item.MaximumBenefitValue).HasPrecision(18, 2);
                entity.HasIndex(item => new { item.Active, item.StartDate, item.EndDate });
                entity.ToTable(table =>
                    table.HasCheckConstraint("CK_ClubRewardTemplate_PointCost", "[PointCost] >= 0"));
                entity.HasOne(item => item.Picture)
                    .WithMany()
                    .HasForeignKey(item => item.PictureId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<ClubRewardTarget>(entity =>
            {
                entity.HasIndex(item => new { item.RewardTemplateId, item.TargetType, item.TargetId })
                    .IsUnique()
                    .HasFilter(null);
                entity.HasOne(item => item.RewardTemplate)
                    .WithMany(item => item.Targets)
                    .HasForeignKey(item => item.RewardTemplateId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<ClubRewardPetType>(entity =>
            {
                entity.HasIndex(item => new { item.RewardTemplateId, item.PetTypeId }).IsUnique();
                entity.HasOne(item => item.RewardTemplate)
                    .WithMany(item => item.PetTypes)
                    .HasForeignKey(item => item.RewardTemplateId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(item => item.PetType)
                    .WithMany()
                    .HasForeignKey(item => item.PetTypeId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ClubRewardOffer>(entity =>
            {
                entity.Property(item => item.RowVersion).IsRowVersion();
                entity.Property(item => item.RejectReason).HasMaxLength(1000);
                entity.HasIndex(item => new { item.UserId, item.RewardTemplateId }).IsUnique();
                entity.HasIndex(item => new { item.UserId, item.Status, item.ExpiresAt });
                entity.HasIndex(item => new { item.RewardTemplateId, item.Status });
                entity.HasOne(item => item.User)
                    .WithMany()
                    .HasForeignKey(item => item.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.RewardTemplate)
                    .WithMany(item => item.Offers)
                    .HasForeignKey(item => item.RewardTemplateId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ClubRewardRedemption>(entity =>
            {
                entity.Property(item => item.IdempotencyKey).IsRequired().HasMaxLength(250);
                entity.HasIndex(item => item.IdempotencyKey).IsUnique();
                entity.HasIndex(item => item.RewardOfferId).IsUnique();
                entity.HasIndex(item => new { item.UserId, item.RedeemedDate });
                entity.HasOne(item => item.User)
                    .WithMany()
                    .HasForeignKey(item => item.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.RewardOffer)
                    .WithOne(item => item.Redemption)
                    .HasForeignKey<ClubRewardRedemption>(item => item.RewardOfferId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.RewardTemplate)
                    .WithMany()
                    .HasForeignKey(item => item.RewardTemplateId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.PointTransaction)
                    .WithMany()
                    .HasForeignKey(item => item.PointTransactionId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ClubCoupon>(entity =>
            {
                entity.Property(item => item.Code).IsRequired().HasMaxLength(80);
                entity.Property(item => item.OrderId).HasMaxLength(100);
                entity.HasIndex(item => item.Code).IsUnique();
                entity.HasIndex(item => item.RewardRedemptionId).IsUnique();
                entity.HasIndex(item => item.RebateId).IsUnique();
                entity.HasIndex(item => new { item.UserId, item.Used, item.ExpiresAt });
                entity.HasOne(item => item.RewardRedemption).WithMany()
                    .HasForeignKey(item => item.RewardRedemptionId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.User).WithMany()
                    .HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Rebate).WithOne(item => item.ClubCoupon)
                    .HasForeignKey<ClubCoupon>(item => item.RebateId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Payment).WithMany()
                    .HasForeignKey(item => item.PaymentId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ClubFreeDeliveryBenefit>(entity =>
            {
                entity.Property(item => item.MaximumDeliveryAmount).HasPrecision(18, 2);
                entity.Property(item => item.RowVersion).IsRowVersion();
                entity.HasIndex(item => item.RewardRedemptionId).IsUnique();
                entity.HasIndex(item => new { item.UserId, item.ExpiresAt, item.RemainingUsageCount });
                entity.HasOne(item => item.RewardRedemption).WithMany()
                    .HasForeignKey(item => item.RewardRedemptionId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.User).WithMany()
                    .HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Store).WithMany()
                    .HasForeignKey(item => item.StoreId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.City).WithMany()
                    .HasForeignKey(item => item.CityId).OnDelete(DeleteBehavior.Restrict);
                entity.ToTable(table => table.HasCheckConstraint(
                    "CK_ClubFreeDeliveryBenefit_RemainingUsageCount",
                    "[RemainingUsageCount] >= 0"));
            });

            modelBuilder.Entity<Cart>()
                .HasOne(item => item.ClubFreeDeliveryBenefit)
                .WithMany()
                .HasForeignKey(item => item.ClubFreeDeliveryBenefitId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ProductOrder>()
                .HasOne(item => item.ClubFreeDeliveryBenefit)
                .WithMany()
                .HasForeignKey(item => item.ClubFreeDeliveryBenefitId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ClubPromotionalWalletCredit>(entity =>
            {
                entity.Property(item => item.OriginalAmount).HasPrecision(18, 2);
                entity.Property(item => item.RemainingAmount).HasPrecision(18, 2);
                entity.Property(item => item.RowVersion).IsRowVersion();
                entity.HasIndex(item => item.RewardRedemptionId).IsUnique();
                entity.HasIndex(item => new { item.UserId, item.Status, item.ExpiresAt });
                entity.HasOne(item => item.RewardRedemption).WithMany()
                    .HasForeignKey(item => item.RewardRedemptionId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.User).WithMany()
                    .HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
                entity.ToTable(table =>
                {
                    table.HasCheckConstraint("CK_ClubPromotionalWalletCredit_OriginalAmount", "[OriginalAmount] > 0");
                    table.HasCheckConstraint("CK_ClubPromotionalWalletCredit_RemainingAmount", "[RemainingAmount] >= 0");
                });
            });

            modelBuilder.Entity<ClubPromotionalCreditUsage>(entity =>
            {
                entity.Property(item => item.Amount).HasPrecision(18, 2);
                entity.Property(item => item.ReferenceKey).IsRequired().HasMaxLength(200);
                entity.HasIndex(item => new { item.PromotionalCreditId, item.ReferenceKey }).IsUnique();
                entity.HasIndex(item => new { item.UserId, item.CreateDate });
                entity.HasOne(item => item.PromotionalCredit).WithMany()
                    .HasForeignKey(item => item.PromotionalCreditId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ClubRewardPastilAITarget>(entity =>
            {
                entity.HasIndex(item => item.RewardTemplateId).IsUnique();
                entity.HasOne(item => item.RewardTemplate).WithOne(item => item.PastilAITarget)
                    .HasForeignKey<ClubRewardPastilAITarget>(item => item.RewardTemplateId)
                    .OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(item => item.Plan).WithMany()
                    .HasForeignKey(item => item.PlanId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.TargetPlan).WithMany()
                    .HasForeignKey(item => item.TargetPlanId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ClubRewardCostTransaction>(entity =>
            {
                entity.Property(item => item.GrossValue).HasPrecision(18, 2);
                entity.Property(item => item.PastilFundedValue).HasPrecision(18, 2);
                entity.Property(item => item.OrderId).HasMaxLength(100);
                entity.HasIndex(item => new { item.RewardRedemptionId, item.CreateDate });
                entity.HasIndex(item => new { item.UserId, item.CreateDate });
                entity.HasOne(item => item.RewardRedemption).WithMany()
                    .HasForeignKey(item => item.RewardRedemptionId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.User).WithMany()
                    .HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.Payment).WithMany()
                    .HasForeignKey(item => item.PaymentId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Rebate>()
                .HasOne(item => item.ClubCoupon)
                .WithOne(item => item.Rebate)
                .HasForeignKey<ClubCoupon>(item => item.RebateId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Rebate>(entity =>
            {
                entity.Property(item => item.CodeValue).IsRequired().HasMaxLength(100);
                entity.HasIndex(item => item.CodeValue)
                    .IsUnique()
                    .HasFilter("[Deleted] = 0");
                entity.ToTable(table => table.HasCheckConstraint(
                    "CK_Rebate_FundingPercent",
                    "(SiteFundedPercent IS NULL AND ProviderFundedPercent IS NULL) OR " +
                    "(SiteFundedPercent IS NOT NULL AND ProviderFundedPercent IS NOT NULL AND " +
                    "SiteFundedPercent BETWEEN 0 AND 100 AND ProviderFundedPercent BETWEEN 0 AND 100 AND " +
                    "SiteFundedPercent + ProviderFundedPercent = 100)"));
            });

            modelBuilder.Entity<ClubReward>(entity =>
            {
                entity.HasOne(item => item.Rebate)
                    .WithMany()
                    .HasForeignKey(item => item.RebateId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<UserRebate>(entity =>
            {
                entity.HasIndex(item => new { item.UserId, item.RebateId }).IsUnique();
                entity.ToTable(table => table.HasCheckConstraint(
                    "CK_UserRebate_UsageCount",
                    "[UsageCount] >= 0"));
            });

            modelBuilder.Entity<PaymentLinkAttribution>(entity =>
            {
                entity.ToTable("PaymentLinkAttributions", table => table.HasCheckConstraint(
                    "CK_PaymentLinkAttributions_Vendor",
                    "[VendorId] > 0 AND [VendorKind] IN ('pansion','school','coach','groomer','clinic','store')"));
                entity.HasKey(row => row.PaymentId);
                entity.Property(row => row.PaymentId).ValueGeneratedNever();
                entity.Property(row => row.VendorKind).HasMaxLength(12).IsUnicode(false).IsRequired();
                entity.Property(row => row.CapturedAtUtc).HasColumnType("datetime2");
                entity.HasOne(row => row.Payment).WithMany().HasForeignKey(row => row.PaymentId)
                    .HasConstraintName("FK_PaymentLinkAttributions_Payments").OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(row => new { row.VendorKind, row.VendorId, row.LinkId });
            });
            modelBuilder.Entity<PaymentAnalyticsContext>(entity =>
            {
                entity.ToTable("PaymentAnalyticsContexts", table =>
                {
                    table.HasCheckConstraint("CK_PaymentAnalyticsContexts_Consent", "[Consent] IN (2,3)");
                    table.HasCheckConstraint("CK_PaymentAnalyticsContexts_Ids", "DATALENGTH([AnonymousId])=34 AND LEFT([AnonymousId],2)='a_' AND SUBSTRING([AnonymousId],3,32) NOT LIKE '%[^0-9a-f]%' AND SUBSTRING([AnonymousId],3,32)<>REPLICATE('0',32) AND DATALENGTH([SessionId])=34 AND LEFT([SessionId],2)='s_' AND SUBSTRING([SessionId],3,32) NOT LIKE '%[^0-9a-f]%' AND SUBSTRING([SessionId],3,32)<>REPLICATE('0',32)");
                    table.HasCheckConstraint("CK_PaymentAnalyticsContexts_Time", "[ObservedAtUtc]>=DATEADD(minute,-30,[CapturedAtUtc]) AND [ObservedAtUtc]<=DATEADD(second,60,[CapturedAtUtc])");
                });
                entity.HasKey(row => row.PaymentId);
                entity.Property(row => row.PaymentId).ValueGeneratedNever();
                entity.Property(row => row.AnonymousId).HasMaxLength(34).IsUnicode(false).UseCollation("Latin1_General_100_BIN2").IsRequired();
                entity.Property(row => row.SessionId).HasMaxLength(34).IsUnicode(false).UseCollation("Latin1_General_100_BIN2").IsRequired();
                entity.Property(row => row.ObservedAtUtc).HasColumnType("datetime2");
                entity.Property(row => row.CapturedAtUtc).HasColumnType("datetime2");
                entity.HasOne(row => row.Payment).WithMany().HasForeignKey(row => row.PaymentId)
                    .HasConstraintName("FK_PaymentAnalyticsContexts_Payments").OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(row => row.SessionId);
            });
            modelBuilder.Entity<Payment>(entity =>
            {
                entity.Property(item => item.PaymentCode).HasMaxLength(40);
                entity.Property(item => item.IdempotencyKey).HasMaxLength(36).IsUnicode(false);
                entity.Property(item => item.CallbackToken).HasMaxLength(64);
                entity.Property(item => item.ApprovedIp).HasMaxLength(64);
                entity.Property(item => item.PaymentUrl).HasMaxLength(2048);
                entity.HasIndex(item => item.PaymentCode)
                    .IsUnique()
                    .HasFilter("[PaymentCode] IS NOT NULL");
                entity.HasIndex(item => item.IdempotencyKey)
                    .IsUnique()
                    .HasFilter("[IdempotencyKey] IS NOT NULL");
                entity.HasIndex(item => item.CallbackToken)
                    .IsUnique()
                    .HasFilter("[CallbackToken] IS NOT NULL");
                entity.HasIndex(item => new { item.UserId, item.CallBackTypeLabel, item.CallBackId });
                entity.HasIndex(item => new { item.RebateId, item.UserId, item.CreateDate });
                entity.HasIndex(item => item.RefNumber)
                    .IsUnique()
                    .HasFilter("[RefNumber] IS NOT NULL AND [IsOnline] = 0 AND [IsSuccess] = 1");
                entity.ToTable(table =>
                {
                    table.HasCheckConstraint("CK_Payment_Amount", "[Amount] >= 0");
                    table.HasCheckConstraint("CK_Payment_GrossAmount", "[GrossAmount] >= 0");
                    table.HasCheckConstraint("CK_Payment_RebateAmount", "[RebateAmount] >= 0");
                    table.HasCheckConstraint("CK_Payment_WalletAmount", "[WalletAmount] >= 0");
                });
                entity.HasOne(item => item.Rebate).WithMany()
                    .HasForeignKey(item => item.RebateId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Wallet>(entity =>
            {
                entity.Property(item => item.TransactionCode)
                    .HasMaxLength(32);
                entity.HasIndex(item => item.TransactionCode)
                    .IsUnique()
                    .HasFilter("[TransactionCode] IS NOT NULL");
                entity.HasIndex(item => item.PaymentId)
                    .IsUnique()
                    .HasFilter("[PaymentId] IS NOT NULL");
                entity.HasIndex(item => item.ProductOrderId)
                    .IsUnique()
                    .HasFilter("[ProductOrderId] IS NOT NULL");

                entity.HasIndex(item => item.PansionReserveId)
                    .IsUnique()
                    .HasFilter("[PansionReserveId] IS NOT NULL");
                // برداشت کیف پول برای رزرو آرایشگاه: برای هر رزرو حداکثر یک ردیف (بازپرداخت‌ها GroomerReserveId ندارند)
                entity.HasOne(item => item.GroomerReserve).WithMany().HasForeignKey(item => item.GroomerReserveId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(item => item.GroomerReserveId)
                    .IsUnique()
                    .HasFilter("[GroomerReserveId] IS NOT NULL");
                // برداشت کیف پول برای رزرو کلینیک: برای هر رزرو حداکثر یک ردیف (بازپرداخت‌ها ClinicReserveId ندارند)
                entity.HasOne(item => item.ClinicReserve).WithMany().HasForeignKey(item => item.ClinicReserveId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(item => item.ClinicReserveId)
                    .IsUnique()
                    .HasFilter("[ClinicReserveId] IS NOT NULL");
                // برداشت کیف پول برای رزرو مربی: برای هر رزرو حداکثر یک ردیف (بازپرداخت‌ها CoachReserveId ندارند)
                entity.HasOne(item => item.CoachReserve).WithMany().HasForeignKey(item => item.CoachReserveId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(item => item.CoachReserveId)
                    .IsUnique()
                    .HasFilter("[CoachReserveId] IS NOT NULL");
                entity.HasIndex(item => item.TripId)
                    .IsUnique()
                    .HasFilter("[TripId] IS NOT NULL");
                entity.HasIndex(item => item.CargoId)
                    .IsUnique()
                    .HasFilter("[CargoId] IS NOT NULL");

                entity.HasIndex(item => item.PastilAiSubscriptionId)
                    .IsUnique()
                    .HasFilter("[PastilAiSubscriptionId] IS NOT NULL");
                // برداشت کیف پول برای خرید مشاوره: برای هر خرید حداکثر یک ردیف (بازپرداخت‌ها ConsultationPurchaseId ندارند)
                entity.HasOne(item => item.ConsultationPurchase).WithMany().HasForeignKey(item => item.ConsultationPurchaseId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(item => item.ConsultationPurchaseId)
                    .IsUnique()
                    .HasFilter("[ConsultationPurchaseId] IS NOT NULL");
                entity.ToTable(table => table.HasCheckConstraint(
                    "CK_Wallet_Amount",
                    "[Amount] >= 0"));
            });

            modelBuilder.Entity<PastilAiSubscription>()
                .HasOne(item => item.ClubRewardRedemption)
                .WithMany()
                .HasForeignKey(item => item.ClubRewardRedemptionId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Memory>(entity =>
            {
                entity.HasIndex(item => item.MemoryDate);
                entity.HasIndex(item => new { item.Deleted, item.MemoryDate });
                entity.HasOne(item => item.Picture)
                    .WithMany()
                    .HasForeignKey(item => item.PictureId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<UserMemory>(entity =>
            {
                entity.HasIndex(item => item.MemoryId).IsUnique();
                entity.HasIndex(item => new { item.UserId, item.Deleted });
                entity.HasIndex(item => new { item.UserPetId, item.Deleted });
                entity.HasOne(item => item.Memory)
                    .WithOne(item => item.UserMemory)
                    .HasForeignKey<UserMemory>(item => item.MemoryId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.User)
                    .WithMany()
                    .HasForeignKey(item => item.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(item => item.UserPet)
                    .WithMany()
                    .HasForeignKey(item => item.UserPetId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<SearchQueryLog>(entity =>
            {
                entity.HasIndex(item => item.NormalizedQuery);
                entity.HasIndex(item => item.CreateDateUtc);
                entity.HasIndex(item => new { item.Channel, item.CreateDateUtc });
            });

            modelBuilder.Entity<PastilMatchProfile>(entity =>
            {
                entity.Property(item => item.Username)
                    .HasMaxLength(32);

                // Usernames are unique among active profiles. Soft-deleted profiles
                // must not permanently reserve a handle.
                entity.HasIndex(item => item.Username)
                    .IsUnique()
                    .HasFilter("[Username] IS NOT NULL AND [Deleted] = 0");
            });

            var cascadeFKs = modelBuilder.Model.GetEntityTypes()
.SelectMany(t => t.GetForeignKeys())
.Where(fk => !fk.IsOwnership && fk.DeleteBehavior == DeleteBehavior.Cascade);

            foreach (var fk in cascadeFKs)
                fk.DeleteBehavior = DeleteBehavior.Restrict;


            modelBuilder.Entity<ProductOrder>()
    .Property(et => et.Id)
    .ValueGeneratedNever();
            modelBuilder.Entity<Category>().Navigation(e => e.Picture).AutoInclude();
            modelBuilder.Entity<Category>().Navigation(e => e.Icon).AutoInclude();
            modelBuilder.Entity<Brand>().Navigation(e => e.Picture).AutoInclude();
            modelBuilder.Entity<Brand>().Navigation(e => e.Icon).AutoInclude();
            modelBuilder.Entity<Product>().Navigation(e => e.Picture).AutoInclude();
            modelBuilder.Entity<Cart>().Navigation(e => e.Address).AutoInclude();
            modelBuilder.Entity<Address>().Navigation(e => e.City).AutoInclude();
            modelBuilder.Entity<City>().Navigation(e => e.State).AutoInclude();
            modelBuilder.Entity<Delivery>().Navigation(e => e.DeliveryType).AutoInclude();
            modelBuilder.Entity<ProductPicture>().Navigation(e => e.Picture).AutoInclude();
            modelBuilder.Entity<ProductFile>().Navigation(e => e.File).AutoInclude();
            modelBuilder.Entity<PostFile>().Navigation(e => e.File).AutoInclude();
            modelBuilder.Entity<ProductOrder>().Navigation(e => e.DeliveryType).AutoInclude();
            modelBuilder.Entity<Product>().Navigation(e => e.Status).AutoInclude();
            modelBuilder.Entity<Product>().Navigation(e => e.Type).AutoInclude();
            modelBuilder.Entity<Product>().Navigation(e => e.DiscountGroup).AutoInclude();
            modelBuilder.Entity<Product>().Navigation(e => e.Brand).AutoInclude();
            modelBuilder.Entity<ProductItem>().Navigation(e => e.Product).AutoInclude();
            modelBuilder.Entity<ProductItem>().Navigation(e => e.VarietyItem).AutoInclude();
            modelBuilder.Entity<ProductItem>().Navigation(e => e.VarietyItem2).AutoInclude();
            modelBuilder.Entity<ProductItem>().Navigation(e => e.DiscountGroup).AutoInclude();
            modelBuilder.Entity<ProductOrderItem>().Navigation(e => e.ProductItem).AutoInclude();
            modelBuilder.Entity<CartItem>().Navigation(e => e.ProductItem).AutoInclude();
            modelBuilder.Entity<Discount>().Navigation(e => e.ProductItem).AutoInclude();
            modelBuilder.Entity<Discount>().Navigation(e => e.Product).AutoInclude();
            modelBuilder.Entity<Discount>().Navigation(e => e.Brand).AutoInclude();
            modelBuilder.Entity<Discount>().Navigation(e => e.Category).AutoInclude();
            modelBuilder.Entity<Discount>().Navigation(e => e.Store).AutoInclude();
            modelBuilder.Entity<Discount>().Navigation(e => e.Type).AutoInclude();

            modelBuilder.Entity<ProductItem>()
           .Property(e => e.SystemActive)
           .ValueGeneratedOnAdd()
           .Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);

            modelBuilder.Entity<Permission>()
           .HasQueryFilter(post => EF.Property<bool>(post, "Deleted") == false);
            modelBuilder.Entity<Ticket>()
           .HasQueryFilter(post => EF.Property<bool>(post, "Deleted") == false);
            modelBuilder.Entity<TicketItem>()
           .HasQueryFilter(post => EF.Property<bool>(post, "Deleted") == false);
            modelBuilder.Entity<Post>()
           .HasQueryFilter(post => EF.Property<bool>(post, "Deleted") == false);
            modelBuilder.Entity<Banner>()
           .HasQueryFilter(x => EF.Property<bool>(x, "Deleted") == false);
            modelBuilder.Entity<Category>()
           .HasQueryFilter(x => EF.Property<bool>(x, "Deleted") == false);
            modelBuilder.Entity<User>()
         .HasQueryFilter(category => EF.Property<bool>(category, "Deleted") == false);
            modelBuilder.Entity<Feature>()
         .HasQueryFilter(category => EF.Property<bool>(category, "Deleted") == false);
            modelBuilder.Entity<FeatureItem>()
         .HasQueryFilter(category => EF.Property<bool>(category, "Deleted") == false);

            modelBuilder.Entity<PastilAiPlan>(entity =>
            {
                entity.Property(x => x.Price).HasColumnType("decimal(18,2)");
                entity.HasIndex(x => x.Code).IsUnique();
                entity.HasQueryFilter(x => !x.Deleted);
                entity.HasData(
                    new PastilAiPlan
                    {
                        Id = 1, Code = "Free", Name = "PastilAI", Description = "پلن رایگان PastilAI",
                        Price = 0, DurationDays = 30, DailyChatLimit = 3, DailyImageLimit = 1,
                        DailyAudioLimit = 0, DailyVideoLimit = 0, PurchaseEnabled = false, Active = true,
                        Deleted = false, SortOrder = 0,
                        CreateDateUtc = new System.DateTime(2026, 7, 26, 0, 0, 0, System.DateTimeKind.Utc),
                        UpdateDateUtc = new System.DateTime(2026, 7, 26, 0, 0, 0, System.DateTimeKind.Utc)
                    },
                    new PastilAiPlan
                    {
                        Id = 2, Code = "Plus", Name = "PastilAI+", Description = "پلن پیشرفته PastilAI",
                        Price = 0, DurationDays = 30, DailyChatLimit = 30, DailyImageLimit = 10,
                        DailyAudioLimit = 5, DailyVideoLimit = 1, PurchaseEnabled = false, Active = true,
                        Deleted = false, SortOrder = 10,
                        CreateDateUtc = new System.DateTime(2026, 7, 26, 0, 0, 0, System.DateTimeKind.Utc),
                        UpdateDateUtc = new System.DateTime(2026, 7, 26, 0, 0, 0, System.DateTimeKind.Utc)
                    },
                    new PastilAiPlan
                    {
                        Id = 3, Code = "Pro", Name = "PastilAI Pro", Description = "پلن نامحدود PastilAI",
                        Price = 0, DurationDays = 30, DailyChatLimit = null, DailyImageLimit = null,
                        DailyAudioLimit = null, DailyVideoLimit = null, PurchaseEnabled = false, Active = true,
                        Deleted = false, SortOrder = 20,
                        CreateDateUtc = new System.DateTime(2026, 7, 26, 0, 0, 0, System.DateTimeKind.Utc),
                        UpdateDateUtc = new System.DateTime(2026, 7, 26, 0, 0, 0, System.DateTimeKind.Utc)
                    });
            });

            modelBuilder.Entity<PastilAiSubscription>(entity =>
            {
                entity.Property(x => x.PriceSnapshot).HasColumnType("decimal(18,2)");
                entity.Property(x => x.RebatePrice).HasColumnType("decimal(18,2)");
                entity.Property(x => x.WalletPrice).HasColumnType("decimal(18,2)");
                entity.HasIndex(x => new { x.UserId, x.Status, x.EndDateUtc });
                entity.HasIndex(x => x.PaymentId).IsUnique().HasFilter("[PaymentId] IS NOT NULL");
                entity.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(x => x.Plan).WithMany(x => x.Subscriptions).HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(x => x.Payment).WithOne(x => x.PastilAiSubscription)
                    .HasForeignKey<PastilAiSubscription>(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(x => x.Rebate).WithMany().HasForeignKey(x => x.RebateId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(x => x.Wallet).WithOne(x => x.PastilAiSubscription)
                    .HasForeignKey<Wallet>(x => x.PastilAiSubscriptionId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<PastilAiConversation>(entity =>
            {
                entity.HasIndex(x => new { x.UserId, x.UpdateDateUtc });
                entity.HasQueryFilter(x => !x.Deleted);
                entity.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<PastilAiMessage>(entity =>
            {
                entity.Property(x => x.Content).HasColumnType("nvarchar(max)");
                entity.Property(x => x.MetadataJson).HasColumnType("nvarchar(max)");
                entity.HasIndex(x => new { x.ConversationId, x.Id });
                entity.HasOne(x => x.Conversation).WithMany(x => x.Messages)
                    .HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<PastilAiAttachment>(entity =>
            {
                entity.HasIndex(x => x.MessageId).IsUnique();
                entity.HasOne(x => x.Message).WithMany(x => x.Attachments)
                    .HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(x => x.Picture).WithMany().HasForeignKey(x => x.PictureId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(x => x.File).WithMany().HasForeignKey(x => x.FileId).OnDelete(DeleteBehavior.Restrict);
                entity.ToTable("PastilAiAttachments", table =>
                    table.HasCheckConstraint("CK_PastilAiAttachments_OneMedia",
                        "([PictureId] IS NOT NULL AND [FileId] IS NULL) OR ([PictureId] IS NULL AND [FileId] IS NOT NULL)"));
            });

            modelBuilder.Entity<PastilAiProviderAttempt>(entity =>
            {
                entity.HasIndex(x => new { x.MessageId, x.AttemptOrder }).IsUnique();
                entity.HasOne(x => x.Message).WithMany(x => x.ProviderAttempts)
                    .HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<PastilAiDailyUsage>(entity =>
            {
                entity.Property(x => x.UsageDate).HasColumnType("date");
                entity.HasIndex(x => new { x.UserId, x.UsageDate }).IsUnique();
                entity.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            });



            modelBuilder.Entity<Post>(e =>
            {
                e.HasOne(s => s.Parent)
            .WithMany(m => m.Children)
            .HasForeignKey(e => e.ParentId);
            });
            modelBuilder.Entity<Post>()
               .HasMany<Category>(s => s.Categories)
               .WithMany(c => c.Posts);


            modelBuilder.Entity<Post>().HasOne(s => s.Category);

            modelBuilder.Entity<User>()
                .HasMany<Store>(s => s.Stores)
                .WithMany(c => c.Users);

            modelBuilder.Entity<Role>()
                .HasMany<Permission>(s => s.Permissions)
                .WithMany(c => c.Roles);
            modelBuilder.Entity<Product>()
                .HasMany<Category>(s => s.Categories)
                .WithMany(c => c.Products);
            // A database default also assigns a code to trips created by older API/Payment versions.
            modelBuilder.Entity<Trip>().Property(t => t.ReserveCode).IsRequired().HasMaxLength(40)
                .HasDefaultValueSql("N'TRP-' + FORMAT(CAST(SYSDATETIMEOFFSET() AT TIME ZONE N'Iran Standard Time' AS datetime2), N'yyyyMMdd-HHmm', N'fa-IR') + N'-' + CONVERT(nvarchar(4), 1000 + (((NEXT VALUE FOR dbo.BusinessCodeSequence) % 9000) * 3571 + 1877) % 9000)");
            modelBuilder.Entity<Trip>().HasIndex(t => t.ReserveCode).IsUnique();
            modelBuilder.Entity<Trip>()
                .HasMany<TripOption>(s => s.TripOptions)
                .WithMany(c => c.Trips);
            modelBuilder.Entity<PetResanService>()
                .HasMany(s => s.TripOptions)
                .WithMany(option => option.PetResanServices);







            modelBuilder.Entity<Assistance>()
                .HasOne(x => x.AssistanceGroup)
                .WithMany(x => x.Assistances)
                .HasForeignKey(x => x.AssistanceGroupId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Expertise>(entity =>
            {
                entity.Property(x => x.Name)
                    .IsRequired()
                    .HasMaxLength(150);

                entity.HasIndex(x => new { x.Name, x.Deleted });
            });

            modelBuilder.Entity<Provider>(entity =>
            {
                entity.Property(x => x.ConsultationOnline).HasDefaultValue(false);
                entity.HasOne(x => x.User).WithOne(x => x.Provider).HasForeignKey<Provider>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(x => x.UserId).IsUnique().HasFilter("[Deleted] = 0");

                entity.HasMany(x => x.Stores).WithOne(x => x.Provider).HasForeignKey(x => x.ProviderId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<Settlement>(entity =>
            {
                entity.HasOne(x => x.Provider).WithMany().HasForeignKey(x => x.ProviderId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(x => new { x.ProviderId, x.Kind });
            });
            modelBuilder.Entity<ProviderRole>(entity =>
            {
                entity.Property(x => x.Name).IsRequired().HasMaxLength(100);
                entity.Property(x => x.Label).IsRequired().HasMaxLength(50);
                entity.HasIndex(x => x.Label).IsUnique().HasFilter("[Deleted] = 0");
            });
            modelBuilder.Entity<ProviderRoleAssignment>(entity =>
            {
                entity.HasOne(x => x.Provider).WithMany(x => x.RoleAssignments).HasForeignKey(x => x.ProviderId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(x => x.ProviderRole).WithMany(x => x.Assignments).HasForeignKey(x => x.ProviderRoleId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(x => new { x.ProviderId, x.ProviderRoleId }).IsUnique().HasFilter("[Deleted] = 0");
            });
            // کارمندان پنل ارائه‌دهنده + نقش‌ها/دسترسی‌هایی که فقط مالک ارائه‌دهنده تعریف می‌کند (ProviderUsers، ۲۰۲۶-۱۱-۰۳)
            modelBuilder.Entity<ProviderUserRole>(entity =>
            {
                entity.Property(x => x.Name).IsRequired().HasMaxLength(100);
                entity.Property(x => x.Description).HasMaxLength(500);
                entity.Property(x => x.Scope).HasMaxLength(20);
                entity.Ignore(x => x.IsTemplate);
                entity.HasOne(x => x.Provider).WithMany(x => x.UserRoles).HasForeignKey(x => x.ProviderId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(x => new { x.ProviderId, x.Name }).IsUnique().HasFilter("[Deleted] = 0 AND [ProviderId] IS NOT NULL");
                // نقش آماده (ProviderId خالی): نام در هر نمایندگی یکتا
                entity.HasIndex(x => new { x.Scope, x.Name }).IsUnique().HasDatabaseName("IX_ProviderUserRoles_Template_Scope_Name").HasFilter("[Deleted] = 0 AND [ProviderId] IS NULL");
                entity.ToTable(t => t.HasCheckConstraint("CK_ProviderUserRoles_TemplateScope", "([ProviderId] IS NULL AND [Scope] IS NOT NULL) OR ([ProviderId] IS NOT NULL AND [Scope] IS NULL)"));
            });
            modelBuilder.Entity<ProviderUserRolePermission>(entity =>
            {
                entity.Property(x => x.PermissionKey).IsRequired().HasMaxLength(100);
                entity.HasOne(x => x.ProviderUserRole).WithMany(x => x.Permissions).HasForeignKey(x => x.ProviderUserRoleId).OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(x => new { x.ProviderUserRoleId, x.PermissionKey }).IsUnique();
            });
            modelBuilder.Entity<ProviderUser>(entity =>
            {
                entity.HasOne(x => x.Provider).WithMany(x => x.Users).HasForeignKey(x => x.ProviderId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(x => x.ProviderUserRole).WithMany(x => x.Users).HasForeignKey(x => x.ProviderUserRoleId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(x => new { x.ProviderId, x.UserId }).IsUnique().HasFilter("[Deleted] = 0");
                entity.HasIndex(x => x.UserId);
            });
            modelBuilder.Entity<ProviderOnboardingApplication>(entity =>
            {
                entity.Property(x => x.Kind).IsRequired().HasMaxLength(20);
                entity.Property(x => x.RoleLabel).HasMaxLength(50);
                entity.Property(x => x.Status).IsRequired().HasMaxLength(30);
                entity.Property(x => x.FirstName).HasMaxLength(100);
                entity.Property(x => x.LastName).HasMaxLength(100);
                entity.Property(x => x.NationalCode).HasMaxLength(512).HasConversion(
                    value => SensitiveDataProtector.Protect(value),
                    value => SensitiveDataProtector.Unprotect(value));
                entity.Property(x => x.BirthDate).HasMaxLength(512).HasConversion(
                    value => SensitiveDataProtector.Protect(value),
                    value => SensitiveDataProtector.Unprotect(value));
                entity.Property(x => x.CardNumber).HasMaxLength(512).HasConversion(
                    value => SensitiveDataProtector.Protect(value),
                    value => SensitiveDataProtector.Unprotect(value));
                entity.Property(x => x.Iban).HasMaxLength(512).HasConversion(
                    value => SensitiveDataProtector.Protect(value),
                    value => SensitiveDataProtector.Unprotect(value));
                entity.Property(x => x.ApplicantType).HasMaxLength(20);
                entity.Property(x => x.CompanyName).HasMaxLength(200);
                entity.Property(x => x.CompanyNationalId).HasMaxLength(20);
                entity.Property(x => x.City).HasMaxLength(100);
                entity.Property(x => x.BusinessName).HasMaxLength(200);
                entity.Property(x => x.BusinessAddress).HasMaxLength(500);
                entity.Property(x => x.BusinessPhone).HasMaxLength(30);
                entity.Property(x => x.ReviewerNote).HasMaxLength(2000);
                entity.HasIndex(x => new { x.UserId, x.Kind, x.Status });
                entity.HasIndex(x => new { x.Kind, x.Status, x.SubmittedAt });
            });
            modelBuilder.Entity<ProviderOnboardingDocument>(entity =>
            {
                entity.Property(x => x.Kind).IsRequired().HasMaxLength(50);
                entity.Property(x => x.FileName).IsRequired().HasMaxLength(200);
                entity.Property(x => x.ContentType).IsRequired().HasMaxLength(50);
                entity.Property(x => x.ProtectedContent).IsRequired();
                entity.HasOne(x => x.Application).WithMany(x => x.Documents)
                    .HasForeignKey(x => x.ApplicationId).OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(x => new { x.ApplicationId, x.Kind }).IsUnique();
            });
            modelBuilder.Entity<ProviderOnboardingEvent>(entity =>
            {
                entity.Property(x => x.Status).IsRequired().HasMaxLength(30);
                entity.Property(x => x.Note).HasMaxLength(2000);
                entity.HasOne(x => x.Application).WithMany(x => x.Events)
                    .HasForeignKey(x => x.ApplicationId).OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(x => new { x.ApplicationId, x.CreatedAt });
            });
            modelBuilder.Entity<SubscriptionPlan>(entity =>
            {
                entity.Property(x => x.Name).IsRequired().HasMaxLength(100);
                entity.HasIndex(x => x.Level);
            });
            modelBuilder.Entity<ProviderSubscription>(entity =>
            {
                entity.Property(x => x.Note).HasMaxLength(500);
                entity.HasOne(x => x.Provider).WithMany(x => x.Subscriptions).HasForeignKey(x => x.ProviderId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(x => x.Plan).WithMany(x => x.ProviderSubscriptions).HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(x => new { x.ProviderId, x.EndDate });
            });



            modelBuilder.Entity<Assistance>(entity =>
            {
                entity.HasOne(x => x.ProviderRole).WithMany().HasForeignKey(x => x.ProviderRoleId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(x => x.ProviderRoleId);
            });

            modelBuilder.Entity<Expertise>()
                .HasOne(x => x.ProviderRole)
                .WithMany()
                .HasForeignKey(x => x.ProviderRoleId)
                .OnDelete(DeleteBehavior.Restrict);



            modelBuilder.Entity<Address>(entity =>
            {
                entity.Property(x => x.Unit).HasMaxLength(20);
                entity.Property(x => x.Floor).HasMaxLength(20);
            });

            modelBuilder.Entity<AssistanceExpertise>(entity =>
            {
                entity.HasOne(x => x.Assistance).WithMany().HasForeignKey(x => x.AssistanceId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(x => x.Expertise).WithMany().HasForeignKey(x => x.ExpertiseId).OnDelete(DeleteBehavior.Restrict);
                entity.HasIndex(x => new { x.AssistanceId, x.ExpertiseId }).IsUnique();
            });

            modelBuilder.Entity<PostComment>().ToTable("PostComments");
            modelBuilder.Entity<ProductComment>().ToTable("ProductComments");
            // These existing tables extend Comments through a shared, non-identity
            // Id. Preserve TPT explicitly after removing the legacy comment types.
            modelBuilder.Entity<GroomerComment>().ToTable("GroomerComments");
            modelBuilder.Entity<GroomerPortfolioComment>().ToTable("GroomerPortfolioComments");
            modelBuilder.Entity<PansionComment>().ToTable("PansionComments");


            modelBuilder.Entity<Product>()
                .HasOne<Category>(s => s.Category);

            modelBuilder.Entity<ProductFile>(e =>
            {
                e.HasOne(s => s.Parent)
            .WithMany(m => m.Children)
            .HasForeignKey(e => e.ParentId);
            });
            modelBuilder.Entity<Permission>(e =>
            {
                e.HasOne(s => s.Parent)
            .WithMany(m => m.Children)
            .HasForeignKey(e => e.ParentId);

            });
            modelBuilder.Entity<Category>(e =>
            {
                e.HasOne(s => s.Parent)
            .WithMany(m => m.Children)
            .HasForeignKey(e => e.ParentId);

                e.HasOne(p => p.Picture)
                .WithMany()
                .HasForeignKey(p => p.PictureId);

                e.HasOne(p => p.Icon)
                .WithMany()
                .HasForeignKey(p => p.IconId);
            });
            modelBuilder.Entity<Banner>(e =>
            {


                e.HasOne(p => p.Picture)
                .WithMany()
                .HasForeignKey(p => p.PictureId);

                e.HasOne(p => p.Picture2)
                .WithMany()
                .HasForeignKey(p => p.Picture2Id);
            });


            modelBuilder.Entity<Brand>(e =>
            {
                e.HasOne(p => p.Picture)
                .WithMany()
                .HasForeignKey(p => p.PictureId);
                ;

                e.HasOne(p => p.Icon)
                .WithMany()
                .HasForeignKey(p => p.IconId);
            });


            modelBuilder.Entity<Trip>()
                .HasOne(t => t.Driver)
                .WithMany()
                .HasForeignKey(t => t.DriverId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Trip>()
                .HasOne(t => t.TripStatus)
                .WithMany()
                .HasForeignKey(t => t.TripStatusId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Trip>()
                .HasOne(t => t.DriverStatus)
                .WithMany()
                .HasForeignKey(t => t.DriverStatusId)
                .OnDelete(DeleteBehavior.Restrict);



            modelBuilder.Entity<Trip>()
                .HasOne(t => t.ClinicReserve)
                .WithMany()
                .HasForeignKey(t => t.ClinicReserveId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Trip>()
                .HasOne(t => t.PansionReserve)
                .WithMany()
                .HasForeignKey(t => t.PansionReserveId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Trip>()
                .HasOne(t => t.SchoolReserve)
                .WithMany()
                .HasForeignKey(t => t.SchoolReserveId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Trip>()
                .HasOne(t => t.GroomerReserve)
                .WithMany()
                .HasForeignKey(t => t.GroomerReserveId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Trip>()
                .HasIndex(t => t.GroomerReserveId);

            modelBuilder.Entity<Trip>()
                .HasOne(t => t.CoachReserve)
                .WithMany()
                .HasForeignKey(t => t.CoachReserveId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Trip>()
                .HasIndex(t => t.CoachReserveId);

            modelBuilder.Entity<Trip>()
                .HasOne(t => t.PetResanServiceSchedule)
                .WithMany()
                .HasForeignKey(t => t.PetResanServiceScheduleId)
                .OnDelete(DeleteBehavior.Restrict);

            // Keep the FK lookup index as well as the filtered uniqueness index below.
            // The latter excludes manual trips, so it cannot serve every schedule lookup.
            modelBuilder.Entity<Trip>()
                .HasIndex(t => t.PetResanServiceScheduleId);

            // Only scheduled PetResan trips participate. A filtered unique index makes the
            // "check then insert" in the recurring job safe across concurrent workers.
            modelBuilder.Entity<Trip>()
                .HasIndex(t => new { t.PetResanServiceScheduleId, t.TripStartDateTime })
                .IsUnique()
                .HasFilter("[PetResanServiceScheduleId] IS NOT NULL AND [TripStartDateTime] IS NOT NULL");

            modelBuilder.Entity<PetResanService>(e =>
            {
                e.HasOne(s => s.User).WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(s => s.UserPet).WithMany().HasForeignKey(s => s.UserPetId).OnDelete(DeleteBehavior.Restrict);
                e.Property(s => s.IdempotencyKey).HasMaxLength(36).IsUnicode(false);
                e.HasIndex(s => s.UserId);
                e.HasIndex(s => new { s.UserId, s.IdempotencyKey })
                    .IsUnique()
                    .HasFilter("[IdempotencyKey] IS NOT NULL");
            });

            modelBuilder.Entity<PetResanServiceSchedule>(e =>
            {
                e.HasOne(s => s.PetResanService).WithMany(s => s.Schedules).HasForeignKey(s => s.PetResanServiceId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(s => s.WeekDay).WithMany().HasForeignKey(s => s.WeekDayId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Entities.Entities.PetResanServiceField.PetResanServicePet>(e =>
            {
                e.HasOne(p => p.PetResanService).WithMany(s => s.Pets).HasForeignKey(p => p.PetResanServiceId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(p => p.UserPet).WithMany().HasForeignKey(p => p.UserPetId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Trip>()
                .HasOne(t => t.CancelReasonCode)
                .WithMany()
                .HasForeignKey(t => t.CancelReasonCodeId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Trip>()
                .HasOne(t => t.VehicleType)
                .WithMany()
                .HasForeignKey(t => t.VehicleTypeId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Driver>()
                .HasOne(d => d.VehicleType)
                .WithMany()
                .HasForeignKey(d => d.VehicleTypeId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Trip>()
                .HasOne(t => t.PreviousTrip)
                .WithMany()
                .HasForeignKey(t => t.PreviousTripId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<TripDriverExclusion>()
                .HasOne(e => e.Trip)
                .WithMany()
                .HasForeignKey(e => e.TripId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<TripDriverExclusion>()
                .HasOne(e => e.Driver)
                .WithMany()
                .HasForeignKey(e => e.DriverId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<TripPet>()
                .HasOne(tp => tp.Trip)
                .WithMany(t => t.TripPets)
                .HasForeignKey(tp => tp.TripId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<TripPet>()
                .HasOne(tp => tp.UserPet)
                .WithMany()
                .HasForeignKey(tp => tp.UserPetId)
                .OnDelete(DeleteBehavior.Restrict);


            modelBuilder.Entity<User>(e =>
            {
                e.HasOne(p => p.Driver)
                .WithOne(s => s.Owner)
                .HasForeignKey<Driver>(p => p.OwnerId);
                ;
            });
            modelBuilder.Entity<Product>(e =>
            {
                e.Property(p => p.ShippingLengthCm).HasPrecision(10, 2);
                e.Property(p => p.ShippingWidthCm).HasPrecision(10, 2);
                e.Property(p => p.ShippingHeightCm).HasPrecision(10, 2);
                e.HasOne(p => p.Status)
                .WithMany()
                .HasForeignKey(p => p.StatusId).OnDelete(DeleteBehavior.NoAction);

                e.HasOne(p => p.Type)
                .WithMany()
                .HasForeignKey(p => p.TypeId).OnDelete(DeleteBehavior.NoAction);

                e.HasOne(p => p.Variety2)
                .WithMany()
                .HasForeignKey(p => p.Variety2Id).OnDelete(DeleteBehavior.Restrict);


            });
            modelBuilder.Entity<ProductImageSuggestion>().ToTable(t => t.UseSqlOutputClause(false));
            modelBuilder.Entity<MissingProduct>().ToTable(t => t.UseSqlOutputClause(false));
            modelBuilder.Entity<ProductItem>(e =>
            {
                e.Property(p => p.ConditionDescription).HasMaxLength(500);
                e.HasOne(p => p.VarietyItem)
                .WithMany()
                .HasForeignKey(p => p.VarietyItemId).OnDelete(DeleteBehavior.NoAction);

                e.HasOne(p => p.VarietyItem2)
                .WithMany()
                .HasForeignKey(p => p.VarietyItem2Id).OnDelete(DeleteBehavior.NoAction);
            });
            modelBuilder.Entity<ProductOrder>(e =>
            {
                e.HasOne(p => p.ProductOrderState)
                .WithMany()
                .HasForeignKey(p => p.ProductOrderStateId).OnDelete(DeleteBehavior.NoAction);

                e.HasOne(p => p.ProductOrderStatus)
                .WithMany()
                .HasForeignKey(p => p.ProductOrderStatusId).OnDelete(DeleteBehavior.NoAction);

                e.HasOne(p => p.PaymentType)
                .WithMany()
                .HasForeignKey(p => p.PaymentTypeId).OnDelete(DeleteBehavior.NoAction);

                e.HasOne(p => p.DeliveryType)
                .WithMany()
                .HasForeignKey(p => p.DeliveryTypeId).OnDelete(DeleteBehavior.NoAction);

            });
            modelBuilder.Entity<ShippingQuote>(entity =>
            {
                entity.Property(item => item.Currency).HasMaxLength(10).IsRequired();
                entity.Property(item => item.ExternalQuoteId).HasMaxLength(250);
                entity.Property(item => item.RequestFingerprint).HasMaxLength(128).IsRequired();
                entity.HasIndex(item => item.Token).IsUnique();
                entity.HasIndex(item => new { item.UserId, item.CartStoreId, item.Status });
                entity.HasIndex(item => item.ExpiresAtUtc);
                entity.HasOne(item => item.CartStore)
                    .WithMany()
                    .HasForeignKey(item => item.CartStoreId)
                    .OnDelete(DeleteBehavior.SetNull);
                entity.HasOne(item => item.User)
                    .WithMany()
                    .HasForeignKey(item => item.UserId)
                    .OnDelete(DeleteBehavior.NoAction);
                entity.HasOne(item => item.Address)
                    .WithMany()
                    .HasForeignKey(item => item.AddressId)
                    .OnDelete(DeleteBehavior.NoAction);
                entity.HasOne(item => item.Delivery)
                    .WithMany()
                    .HasForeignKey(item => item.DeliveryId)
                    .OnDelete(DeleteBehavior.NoAction);
            });
            modelBuilder.Entity<ShippingSlot>(entity =>
            {
                entity.Property(item => item.DayOfWeek).HasConversion<int>();
                entity.HasIndex(item => new { item.DayOfWeek, item.StartTime, item.EndTime });
            });
            modelBuilder.Entity<StoreWorkingHour>(entity =>
            {
                entity.Property(item => item.DayOfWeek).HasConversion<int>();
                entity.HasIndex(item => new { item.StoreId, item.DayOfWeek }).IsUnique();
                entity.HasOne(item => item.Store)
                    .WithMany()
                    .HasForeignKey(item => item.StoreId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<StoreClosedDate>(entity =>
            {
                entity.Property(item => item.Date).HasColumnType("date");
                entity.HasIndex(item => new { item.StoreId, item.Date }).IsUnique();
                entity.HasOne(item => item.Store)
                    .WithMany()
                    .HasForeignKey(item => item.StoreId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<CartStore>(entity =>
            {
                entity.Property(item => item.ShippingSlotDate).HasColumnType("date");
                entity.HasOne(item => item.ShippingQuote)
                    .WithMany()
                    .HasForeignKey(item => item.ShippingQuoteId)
                    .OnDelete(DeleteBehavior.NoAction);
            });
            modelBuilder.Entity<ProductOrderStore>(entity =>
            {
                entity.Property(item => item.ShippingSlotDate).HasColumnType("date");
                entity.HasIndex(item => new { item.ShippingSlotId, item.ShippingSlotDate });
                entity.HasOne(item => item.ShippingQuote)
                    .WithMany()
                    .HasForeignKey(item => item.ShippingQuoteId)
                    .OnDelete(DeleteBehavior.NoAction);
            });
            modelBuilder.Entity<Shipment>(entity =>
            {
                entity.Property(item => item.TipaxTraceCode).HasMaxLength(64);
                entity.Property(item => item.TipaxCorrelationId).HasMaxLength(128);
                entity.Property(item => item.TipaxCarrierStatus).HasMaxLength(200);
                entity.HasIndex(item => item.TipaxTraceCode).IsUnique().HasFilter("[TipaxTraceCode] IS NOT NULL");
                entity.HasIndex(item => item.TipaxCorrelationId).IsUnique().HasFilter("[TipaxCorrelationId] IS NOT NULL");
                entity.Property(item => item.ExternalShipmentId).HasMaxLength(250);
                entity.Property(item => item.TrackingCode).HasMaxLength(250);
                entity.Property(item => item.FailureReason).HasMaxLength(1000);
                entity.Property(item => item.DeliveryCode).HasMaxLength(10);
                entity.Property(item => item.CourierName).HasMaxLength(200);
                entity.Property(item => item.CourierPhone).HasMaxLength(40);
                entity.Property(item => item.LastMiareState).HasMaxLength(60);
                entity.HasIndex(item => new { item.Status, item.SellerConfirmDeadlineUtc });
                entity.HasIndex(item => item.ProductOrderStoreId).IsUnique();
                entity.HasIndex(item => new { item.Provider, item.Status });
                entity.HasOne(item => item.ProductOrderStore)
                    .WithOne(item => item.Shipment)
                    .HasForeignKey<Shipment>(item => item.ProductOrderStoreId)
                    .OnDelete(DeleteBehavior.NoAction);
                entity.HasOne(item => item.ShippingQuote)
                    .WithMany()
                    .HasForeignKey(item => item.ShippingQuoteId)
                    .OnDelete(DeleteBehavior.NoAction);
            });
            modelBuilder.Entity<ShipmentEvent>(entity =>
            {
                entity.Property(item => item.State).HasMaxLength(60);
                entity.Property(item => item.CourierName).HasMaxLength(200);
                entity.Property(item => item.PayloadHash).HasMaxLength(64);
                entity.Property(item => item.PayloadJson).HasMaxLength(6000);
                entity.HasIndex(item => new { item.ShipmentId, item.ReceivedAtUtc });
                entity.HasOne(item => item.Shipment)
                    .WithMany(item => item.Events)
                    .HasForeignKey(item => item.ShipmentId)
                    .OnDelete(DeleteBehavior.Cascade);
            });
            modelBuilder.Entity<ProductFeatureValue>(e =>
            {
                e.HasOne(p => p.Product)
                .WithMany(p => p.ProductFeatureValues)
                .HasForeignKey(p => p.ProductId);
            });

            modelBuilder.Entity<NoticeType>(entity =>
            {
                entity.Property(x => x.Label)
                    .IsRequired()
                    .HasMaxLength(150);

                entity.Property(x => x.Name)
                    .IsRequired()
                    .HasMaxLength(1000);

                entity.Property(x => x.Title)
                    .IsRequired()
                    .HasMaxLength(200);

                entity.Property(x => x.NavigationTemplate)
                    .IsRequired()
                    .HasMaxLength(500);

                entity.HasIndex(x => x.Label)
                    .IsUnique();
            });

            modelBuilder.Entity<Notice>(entity =>
            {
                entity.Property(x => x.Title)
                    .IsRequired()
                    .HasMaxLength(200);

                entity.Property(x => x.Message)
                    .IsRequired()
                    .HasMaxLength(1000);

                entity.Property(x => x.ReferenceType)
                    .HasMaxLength(100);

                entity.Property(x => x.NavigationUrl)
                    .IsRequired()
                    .HasMaxLength(500);

                entity.Property(x => x.MetadataJson)
                    .HasColumnType("nvarchar(max)");

                entity.Property(x => x.DeduplicationKey)
                    .IsRequired()
                    .HasMaxLength(450);

                entity.HasIndex(x => x.DeduplicationKey)
                    .IsUnique();

                entity.HasIndex(x => x.TelegramNextAttemptUtc)
                    .HasFilter("[TelegramNextAttemptUtc] IS NOT NULL");

                entity.HasIndex(x => new
                {
                    x.ArchivedAtUtc,
                    x.ArchiveDueAtUtc,
                    x.CreateDateUtc
                });

                entity.HasIndex(x => new
                {
                    x.NoticeTypeId,
                    x.CreateDateUtc
                });

                entity.HasIndex(x => new
                {
                    x.ReferenceType,
                    x.ReferenceId
                });

                entity.HasOne(x => x.NoticeType)
                    .WithMany(x => x.Notices)
                    .HasForeignKey(x => x.NoticeTypeId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x => x.ActorUser)
                    .WithMany()
                    .HasForeignKey(x => x.ActorUserId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.ToTable("Notices", table =>
                {
                    table.HasCheckConstraint(
                        "CK_Notices_MetadataJson_IsJson",
                        "[MetadataJson] IS NULL OR ISJSON([MetadataJson]) = 1");
                });
            });

            modelBuilder.Entity<NoticeRead>(entity =>
            {
                entity.Property(x => x.AdminNameSnapshot)
                    .IsRequired()
                    .HasMaxLength(200);

                entity.HasIndex(x => x.NoticeId)
                    .IsUnique();

                entity.HasIndex(x => new
                {
                    x.AdminId,
                    x.ReadAtUtc
                });

                entity.HasOne(x => x.Notice)
                    .WithOne(x => x.Read)
                    .HasForeignKey<NoticeRead>(x => x.NoticeId)
                    .OnDelete(DeleteBehavior.Cascade);

                entity.HasOne(x => x.Admin)
                    .WithMany()
                    .HasForeignKey(x => x.AdminId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<PushNotification>()
                .HasOne(x => x.Notice)
                .WithMany(x => x.PushNotifications)
                .HasForeignKey(x => x.NoticeId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<UsedInstallationProof>(b =>
            {
                b.Property(x => x.Id).ValueGeneratedNever();
                b.HasIndex(x => x.ExpiresUtc);
            });
            modelBuilder.Entity<UserToken>(b =>
            {
                b.Property(x => x.InstallationKeyHash).HasMaxLength(64);
                b.Property(x => x.RefreshInputHash).HasMaxLength(64);
                b.HasIndex(x => new { x.InstallationKeyHash, x.RefreshOperationId }).IsUnique()
                    .HasFilter("[RefreshOperationId] IS NOT NULL");
                b.HasIndex(x => x.SessionId).HasFilter("[SessionId] IS NOT NULL");
                b.HasIndex(x => x.RotatedFromTokenId);
                b.HasIndex(x => x.RecoverUntilUtc).HasFilter("[RecoverUntilUtc] IS NOT NULL");
            });
            CacheUpdateDateConfiguration.Configure(modelBuilder);
            base.OnModelCreating(modelBuilder);

            foreach (var entityType in modelBuilder.Model.GetEntityTypes()
                         .Where(x => typeof(ISlugEntity).IsAssignableFrom(x.ClrType)))
            {
                modelBuilder.Entity(entityType.ClrType)
                    .Property<string>(nameof(ISlugEntity.Slug))
                    .HasMaxLength(200);

                // Category is hierarchical: sibling categories under different
                // parents are allowed to share the same Label/Slug (e.g. a
                // "دامپزشکی" sub-category under both "سگ" and "گربه"). It gets
                // its own parent-scoped unique index below instead of the
                // table-wide one every other ISlugEntity uses.
                if (entityType.ClrType == typeof(Category))
                    continue;

                // یک رکورد soft-delete شده (Deleted=1) هنوز توی این ایندکس
                // یکتا حساب می‌شه چون فیلتر قبلی فقط IS NOT NULL بود - یعنی
                // Slug یه پست/برند/... حذف‌شده برای همیشه "رزرو" می‌مونه، در
                // حالی که چک "آیا این Slug آزاده؟" سمت اپلیکیشن (که از
                // HasQueryFilter تبعیت می‌کنه و رکوردهای حذف‌شده رو نمی‌بینه)
                // می‌گفت آزاده - نتیجه: خطای "Slug تکراری" حتی روی مقدار
                // جدید و واقعاً غیرتکراری. راه‌حل: فیلتر ایندکس هم رکوردهای
                // حذف‌شده رو کنار بذاره - فقط برای موجودیت‌هایی که واقعاً
                // ستون Deleted دارن (Role نداره).
                var hasDeletedColumn = entityType.ClrType.GetProperty("Deleted") != null;
                var slugIndexFilter = hasDeletedColumn
                    ? "[Slug] IS NOT NULL AND [Deleted] = 0"
                    : "[Slug] IS NOT NULL";

                modelBuilder.Entity(entityType.ClrType)
                    .HasIndex(nameof(ISlugEntity.Slug))
                    .IsUnique()
                    .HasFilter(slugIndexFilter);
            }

            // SQL Server unique indexes never treat two NULLs as equal, so a
            // plain (ParentId, Slug) unique index would silently allow
            // duplicate Slugs among root categories (ParentId IS NULL).
            // A persisted computed column normalizes NULL to 0 so root
            // categories are scoped just like any other sibling group.
            modelBuilder.Entity<Category>()
                .Property<long>("SlugScopeParentId")
                .HasComputedColumnSql("ISNULL([ParentId], 0)", stored: true);

            modelBuilder.Entity<Category>()
                .HasIndex("SlugScopeParentId", nameof(ISlugEntity.Slug))
                .IsUnique()
                .HasFilter("[Slug] IS NOT NULL AND [Deleted] = 0")
                .HasDatabaseName("IX_Categories_SlugScopeParentId_Slug");

            modelBuilder.Entity<MissingProduct>(e =>
            {
                e.Property(x => x.Name).IsRequired().HasMaxLength(200);
                e.Property(x => x.NormalizedName).IsRequired().HasMaxLength(250);
                e.Property(x => x.Brand).HasMaxLength(100);
                e.Property(x => x.PackageSize).HasMaxLength(100);
                e.Property(x => x.Description).HasMaxLength(2000);
                e.Property(x => x.RejectionReason).HasMaxLength(500);
                e.Property(x => x.Source).HasMaxLength(30);

                // هر فروشگاه هر نام (نرمال‌شده) را فقط یک‌بار می‌تواند ثبت کند؛ اسکن تکراری یک قفسه رکورد تکراری نمی‌سازد.
                e.HasIndex(x => new { x.StoreId, x.NormalizedName }).IsUnique();
                e.HasIndex(x => new { x.Status, x.Id });

                e.HasOne(x => x.Store).WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(x => x.Picture).WithMany().HasForeignKey(x => x.PictureId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<MissingProductPicture>(e =>
            {
                e.HasIndex(x => new { x.MissingProductId, x.SortOrder });

                // حذف درخواست، تصاویرش را هم می‌برد (خود رکورد Picture در سرویس File دست‌نخورده می‌ماند).
                e.HasOne(x => x.MissingProduct).WithMany(x => x.Pictures)
                    .HasForeignKey(x => x.MissingProductId).OnDelete(DeleteBehavior.Cascade);
                e.HasOne(x => x.Picture).WithMany()
                    .HasForeignKey(x => x.PictureId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ProductImageSuggestion>(e =>
            {
                e.Property(x => x.RejectionReason).HasMaxLength(500);

                // صف بررسی ادمین (وضعیت + قدیمی‌ترین) و «پیشنهادهای این فروشگاه برای این محصول»
                e.HasIndex(x => new { x.Status, x.Id });
                e.HasIndex(x => new { x.StoreId, x.ProductId, x.Status });
                e.HasIndex(x => x.ProductId);
                e.HasIndex(x => x.PictureId);

                e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(x => x.Store).WithMany().HasForeignKey(x => x.StoreId).OnDelete(DeleteBehavior.Restrict);
                e.HasOne(x => x.Picture).WithMany().HasForeignKey(x => x.PictureId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<PetTag>()
                .Property(x => x.Code)
                .HasMaxLength(64);

            modelBuilder.Entity<PetTag>()
                .HasIndex(x => x.Code)
                .IsUnique();

            modelBuilder.Entity<PushSubscription>(e =>
            {
                e.ToTable("PushSubscriptions");

                // Endpoint/P256dh/Auth فقط برای Provider=WebPush پر می‌شوند؛ ردیف‌های Fcm این‌ها را ندارند.
                e.HasIndex(x => x.Endpoint).IsUnique();

                e.HasOne(x => x.User)
                 .WithMany()
                 .HasForeignKey(x => x.UserId)
                 .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<UserPet>()
                .HasOne(x => x.PetBreed)
                .WithMany()
                .HasForeignKey(x => x.PetBreedId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UserPet>()
                .HasOne(x => x.PetBreed2)
                .WithMany()
                .HasForeignKey(x => x.PetBreed2Id)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Ticket>(entity =>
            {
                entity.Property(x => x.Name)
                    .IsRequired()
                    .HasMaxLength(200);

                entity.Property(x => x.TicketCategoryId)
                    .HasDefaultValue(55L);

                entity.HasOne(x => x.User)
                    .WithMany()
                    .HasForeignKey(x => x.UserId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x => x.Admin)
                    .WithMany()
                    .HasForeignKey(x => x.AdminId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x => x.Status)
                    .WithMany()
                    .HasForeignKey(x => x.StatusId)
                    .OnDelete(DeleteBehavior.NoAction);

                entity.HasOne(x => x.Importance)
                    .WithMany()
                    .HasForeignKey(x => x.ImportanceId)
                    .OnDelete(DeleteBehavior.NoAction);

                entity.HasOne(x => x.TicketCategory)
                    .WithMany()
                    .HasForeignKey(x => x.TicketCategoryId)
                    .OnDelete(DeleteBehavior.NoAction);

                entity.HasOne(x => x.Product)
                    .WithMany()
                    .HasForeignKey(x => x.ProductId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasIndex(x => new
                {
                    x.UserId,
                    x.UpdateDate
                });

                entity.HasIndex(x => new
                {
                    x.AdminId,
                    x.StatusId,
                    x.UpdateDate
                });

                entity.HasIndex(x => new
                {
                    x.StatusId,
                    x.TicketCategoryId,
                    x.UpdateDate
                });
            });

            modelBuilder.Entity<TicketItem>(entity =>
            {
                entity.Property(x => x.Body)
                    .IsRequired(false);

                entity.Property(x => x.IsSeen)
                    .HasDefaultValue(false);

                entity.HasOne(x => x.Ticket)
                    .WithMany(x => x.TicketItems)
                    .HasForeignKey(x => x.TicketId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x => x.User)
                    .WithMany()
                    .HasForeignKey(x => x.UserId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x => x.File)
                    .WithMany()
                    .HasForeignKey(x => x.FileId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(x => x.ReplyToTicketItem)
                    .WithMany(x => x.Replies)
                    .HasForeignKey(x => x.ReplyToTicketItemId)
                    .OnDelete(DeleteBehavior.NoAction);

                entity.HasIndex(x => new
                {
                    x.TicketId,
                    x.Id
                });

                entity.HasIndex(x => new
                {
                    x.TicketId,
                    x.IsSeen,
                    x.UserId
                });
            });
        }


    }
}
