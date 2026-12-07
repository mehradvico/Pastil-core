using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Enumerable.Code;
using Application.Common.Service;
using Application.Common.Interface;
using Application.Services.Content.CargoSrv.Iface;
using Application.Services.Order.MerchantSrv.Iface;
using Application.Services.Order.PaymentGatewaySrv.Iface;
using Application.Services.Order.PaymentSrv.Dto;
using Application.Services.Order.PaymentSrv.Iface;
using Application.Services.ReservationTransferSrv;
using Application.Services.Order.ProductOrderSrv.Dto;
using Application.Services.Order.ProductOrderSrv.Iface;
using Application.Services.Order.RebateSrv;
using Application.Services.Order.RebateSrv.Dto;
using Application.Services.Order.RebateSrv.Iface;
using Application.Services.PansionSrvs.PansionReserveSrv.Iface;
using Application.Services.SchoolSrvs.SchoolReserveSrv.Iface;
using Application.Services.GroomerSrvs.GroomerReserveSrv.Iface;
using Application.Services.ClinicSrvs.ClinicReserveSrv.Iface;
using Application.Services.CoachSrvs.CoachReserveSrv.Iface;
using Application.Services.PastilAISrv.Iface;
using Application.Services.ConsultationSrvs.ConsultationPurchaseSrv.Iface;
using Application.Services.ProductSrvs.WalletSrv.Dto;
using Application.Services.ProductSrvs.WalletSrv.IFace;
using Application.Services.Setting.CodeSrv.Iface;
using Application.Services.TripSrv.TripSrv.Iface;
using Application.Services.TripSrv.TripSrv.Dto;
using AutoMapper;
using Entities.Entities;
using Entities.Entities.PastilAIField;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Persistence.Interface;
using System;
using System.Data;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Application.Services.Order.PaymentSrv
{
    public class PaymentService : CommonSrv<Payment, PaymentDto>, IPaymentService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly IMerchantService _merchantService;
        private readonly IProductOrderService _productOrderService;
        private readonly IWalletService _walletService;
        private readonly ICodeService _codeService;
        private readonly ITripService _tripService;
        private readonly ICargoService _cargoService;
        private readonly IPansionReserveService _pansionReserve;
        private readonly ISchoolReserveService _schoolReserve;
        private readonly IGroomerReserveService _groomerReserve;
        private readonly IClinicReserveService _clinicReserve;
        private readonly ICoachReserveService _coachReserve;
        private readonly IPastilAiSubscriptionActivator _pastilAiSubscriptionActivator;
        private readonly IConsultationPurchaseActivator _consultationPurchaseActivator;
        private readonly IRebateService _rebateService;
        private readonly IConfiguration _configuration;
        private readonly IPaymentTestModeService _paymentTestModeService;
        private readonly ICurrentUserHelper _currentUserHelper;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly ILogger<PaymentService> _logger;
        private readonly Application.Common.PostCommit.IPostCommitQueue _postCommit;

        public PaymentService(
            IDataBaseContext context,
            IMapper mapper,
            ICodeService codeService,
            IWalletService walletService,
            IMerchantService merchantService,
            IPansionReserveService pansionReserve,
            ISchoolReserveService schoolReserve,
            IGroomerReserveService groomerReserve,
            IClinicReserveService clinicReserve,
            ICoachReserveService coachReserve,
            IProductOrderService productOrderService,
            ITripService tripService,
            ICargoService cargoService,
            IPastilAiSubscriptionActivator pastilAiSubscriptionActivator,
            IConsultationPurchaseActivator consultationPurchaseActivator,
            IRebateService rebateService,
            IPaymentTestModeService paymentTestModeService,
            ICurrentUserHelper currentUserHelper,
            IHttpContextAccessor httpContextAccessor,
            IConfiguration configuration,
            ILogger<PaymentService> logger,
            Application.Common.PostCommit.IPostCommitQueue postCommit)
            : base(context, mapper)
        {
            _postCommit = postCommit;
            _context = context;
            this.mapper = mapper;
            _merchantService = merchantService;
            _productOrderService = productOrderService;
            _walletService = walletService;
            _codeService = codeService;
            _tripService = tripService;
            _cargoService = cargoService;
            _pansionReserve = pansionReserve;
            _schoolReserve = schoolReserve;
            _groomerReserve = groomerReserve;
            _clinicReserve = clinicReserve;
            _coachReserve = coachReserve;
            _pastilAiSubscriptionActivator = pastilAiSubscriptionActivator;
            _consultationPurchaseActivator = consultationPurchaseActivator;
            _rebateService = rebateService;
            _paymentTestModeService = paymentTestModeService;
            _currentUserHelper = currentUserHelper;
            _httpContextAccessor = httpContextAccessor;
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<BaseResultDto> InsertWalletPaymentAsyncDto(PaymentStartDto dto)
        {
            if (!Application.Services.ProductSrvs.WalletSrv.WalletChargeRules.IsValid(dto.Amount))
            {
                return new BaseResultDto(false, string.Format(
                    Resource.Pattern.WalletChargeAmountOutOfRange,
                    Application.Services.ProductSrvs.WalletSrv.WalletChargeRules.MinAmount.ToString("N0", System.Globalization.CultureInfo.InvariantCulture),
                    Application.Services.ProductSrvs.WalletSrv.WalletChargeRules.MaxAmount.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)));
            }

            var paymentTypeWallet = await _codeService.GetByLabelAsync(
                PaymentTypeEnum.PaymentType_Wallet.ToString());

            dto.IsOnline = true;
            ScopePaymentTarget(dto, PaymentCallbackTypeEnum.Wallet, null);
            dto.TypeId = paymentTypeWallet.Id;
            dto.CallBackTypeLabel = PaymentCallbackTypeEnum.Wallet.ToString();
            dto.CallBackId = null;
            dto.GrossAmount = dto.Amount;
            dto.RebateAmount = 0;
            dto.WalletAmount = 0;

            return await StartPayment(dto);
        }

        public async Task<BaseResultDto> StartPayment(PaymentStartDto dto)
        {
            Payment item = null;

            try
            {
                if (!TryGetIdempotencyKey(out var idempotencyKey, out var idempotencyError))
                    return new BaseResultDto(false, idempotencyError);

                // این فیلدها را فقط سرور و درگاه پر می‌کنند؛ مقداری که کلاینت در بدنه‌ی PaymentStartDto فرستاده دور ریخته می‌شود
                dto.PaymentCode = null;
                dto.PaymentUrl = null;
                dto.PaymentIsLink = false;
                dto.IsTestMode = false;
                dto.TestSuccessUrl = null;
                dto.TestFailureUrl = null;
                dto.CallbackUrl = null;
                dto.GatewayToken = null;
                dto.Merchant = null;

                dto.GrossAmount = dto.GrossAmount > 0
                    ? dto.GrossAmount
                    : dto.Amount + dto.RebateAmount + dto.WalletAmount;
                var isInternalSettlement = dto.Amount <= 0 &&
                    (dto.WalletAmount > 0 || dto.RebateAmount > 0) &&
                    Math.Abs(dto.GrossAmount - dto.RebateAmount - dto.WalletAmount) <= 0.01;

                if (!isInternalSettlement)
                    dto.MerchantId = await ResolveCheckoutMerchantAsync(dto.MerchantId);
                if (!isInternalSettlement && dto.CallBackTypeLabel == TransferSettlementService.CallbackLabel && (_paymentTestModeService.IsEnabled ||
                    await _context.Merchants.AsNoTracking().AnyAsync(m => m.Id == dto.MerchantId && m.BankId == (long)MerchantEnum.pastilTest)))
                    return new(false, "برای پرداخت اختلاف رزرو، درگاه واقعی را انتخاب کنید.");

                var minimumAmount = PaymentAmountHelper.MinimumGatewayAmount;
                if (!isInternalSettlement && dto.MerchantId > 0 &&
                    await _context.Merchants.AsNoTracking().AnyAsync(s =>
                        s.Id == dto.MerchantId.Value && s.BankId == (long)Common.Enumerable.MerchantEnum.parsian))
                    minimumAmount = PaymentAmountHelper.MinimumParsianAmount;

                if (!isInternalSettlement && dto.Amount < minimumAmount && !_paymentTestModeService.IsEnabled)
                {
                    return new BaseResultDto(
                        false,
                        string.Format(Resource.Pattern.AmountsLessT1CannotPaid, minimumAmount));
                }

                if (dto.UserId == null || dto.UserId <= 0 ||
                    !await _context.Users.AsNoTracking().AnyAsync(s => s.Id == dto.UserId.Value))
                {
                    return new BaseResultDto(false, Resource.Notification.UserNotFound);
                }
                if (!isInternalSettlement && (!dto.MerchantId.HasValue || dto.MerchantId.Value <= 0))
                    return new BaseResultDto(false, Resource.Notification.PleaseSelectTheMerchant);

                // Public gateways follow the automatic policy; test/other IDs still
                // pass the same authorization rules as the public merchant list.
                if (!isInternalSettlement)
                {
                    var payer = _currentUserHelper.CurrentUser;
                    if (payer != null && payer.UserId != dto.UserId.Value)
                        payer = null;
                    var allowedBankIds = Application.Services.Order.MerchantSrv.MerchantGatewayRules.AllowedBankIds(payer);
                    var merchantAllowed = await _context.Merchants.AsNoTracking()
                        .AnyAsync(s => s.Id == dto.MerchantId.Value && s.Active && allowedBankIds.Contains(s.BankId));
                    if (!merchantAllowed)
                        return new BaseResultDto(false, Resource.Notification.PleaseSelectTheMerchant);
                }

                await using var createTransaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
                if (dto.CallBackTypeLabel == TransferSettlementService.CallbackLabel &&
                    TransferSettlementService.ParseTarget(dto.CallBackId, out var kind, out var reserveId, out _))
                    await _context.AcquireTransactionLockAsync($"reserve-edit:{kind}:{reserveId}");
                if (idempotencyKey != null)
                {
                    var existingPayment = await _context.Payments.AsNoTracking()
                        .FirstOrDefaultAsync(s => s.IdempotencyKey == idempotencyKey);
                    if (existingPayment != null)
                    {
                        await createTransaction.RollbackAsync();
                        if (!await IsSameCheckoutAsync(existingPayment, dto))
                            return new BaseResultDto(false, Resource.Notification.PaymentIdempotencyKeyAlreadyUsedForDifferentCheckout);
                        if (dto.CallBackTypeLabel == TransferSettlementService.CallbackLabel &&
                            (existingPayment.IsSuccess == false || existingPayment.IsSuccess == null &&
                             existingPayment.CreateDate < DateTime.Now - PaymentAttemptRules.PendingAttemptLifetime))
                            return new BaseResultDto(false, Resource.Notification.PaymentPreviousCheckoutAttemptFailed);

                        return CreateIdempotentReplayResult(existingPayment);
                    }
                }

                if (VenueKind(dto.CallBackTypeLabel) is { } venueKind)
                {
                    await _context.AcquireTransactionLockAsync($"reserve-edit:{venueKind}:{dto.CallBackId}");
                }

                if (!string.IsNullOrWhiteSpace(dto.CallBackTypeLabel) &&
                    !string.IsNullOrWhiteSpace(dto.CallBackId))
                {
                    if (dto.CallBackTypeLabel == TransferSettlementService.CallbackLabel)
                    {
                        var check = await new TransferSettlementService(_context).VerifyAsync(dto.CallBackId, dto.UserId.Value, dto.GrossAmount, true);
                        if (!check.IsSuccess) return check;
                    }
                    // تلاش نیمه‌کاره‌ی قبلی همین هدف (برگشت از درگاه بدون پرداخت / نرسیدن به درگاه) کاربر را قفل نمی‌کند:
                    // کنار گذاشته می‌شود و پرداخت تازه با لینک درگاه تازه ساخته می‌شود. (تکرار همان درخواست با همان
                    // Idempotency-Key بالاتر همان لینک قبلی را برمی‌گرداند و به این‌جا نمی‌رسد.)
                    // فقط پرداخت موفق («قبلاً پرداخت شده») یا callbackِ در حال verify (چند ثانیه) جلوی تلاش تازه را می‌گیرد.
                    var targetState = await PaymentAttemptRules.ReleaseForRetryAsync(_context, dto.CallBackTypeLabel, dto.CallBackId);
                    if (targetState != PaymentAttemptRules.TargetState.Free)
                    {
                        await createTransaction.RollbackAsync();
                        return targetState == PaymentAttemptRules.TargetState.Paid
                            ? PaymentAttemptRules.AlreadyPaid(Resource.Notification.PaymentTargetAlreadyPaid, dto.CallBackTypeLabel, dto.CallBackId)
                            : new BaseResultDto(false, Resource.Notification.PaymentPreviousAttemptVerifying);
                    }
                }

                if (dto.CallBackTypeLabel is nameof(PaymentCallbackTypeEnum.ClinicReserve)
                    or nameof(PaymentCallbackTypeEnum.CoachReserve) or nameof(PaymentCallbackTypeEnum.GroomerReserve))
                {
                    var venueType = Enum.Parse<PaymentCallbackTypeEnum>(dto.CallBackTypeLabel);
                    var snapshot = new Payment
                    {
                        UserId = dto.UserId.Value,
                        IsOnline = true,
                        Amount = dto.Amount,
                        GrossAmount = dto.GrossAmount,
                        WalletAmount = dto.WalletAmount,
                        RebateAmount = dto.RebateAmount,
                        RebateId = dto.RebateId
                    };
                    var venueId = long.Parse(dto.CallBackId);
                    var quote = await ValidateVenuePaymentSnapshotAsync(snapshot, venueType, venueId, dto.VenuePetResanDraft, dto.VenueWalletRequested);
                    if (!quote.IsSuccess)
                        return quote;
                }

                var rebateCheck = await ValidateRebateForPaymentAsync(dto.RebateId, dto.UserId.Value, dto.CallBackTypeLabel, dto.CallBackId);
                if (!rebateCheck.IsSuccess)
                    return rebateCheck;
                if (dto.VenueWalletRequested.HasValue)
                    await SetVenueWalletContributionAsync(Enum.Parse<PaymentCallbackTypeEnum>(dto.CallBackTypeLabel),
                        long.Parse(dto.CallBackId), dto.WalletAmount);

                item = mapper.Map<Payment>(dto);
                if (dto.VenuePetResanDraft != null)
                    item.VenuePetResanDraft = JsonSerializer.Serialize(dto.VenuePetResanDraft);
                dto.VenuePetResan = null;
                item.CreateDate = DateTime.Now;
                item.IsOnline = true;
                item.IdempotencyKey = idempotencyKey;
                item.PaymentCode = await CreateUniquePaymentCodeAsync();
                item.CallbackToken = isInternalSettlement
                    ? null
                    : Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                if (isInternalSettlement)
                {
                    item.IsSuccess = true;
                    item.GatewayStatus = "WALLET_APPROVED";
                }

                // Opt-in only after the additive table is installed. The claim never determines
                // the purchase owner; it must match the already validated target's real Vendor.
                await _context.Payments.AddAsync(item);
                if (_configuration.GetValue<bool>("AnalyticsAttribution:Enabled"))
                {
                    var attribution = await Application.Common.Analytics.PaymentAttributionCapture.CreateAsync(_context, item,
                        _httpContextAccessor.HttpContext?.Request.Headers[Application.Common.Analytics.AttributionRules.HeaderName].ToString());
                    if (attribution != null) _context.Set<PaymentLinkAttribution>().Add(attribution);
                }
                // Independent opt-in; existing deployments do not query or write the optional table.
                // Capture context only at creation, never on replay, gateway callback or settlement.
                if (_configuration.GetValue<bool>("AnalyticsAttribution:CaptureSession"))
                {
                    var context = await Application.Common.Analytics.PaymentAnalyticsContextCapture.CreateAsync(_context, item,
                        _httpContextAccessor.HttpContext?.Request.Headers[Application.Common.Analytics.PaymentAnalyticsContextRules.HeaderName].ToString(),
                        _httpContextAccessor.HttpContext?.User?.Identity?.IsAuthenticated == true,
                        _currentUserHelper.CurrentUser?.UserId ?? 0, DateTimeOffset.UtcNow);
                    if (context != null) _context.Set<PaymentAnalyticsContext>().Add(context);
                }
                await _context.SaveChangesAsync();
                await createTransaction.CommitAsync();

                dto.PaymentId = item.Id;
                dto.PaymentCode = item.PaymentCode;
                if (isInternalSettlement)
                {
                    var applyResult = await ApplyAndMapPaymentAsync(item);
                    return new BaseResultDto<PaymentStartDto>(
                        applyResult.IsSuccess,
                        applyResult.Messages,
                        dto);
                }

                var paymentBaseUrl = _configuration["Urls:PaymentBaseUrl"]?.TrimEnd('/');

                if (string.IsNullOrWhiteSpace(paymentBaseUrl))
                {
                    item.IsSuccess = false;
                    item.Description = "Payment callback base URL is not configured.";
                    await _context.SaveChangesAsync();
                    return new BaseResultDto(false, item.Description);
                }

                // توکن داخل مسیر (نه query): هر درگاه پارامترهای خودش را بی‌دردسر به انتهای آدرس اضافه می‌کند.
                // شکل قدیمی ?callbackToken= هم در CallbackController پذیرفته می‌شود (پرداخت‌های در جریانِ قبل از انتشار).
                dto.CallbackUrl = $"{paymentBaseUrl}/callback/{item.Id}/{item.CallbackToken}";
                var startResult = await _merchantService.StartAsync(dto);

                // Callback and reconciliation must use the provider that actually issued the token.
                item.MerchantId = dto.MerchantId;
                item.PaymentUrl = dto.PaymentUrl;
                item.PaymentIsLink = dto.PaymentIsLink;
                item.Token = dto.GatewayToken;
                _context.Payments.Update(item);
                await _context.SaveChangesAsync();

                if (!startResult.IsSuccess)
                {
                    item.IsSuccess = false;
                    item.Description = $"{Resource.Notification.ErrorOnStartPayment}:" +
                        string.Join(" | ", startResult.Messages.Select(message => message.Item1));
                    _context.Payments.Update(item);
                    await _context.SaveChangesAsync(true);
                }

                if (startResult.IsSuccess && _paymentTestModeService.IsEnabled)
                {
                    var testCallbackResult = await _merchantService.CallbackAsync(item);
                    if (!testCallbackResult.IsSuccess)
                    {
                        await HandleFailedPaymentAsync(item);
                        return new BaseResultDto<PaymentStartDto>(
                            false,
                            testCallbackResult.Messages,
                            dto);
                    }

                    var applyResult = await ApplyAndMapPaymentAsync(item);
                    return new BaseResultDto<PaymentStartDto>(
                        applyResult.IsSuccess,
                        applyResult.Messages,
                        dto);
                }

                return startResult;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Payment start failed for payment {PaymentId} and callback target {CallbackType}/{CallbackId}.",
                    item?.Id,
                    dto.CallBackTypeLabel,
                    dto.CallBackId);

                if (item != null && item.IsSuccess == null)
                {
                    item.IsSuccess = false;
                    item.Description = "START_PAYMENT_FAILED";
                    await _context.SaveChangesAsync();
                }

                // جزئیات exception فقط در لاگ بالا؛ به کاربر/کلاینت پیام عمومی
                return new BaseResultDto(false, Resource.Notification.Unsuccess);
            }
        }

        public async Task<BaseResultDto<ManualPaymentVDto>> InsertManualPaymentAsync(ManualPaymentDto dto)
        {
            try
            {
                return await InsertManualPaymentInternalAsync(dto);
            }
            catch (Exception)
            {
                return new BaseResultDto<ManualPaymentVDto>(false, Resource.Notification.Unsuccess, null);
            }
        }

        private async Task<BaseResultDto<ManualPaymentVDto>> InsertManualPaymentInternalAsync(ManualPaymentDto dto)
        {
            if (dto == null || !dto.TargetType.HasValue)
            {
                return new BaseResultDto<ManualPaymentVDto>(false, Resource.Notification.InvalidData, null);
            }
            if (string.IsNullOrWhiteSpace(dto.RefNumber) || string.IsNullOrWhiteSpace(dto.Description))
                return new BaseResultDto<ManualPaymentVDto>(false, Resource.Notification.InvalidData, null);

            if (dto.FileId.HasValue && !await _context.Files.AnyAsync(s => s.Id == dto.FileId.Value))
            {
                return new BaseResultDto<ManualPaymentVDto>(false, Resource.Notification.FileCanNotBeFound, null);
            }

            var refNumber = dto.RefNumber?.Trim();
            if (!string.IsNullOrWhiteSpace(refNumber) &&
                await _context.Payments.AnyAsync(s => !s.IsOnline && s.IsSuccess == true && s.RefNumber == refNumber))
            {
                return new BaseResultDto<ManualPaymentVDto>(false, Resource.Notification.PaymentRefNumberAlreadyUsedForSuccessfulPayment, null);
            }

            var targetResult = await ResolveManualPaymentTargetAsync(dto);
            if (!targetResult.IsSuccess)
            {
                return new BaseResultDto<ManualPaymentVDto>(false, targetResult.Error, null);
            }

            if (targetResult.Amount <= 0)
            {
                return new BaseResultDto<ManualPaymentVDto>(false, Resource.Notification.AmountNotCorrect, null);
            }

            var typeLabel = GetPaymentTypeLabel(dto.TargetType.Value);
            var typeId = await _context.Codes.AsNoTracking()
                .Where(s => s.Label == typeLabel && s.Active)
                .Select(s => (long?)s.Id)
                .FirstOrDefaultAsync();

            if (!typeId.HasValue)
            {
                return new BaseResultDto<ManualPaymentVDto>(false, Resource.Notification.PaymentTypeNotConfiguredInSystem, null);
            }

            PastilAiSubscription subscription = null;
            if (dto.TargetType == PaymentCallbackTypeEnum.PastilAI)
            {
                subscription = new PastilAiSubscription
                {
                    UserId = targetResult.UserId,
                    PlanId = targetResult.PlanId.Value,
                    Status = PastilAiSubscriptionStatus.PendingPayment,
                    PriceSnapshot = (decimal)targetResult.Amount,
                    CreateDateUtc = DateTime.UtcNow
                };
                await _context.PastilAiSubscriptions.AddAsync(subscription);
                await _context.SaveChangesAsync();
                targetResult.ReferenceId = subscription.Id.ToString();
            }

            var paymentCreateDate = DateTime.Now;
            var payment = new Entities.Entities.Payment
            {
                PaymentCode = await CreateUniquePaymentCodeAsync(),
                MerchantId = null,
                ProductOrderId = dto.TargetType == PaymentCallbackTypeEnum.ProductOrder ? targetResult.ReferenceId : null,
                TripId = dto.TargetType == PaymentCallbackTypeEnum.Trip ? ParseNullableLong(targetResult.ReferenceId) : null,
                CargoId = dto.TargetType == PaymentCallbackTypeEnum.Cargo ? ParseNullableLong(targetResult.ReferenceId) : null,
                RefNumber = refNumber,
                Amount = targetResult.Amount,
                GrossAmount = targetResult.Amount + targetResult.RebateAmount,
                RebateAmount = targetResult.RebateAmount,
                RebateId = targetResult.RebateId,
                WalletAmount = 0,
                CreateDate = paymentCreateDate,
                Description = dto.Description?.Trim(),
                IsSuccess = true,
                IsOnline = false,
                FileId = dto.FileId,
                UserId = targetResult.UserId,
                ApprovedByUserId = _currentUserHelper.CurrentUser.UserId,
                ApprovedIp = _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString(),
                TypeId = typeId.Value,
                CallBackTypeLabel = dto.TargetType.Value.ToString(),
                CallBackId = targetResult.ReferenceId,
                GatewayStatus = "ManualApproved"
            };

            var venueKind = VenueKind(payment.CallBackTypeLabel);
            await using (var manualTransaction = venueKind != null
                ? await _context.BeginTransactionAsync(IsolationLevel.Serializable) : null)
            {
                if (manualTransaction != null)
                {
                    await _context.AcquireTransactionLockAsync($"reserve-edit:{venueKind}:{payment.CallBackId}");
                    var state = await PaymentAttemptRules.ReleaseForRetryAsync(_context, payment.CallBackTypeLabel, payment.CallBackId);
                    if (state != PaymentAttemptRules.TargetState.Free)
                        return new BaseResultDto<ManualPaymentVDto>(false, state == PaymentAttemptRules.TargetState.Paid
                            ? Resource.Notification.PaymentTargetAlreadyPaid : Resource.Notification.PaymentPreviousAttemptVerifying, null);
                    var type = Enum.Parse<PaymentCallbackTypeEnum>(payment.CallBackTypeLabel);
                    var snapshot = await ValidateVenuePaymentSnapshotAsync(payment, type, long.Parse(payment.CallBackId), null);
                    if (!snapshot.IsSuccess)
                        return new BaseResultDto<ManualPaymentVDto>(false, snapshot.Messages, null);
                    var rebateCheck = await ValidateRebateForPaymentAsync(payment.RebateId, payment.UserId, payment.CallBackTypeLabel, payment.CallBackId);
                    if (!rebateCheck.IsSuccess)
                        return new BaseResultDto<ManualPaymentVDto>(false, rebateCheck.Messages, null);
                }

                await _context.Payments.AddAsync(payment);
                await _context.SaveChangesAsync();
                if (manualTransaction != null)
                    await manualTransaction.CommitAsync();
            }

            if (subscription != null)
            {
                subscription.PaymentId = payment.Id;
                await _context.SaveChangesAsync();
            }

            var callbackResult = await ApplyAndMapPaymentAsync(payment);
            if (!callbackResult.IsSuccess)
            {
                if (dto.TargetType == PaymentCallbackTypeEnum.PastilAI &&
                    long.TryParse(payment.CallBackId, out var subscriptionId))
                {
                    await _pastilAiSubscriptionActivator.MarkPaymentFailedAsync(subscriptionId, payment.Id);
                }

                payment.IsSuccess = false;
                payment.GatewayStatus = "ManualCallbackFailed";
                payment.Description = AppendDescription(payment.Description, Resource.Notification.PaymentApplyResultToTargetFailed);
                await _context.SaveChangesAsync();
                return new BaseResultDto<ManualPaymentVDto>(false, Resource.Notification.Unsuccess, MapManualPayment(payment, dto.TargetType.Value));
            }

            await MarkManualPaymentDateAsync(dto.TargetType.Value, payment.CallBackId);
            var result = MapManualPayment(payment, dto.TargetType.Value);
            result.TargetReferenceId = dto.ReferenceId;
            return new BaseResultDto<ManualPaymentVDto>(true, result);
        }

        public async Task<BaseResultDto<PaymentDto>> CallbackPayment(long paymentId, string callbackToken)
        {
            try
            {
                var payment = await FindAsync(paymentId);
                if (payment == null || !IsValidCallbackToken(payment.CallbackToken, callbackToken))
                {
                    return new BaseResultDto<PaymentDto>(
                        false,
                        Resource.Notification.Unsuccess,
                        null);
                }

                if (payment.AppliedDate.HasValue)
                {
                    return new BaseResultDto<PaymentDto>(true, await MapPaymentForDisplayAsync(payment));
                }

                if (payment.IsSuccess == null && payment.CreateDate < DateTime.Now - PaymentAttemptRules.PendingAttemptLifetime &&
                    !(payment.CallBackTypeLabel == TransferSettlementService.CallbackLabel &&
                        payment.GatewayStatus is PaymentAttemptRules.TransferBankPending or PaymentAttemptRules.TransferVerifyingPending or PaymentAttemptRules.VerifyingGatewayStatus))
                {
                    var expired = await _context.Payments.Where(p => p.Id == payment.Id && p.IsSuccess == null &&
                        p.GatewayStatus != PaymentAttemptRules.VerifyingGatewayStatus && p.GatewayStatus != PaymentAttemptRules.TransferBankPending &&
                        p.GatewayStatus != PaymentAttemptRules.TransferVerifyingPending)
                        .ExecuteUpdateAsync(s => s.SetProperty(p => p.IsSuccess, false).SetProperty(p => p.GatewayStatus, "EXPIRED"));
                    await _context.Entry(payment).ReloadAsync();
                    if (expired > 0) return new BaseResultDto<PaymentDto>(false, Resource.Notification.Unsuccess, await MapPaymentForDisplayAsync(payment));
                }

                if (payment.IsSuccess == false)
                {
                    // درگاهِ یک تلاش کنارگذاشته‌شده پرداخت شد: verify نمی‌شود تا بانک مبلغ را برگرداند؛ کاربر باید دلیلش را بداند
                    var failMessage = payment.GatewayStatus == PaymentAttemptRules.SupersededGatewayStatus
                        ? Resource.Notification.PaymentAttemptSuperseded
                        : payment.GatewayStatus == "REFUND_PENDING_ADMIN"
                            ? "بازپرداخت رزرو در انتظار تأیید ادمین است."
                        : payment.GatewayStatus == "REFUND_REJECTED_ADMIN"
                            ? "درخواست بازپرداخت رزرو رد شده است؛ جزئیات را از پشتیبانی پیگیری کنید."
                        : payment.GatewayStatus == RefundedToWalletStatus
                            ? Resource.Notification.PaymentRefundedToWallet
                            : payment.GatewayStatus == ReversedStatus
                                ? Resource.Notification.PaymentReversedToCard
                                : payment.GatewayStatus == ReverseUnknownStatus
                                    ? Resource.Notification.PaymentReverseInReview
                                    : Resource.Notification.Unsuccess;
                    return new BaseResultDto<PaymentDto>(
                        false,
                        failMessage,
                        await MapPaymentForDisplayAsync(payment));
                }

                if (payment.IsSuccess != true)
                {
                    // قبل از verify با بانک «در حال تأیید» علامت می‌خورد تا تلاش تازه‌ی هم‌زمانِ کاربر این پرداخت را کنار نگذارد
                    // (وگرنه بانک پول را قطعی می‌کرد و پرداختِ کنارگذاشته روی رزرو/سفارش اعمال نمی‌شد).
                    if (!await PaymentAttemptRules.TryMarkVerifyingAsync(_context, payment.Id))
                    {
                        // بین خواندن و علامت‌زدن، تلاش تازه‌ی کاربر این پرداخت را کنار گذاشت یا callback دیگری نتیجه را ثبت کرد
                        await _context.Entry(payment).ReloadAsync();
                        if (payment.AppliedDate.HasValue)
                            return new BaseResultDto<PaymentDto>(true, await MapPaymentForDisplayAsync(payment));
                        if (payment.IsSuccess != true)
                        {
                            if (payment.CallBackTypeLabel == TransferSettlementService.CallbackLabel && payment.IsSuccess == null)
                                return new BaseResultDto<PaymentDto>(false, TransferSettlementService.BankCheck,
                                    await MapPaymentForDisplayAsync(payment), (int)ResultCodeEnum.PaymentVerificationPending);
                            return new BaseResultDto<PaymentDto>(
                                false,
                                payment.GatewayStatus == PaymentAttemptRules.SupersededGatewayStatus
                                    ? Resource.Notification.PaymentAttemptSuperseded
                                    : Resource.Notification.Unsuccess,
                                await MapPaymentForDisplayAsync(payment));
                        }
                    }
                    else
                    {
                        BaseResultDto callbackResult;
                        try
                        {
                            callbackResult = await _merchantService.CallbackAsync(payment);
                        }
                        finally
                        {
                            // اگر نتیجه‌ای ثبت نشد (خطای تنظیمات/exception)، علامت برداشته می‌شود تا تلاش بعدی کاربر قفل نماند
                            await PaymentAttemptRules.ClearVerifyingAsync(_context, payment.Id);
                        }
                        if (!callbackResult.IsSuccess && callbackResult.Code == (int)ResultCodeEnum.PaymentVerificationPending)
                        {
                            // جواب بانک نرسید: پرداخت ناموفق نیست (پول ممکن است کسر شده باشد)؛ سفارش/کیف پول دست نمی‌خورد و
                            // job تطبیق بعد از چند دقیقه verify را دوباره می‌زند.
                            _logger.LogWarning("Payment {PaymentId} verification is pending (no definitive answer from the gateway).", payment.Id);
                            return new BaseResultDto<PaymentDto>(
                                false,
                                callbackResult.Messages,
                                await MapPaymentForDisplayAsync(payment),
                                (int)ResultCodeEnum.PaymentVerificationPending);
                        }
                        if (!callbackResult.IsSuccess)
                        {
                            await HandleFailedPaymentAsync(payment);
                            return new BaseResultDto<PaymentDto>(
                                false,
                                callbackResult.Messages,
                                await MapPaymentForDisplayAsync(payment));
                        }
                    }
                }

                return await ApplyAndMapPaymentAsync(payment);
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Payment callback failed while applying payment {PaymentId} to its target.",
                    paymentId);

                // استثنا ممکن است بعد از ثبت واقعی رخ داده باشد (مثلاً موقع ساخت پاسخ/اعلان‌ها): وضعیت ماندگار را از دیتابیس
                // می‌خوانیم و اگر پرداخت اعمال شده به کاربر «ناموفق» نشان نمی‌دهیم.
                try
                {
                    (_context as DbContext)?.ChangeTracker.Clear();
                    var durable = await _context.Payments.AsNoTracking().FirstOrDefaultAsync(s => s.Id == paymentId);
                    if (durable?.AppliedDate != null && IsValidCallbackToken(durable.CallbackToken, callbackToken))
                        return new BaseResultDto<PaymentDto>(true, await MapPaymentForDisplayAsync(durable));
                }
                catch (Exception recheckException)
                {
                    _logger.LogError(recheckException, "Re-checking payment {PaymentId} after a callback error failed.", paymentId);
                }
                return new BaseResultDto<PaymentDto>(false, Resource.Notification.Unsuccess, null);
            }
        }

        private async Task<BaseResultDto<PaymentDto>> ApplyAndMapPaymentAsync(
            Entities.Entities.Payment payment)
        {
            // کارهای جانبیِ ثبت‌شده‌ی تلاشِ قبلیِ ناموفق (مثلاً در job تطبیق که چند پرداخت را با یک scope می‌گذراند) نباید اجرا شوند
            _postCommit.Clear();
            // تا پایان اعمال، پوش‌هایی که داخل تراکنش فرستاده می‌شوند (مثلاً ثبت سفارش اکسپرس) به بعد از Commit می‌روند
            _postCommit.Activate();
            try
            {
                return await ApplyAndMapPaymentCoreAsync(payment);
            }
            finally
            {
                _postCommit.Deactivate();
            }
        }

        private async Task<BaseResultDto<PaymentDto>> ApplyAndMapPaymentCoreAsync(
            Entities.Entities.Payment payment)
        {
            var applyWatch = System.Diagnostics.Stopwatch.StartNew();
            await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            if (payment.CallBackTypeLabel == TransferSettlementService.CallbackLabel &&
                TransferSettlementService.ParseTarget(payment.CallBackId, out var kind, out var id, out _))
                await _context.AcquireTransactionLockAsync($"reserve-edit:{kind}:{id}");
            if (VenueKind(payment.CallBackTypeLabel) is { } venueKind)
            {
                await _context.AcquireTransactionLockAsync($"reserve-edit:{venueKind}:{payment.CallBackId}");
            }
            if (payment.CallBackTypeLabel == nameof(PaymentCallbackTypeEnum.ProductOrder) &&
                (payment.CallBackId ?? payment.ProductOrderId) is { Length: > 0 } orderId)
            {
                // Take an update lock before reading either the payment or the order. Two callbacks
                // for this order must not both take shared locks and then try to upgrade them.
                await _context.ProductOrders
                    .FromSqlInterpolated($"SELECT * FROM ProductOrders WITH (UPDLOCK, ROWLOCK) WHERE Id = {orderId}")
                    .AsNoTracking()
                    .Select(order => order.Id)
                    .SingleOrDefaultAsync();
            }
            // The callback path already tracked this entity before entering the
            // transaction. Reload it under Serializable isolation so a duplicate
            // callback cannot apply a stale, already-applied payment a second time.
            await _context.Entry(payment).ReloadAsync();
            var lockedPayment = payment;
            if (lockedPayment == null || lockedPayment.IsSuccess != true)
            {
                await transaction.RollbackAsync();
                return new BaseResultDto<PaymentDto>(false, Resource.Notification.Unsuccess, null);
            }

            if (lockedPayment.AppliedDate.HasValue)
            {
                await transaction.CommitAsync();
                return new BaseResultDto<PaymentDto>(true, await MapPaymentForDisplayAsync(lockedPayment));
            }

            // هر هدف فقط یک پرداخت اعمال‌شده دارد. پرداخت تأییدشده‌ی دوم برای همان هدف (پرداخت تکراری) قبلاً بی‌صدا «موفق» می‌شد
            // چون callback هدف برای موردِ پرداخت‌شده true برمی‌گرداند؛ حالا اعمال نمی‌شود و مبلغش به کیف پول برمی‌گردد.
            if (!string.IsNullOrWhiteSpace(lockedPayment.CallBackId) &&
                await _context.Payments.AsNoTracking().AnyAsync(s =>
                    s.Id != lockedPayment.Id &&
                    s.CallBackTypeLabel == lockedPayment.CallBackTypeLabel &&
                    s.CallBackId == lockedPayment.CallBackId &&
                    s.AppliedDate != null))
            {
                await transaction.RollbackAsync();
                var duplicateRefund = await RefundUnappliedAsync(lockedPayment);
                if (duplicateRefund != null)
                    return new BaseResultDto<PaymentDto>(false,
                        duplicateRefund == Resource.Notification.PaymentRefundedToWallet ? Resource.Notification.PaymentDuplicateRefundedToWallet : duplicateRefund,
                        await MapPaymentForDisplayAsync(lockedPayment));
                return new BaseResultDto<PaymentDto>(false, Resource.Notification.PaymentTargetAlreadyPaid, await MapPaymentForDisplayAsync(lockedPayment));
            }

            var venueTripDraft = ReadVenuePetResanDraft(lockedPayment);
            var snapshotValidation = await ValidatePaymentSnapshotAsync(lockedPayment, venueTripDraft);
            if (!snapshotValidation.IsSuccess)
            {
                await transaction.RollbackAsync();
                if (lockedPayment.CallBackTypeLabel == TransferSettlementService.CallbackLabel && lockedPayment.GatewayStatus == "WALLET_APPROVED")
                    await _context.Payments.Where(s => s.Id == lockedPayment.Id && s.AppliedDate == null)
                        .ExecuteUpdateAsync(s => s.SetProperty(p => p.IsSuccess, false).SetProperty(p => p.GatewayStatus, "WALLET_TARGET_FAILED"));
                var snapshotRefund = await RefundUnappliedAsync(lockedPayment);
                if (snapshotRefund != null)
                    return new BaseResultDto<PaymentDto>(false, snapshotRefund, await MapPaymentForDisplayAsync(lockedPayment));
                return new BaseResultDto<PaymentDto>(false, snapshotValidation.Messages, await MapPaymentForDisplayAsync(lockedPayment));
            }

            var applyResult = await ApplySuccessfulPaymentAsync(lockedPayment, venueTripDraft);
            if (!applyResult.IsSuccess)
            {
                await transaction.RollbackAsync();
                if (lockedPayment.GatewayStatus == "WALLET_APPROVED")
                {
                    await _context.Payments.Where(s => s.Id == lockedPayment.Id && s.AppliedDate == null)
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(s => s.IsSuccess, false)
                            .SetProperty(s => s.GatewayStatus, "WALLET_TARGET_FAILED"));
                }
                else if (await RefundUnappliedAsync(lockedPayment) is { } applyRefund)
                {
                    return new BaseResultDto<PaymentDto>(false, applyRefund, await MapPaymentForDisplayAsync(lockedPayment));
                }
                return new BaseResultDto<PaymentDto>(false, applyResult.Messages, await MapPaymentForDisplayAsync(lockedPayment));
            }

            var isTestPayment = lockedPayment.GatewayStatus?.StartsWith("TEST_") == true;
            if (isTestPayment)
                await MarkTestTargetSettledAsync(lockedPayment);

            lockedPayment.AppliedDate = DateTime.UtcNow;
            lockedPayment.GatewayStatus = isTestPayment
                ? "TEST_APPLIED"
                : "APPLIED";
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            // پیامک/پوش/اعلان‌های این پرداخت فقط بعد از Commit موفق و در پس‌زمینه می‌روند؛ کاربر منتظرشان نمی‌ماند
            _postCommit.Flush();
            if (applyWatch.ElapsedMilliseconds > 5000)
                _logger.LogWarning("Applying payment {PaymentId} ({Target}) took {Ms} ms.", lockedPayment.Id, lockedPayment.CallBackTypeLabel, applyWatch.ElapsedMilliseconds);

            return new BaseResultDto<PaymentDto>(
                true,
                applyResult.Messages,
                await MapPaymentForDisplayAsync(lockedPayment));
        }

        private const string GatewaySuccessStatus = "SUCCESS";
        private const string RefundedToWalletStatus = "REFUNDED_TO_WALLET";
        // برگشت وجه از طریق بانک (فعلاً پارسیان): در حال انجام / انجام شد / جواب قطعی نیامد (نیاز به پیگیری پشتیبانی)
        private const string ReversingStatus = "REVERSING";
        private const string ReversedStatus = "REVERSED";
        private const string ReverseUnknownStatus = "REVERSE_UNKNOWN";
        private const int ReconcileBatchSize = 50;
        // کاربر حداقل ۱۰ دقیقه فرصت دارد خودش از درگاه برگردد؛ بعد از عمر درگاه (۳۰ دقیقه) callback پرداخت را EXPIRED می‌کند
        // verify ناموفقِ job ذخیره نمی‌شود (کاربر ممکن است هنوز در درگاه باشد)، پس ۳ دقیقه امن است؛ job هر ۵ دقیقه اجرا می‌شود
        private static readonly TimeSpan ReconcileAfter = TimeSpan.FromMinutes(3);

        public async Task<int> ReconcileUnconfirmedAsync()
        {
            var now = DateTime.Now;
            var olderThan = now - ReconcileAfter;
            var newerThan = now - PaymentAttemptRules.PendingAttemptLifetime + TimeSpan.FromMinutes(1);
            var zarinpal = (long)Common.Enumerable.MerchantEnum.zarinpal;
            var stalledBefore = DateTime.UtcNow - PaymentAttemptRules.TransferVerifyLease;
            var ids = await _context.Payments.AsNoTracking()
                .Where(s => s.IsSuccess == null && s.AppliedDate == null &&
                            (s.GatewayStatus == null || s.GatewayStatus == PaymentAttemptRules.TransferBankPending ||
                             s.CallBackTypeLabel == TransferSettlementService.CallbackLabel && s.TransferVerificationStartedAt < stalledBefore &&
                                (s.GatewayStatus == PaymentAttemptRules.VerifyingGatewayStatus || s.GatewayStatus == PaymentAttemptRules.TransferVerifyingPending)) &&
                            s.IsOnline && s.Amount > 0 && s.Token != null && s.CallbackToken != null &&
                            s.CreateDate <= olderThan && (s.CreateDate >= newerThan ||
                                s.CallBackTypeLabel == TransferSettlementService.CallbackLabel && s.GatewayStatus != null) &&
                            s.Merchant.BankId == zarinpal)
                .OrderBy(s => s.Id)
                .Select(s => s.Id)
                .Take(ReconcileBatchSize)
                .ToListAsync();

            var applied = 0;
            // The bank result is durable before the business transaction. A stopped callback can leave money in between those steps.
            var verifiedTransfers = await _context.Payments.AsNoTracking()
                .Where(p => p.CallBackTypeLabel == TransferSettlementService.CallbackLabel && p.IsSuccess == true &&
                    p.AppliedDate == null && (p.GatewayStatus == GatewaySuccessStatus || p.GatewayStatus == "WALLET_APPROVED"))
                .OrderBy(p => p.Id).Select(p => p.Id).Take(ReconcileBatchSize).ToListAsync();
            foreach (var id in verifiedTransfers)
            {
                try
                {
                    var payment = await FindAsync(id);
                    if (payment?.IsSuccess == true && (await ApplyAndMapPaymentAsync(payment)).IsSuccess) applied++;
                }
                catch (Exception ex) { _logger.LogError(ex, "Applying confirmed transfer payment {PaymentId} failed.", id); }
                finally { (_context as DbContext)?.ChangeTracker.Clear(); }
            }
            foreach (var id in ids)
            {
                try
                {
                    var payment = await FindAsync(id);
                    if (payment == null || payment.IsSuccess != null)
                        continue;
                    // همان قفل callback: اگر کاربر همین لحظه برگشت، فقط یکی verify می‌کند و تلاش تازه کنارش نمی‌گذارد
                    if (!await PaymentAttemptRules.TryMarkVerifyingAsync(_context, payment.Id))
                        continue;

                    BaseResultDto verified;
                    try
                    {
                        verified = await _merchantService.ReconcileUnconfirmedAsync(payment);
                    }
                    finally
                    {
                        await PaymentAttemptRules.ClearVerifyingAsync(_context, payment.Id);
                    }
                    if (!verified.IsSuccess)
                        continue;

                    await _context.Entry(payment).ReloadAsync();
                    var result = await ApplyAndMapPaymentAsync(payment);
                    if (result.IsSuccess)
                        applied++;
                    _logger.LogWarning(
                        "Payment {PaymentId} was paid at the gateway but its callback never arrived; reconciled (applied: {Applied}).",
                        id, result.IsSuccess);
                }
                catch (Exception exception)
                {
                    // یک پرداخت خراب بقیه را متوقف نمی‌کند؛ اجرای بعدی (تا پایان عمر درگاه) دوباره تلاش می‌کند
                    _logger.LogError(exception, "Reconciling unconfirmed payment {PaymentId} failed.", id);
                }
                finally
                {
                    // هر پرداخت با context تمیز؛ موجودیت‌های tracked پرداخت قبلی در ذخیره‌ی بعدی نمی‌آیند
                    (_context as DbContext)?.ChangeTracker.Clear();
                }
            }
            return applied;
        }

        // پرداخت تأییدشده‌ای که اعمال نشد: اول (فقط پارسیان) برگشت وجه به کارت از طریق بانک — مستند پارسیان این را الزامی می‌داند —
        // و اگر بانک قطعاً رد کرد یا درگاه پشتیبانی نمی‌کند، برگشت به کیف پول. خروجی پیام کاربر است؛ null = هیچ برگشتی انجام نشد.
        private async Task<string> RefundUnappliedAsync(Entities.Entities.Payment payment)
        {
            if (payment.GatewayStatus != GatewaySuccessStatus || !payment.IsOnline || payment.Amount <= 0 || payment.AppliedDate.HasValue)
                return null;

            var reversal = await TryReverseAtBankAsync(payment);
            if (reversal != null)
                return reversal;
            return await RefundUnappliedToWalletAsync(payment)
                ? ReservationRefundKind(payment) != null ? "بازپرداخت رزرو در انتظار تأیید ادمین است." : Resource.Notification.PaymentRefundedToWallet
                : null;
        }

        private async Task<string> TryReverseAtBankAsync(Entities.Entities.Payment payment)
        {
            var isParsian = await _context.Payments.AsNoTracking()
                .AnyAsync(s => s.Id == payment.Id && s.Merchant.BankId == (long)Common.Enumerable.MerchantEnum.parsian);
            if (!isParsian)
                return null;

            // اعمالِ rollback‌شده ممکن است موجودیت‌های tracked نیمه‌کاره گذاشته باشد
            _context.Entry(payment).Context.ChangeTracker.Clear();

            // claim: فقط یک درخواست هم‌زمان برگشت می‌زند؛ تماس بانک بیرون از تراکنش دیتابیس است
            var claimed = await _context.Payments
                .Where(s => s.Id == payment.Id && s.IsSuccess == true && s.AppliedDate == null && s.GatewayStatus == GatewaySuccessStatus)
                .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.GatewayStatus, ReversingStatus));
            if (claimed == 0)
                return null;

            BaseResultDto reverse;
            try
            {
                reverse = await _merchantService.ReverseAsync(payment);
            }
            catch (Exception exception)
            {
                // خطای پیش از تماس بانک (تنظیمات/رمزگشایی): برگشت انجام نشده، کیف پول جایگزین است
                _logger.LogError(exception, "Reversing payment {PaymentId} at the bank failed before reaching the gateway.", payment.Id);
                reverse = new BaseResultDto(false);
            }

            if (reverse.IsSuccess || reverse.Code == (int)ResultCodeEnum.PaymentVerificationPending)
            {
                var status = reverse.IsSuccess ? ReversedStatus : ReverseUnknownStatus;
                await _context.Payments.Where(s => s.Id == payment.Id && s.GatewayStatus == ReversingStatus)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(s => s.IsSuccess, false)
                        .SetProperty(s => s.GatewayStatus, status));
                payment.IsSuccess = false;
                payment.GatewayStatus = status;
                if (reverse.IsSuccess)
                {
                    _logger.LogWarning(
                        "Verified payment {PaymentId} ({CallbackType}/{CallbackId}) could not be applied; {Amount} reversed to the card at the bank.",
                        payment.Id, payment.CallBackTypeLabel, payment.CallBackId, payment.Amount);
                    return Resource.Notification.PaymentReversedToCard;
                }
                // ممکن است برگشت انجام شده باشد: کیف پول شارژ نمی‌شود تا پول دوبار برنگردد؛ پشتیبانی با گزارش فروش پارسیان تطبیق می‌دهد
                _logger.LogError(
                    "Reversing payment {PaymentId} ({CallbackType}/{CallbackId}, {Amount}) got no definitive answer; status {Status} needs manual reconciliation.",
                    payment.Id, payment.CallBackTypeLabel, payment.CallBackId, payment.Amount, ReverseUnknownStatus);
                return Resource.Notification.PaymentReverseInReview;
            }

            // بانک قطعاً رد کرد (مثلاً گذشتن مهلت برگشت): پول نزد ما است و به کیف پول برمی‌گردد
            await _context.Payments.Where(s => s.Id == payment.Id && s.GatewayStatus == ReversingStatus)
                .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.GatewayStatus, GatewaySuccessStatus));
            _logger.LogWarning("Bank reversal of payment {PaymentId} was refused ({Reason}); falling back to wallet refund.", payment.Id, reverse.Messages);
            return null;
        }

        // بانک پول را قطعی کرده ولی اعمال روی هدف شکست خورد (مبلغ هدف عوض شده، کیف پول کافی نبود، هدف لغو شد، ...):
        // به‌جای رها کردن پولِ گرفته‌شده، کل مبلغ درگاه یک‌بار (ردیف دفتر PaymentRefund:{id}) به کیف پول کاربر برمی‌گردد و پرداخت
        // IsSuccess=false می‌شود تا هدف دوباره قابل پرداخت باشد و این پرداخت هرگز بعداً اعمال نشود. فقط درگاه واقعی (نه TEST_ / کیف پول).
        // exception (خطای گذرا) به این‌جا نمی‌رسد: بالا می‌رود تا رفرش صفحه‌ی callback دوباره اعمال را امتحان کند.
        private async Task<bool> RefundUnappliedToWalletAsync(Entities.Entities.Payment payment)
        {
            if (payment.GatewayStatus != GatewaySuccessStatus || !payment.IsOnline || payment.Amount <= 0 || payment.AppliedDate.HasValue)
                return false;

            // اعمالِ rollback‌شده ممکن است موجودیت‌های tracked نیمه‌کاره (رزرو/سفارش) گذاشته باشد؛ SaveChanges بعدی نباید آن‌ها را ذخیره کند
            _context.Entry(payment).Context.ChangeTracker.Clear();

            var reservationKind = ReservationRefundKind(payment);
            var refundStatus = reservationKind == null ? RefundedToWalletStatus : "REFUND_PENDING_ADMIN";
            await using var refundTransaction = await _context.BeginTransactionAsync(IsolationLevel.Serializable);
            var claimed = await _context.Payments
                .Where(s => s.Id == payment.Id && s.IsSuccess == true && s.AppliedDate == null && s.GatewayStatus == GatewaySuccessStatus)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(s => s.IsSuccess, false)
                    .SetProperty(s => s.GatewayStatus, refundStatus));
            if (claimed == 0)
            {
                await refundTransaction.RollbackAsync();
                return false;
            }

            var ledgerName = $"PaymentRefund:{payment.Id}";
            var hasReservation = long.TryParse(payment.CallBackId, out var reservationId);
            if (payment.CallBackTypeLabel == TransferSettlementService.CallbackLabel)
                hasReservation = TransferSettlementService.ParseTarget(payment.CallBackId, out _, out reservationId, out _);
            if (reservationKind != null && hasReservation)
            {
                var queued = await new Application.Services.ReservationReviewSrv.ReservationRefundService(_context)
                    .QueueAsync(reservationKind, reservationId, payment.UserId, payment.Amount, ledgerName,
                        "پرداخت درگاه تأیید شد، اما به علت تغییر مبلغ، لغو یا انقضای رزرو قابل اعمال نبود.");
                if (!queued) { await refundTransaction.RollbackAsync(); return false; }
            }
            else if (reservationKind != null)
            {
                await refundTransaction.RollbackAsync();
                return false;
            }
            else if (!await _context.Wallets.AsNoTracking().AnyAsync(s => s.Name == ledgerName && s.UserId == payment.UserId && !s.Deleted))
            {
                var credit = await _walletService.InsertAsyncDto(new WalletDto
                {
                    Name = ledgerName,
                    Amount = payment.Amount,
                    IsIncrease = true,
                    UserId = payment.UserId,
                    PaymentId = payment.Id,
                    Painding = false
                });
                if (!credit.IsSuccess)
                {
                    await refundTransaction.RollbackAsync();
                    return false;
                }
            }

            await refundTransaction.CommitAsync();
            payment.IsSuccess = false;
            payment.GatewayStatus = refundStatus;
            _logger.LogWarning(
                "Verified payment {PaymentId} ({CallbackType}/{CallbackId}) could not be applied; {Amount} refund for user {UserId} is {RefundStatus}.",
                payment.Id, payment.CallBackTypeLabel, payment.CallBackId, payment.Amount, payment.UserId, refundStatus);
            return true;
        }

        private static string ReservationRefundKind(Entities.Entities.Payment payment) => payment.CallBackTypeLabel switch
        {
            "ClinicReserve" => "clinic", "CoachReserve" => "coach", "GroomerReserve" => "groomer",
            "PansionReserve" => "pansion", "SchoolReserve" => "school",
            TransferSettlementService.CallbackLabel when TransferSettlementService.ParseTarget(payment.CallBackId, out var kind, out _, out _) => kind,
            _ => null
        };

        // پرداخت تستی (درگاه تستی پاستیل / حالت تست) پول واقعی ندارد: هدفش «تسویه‌شده» علامت می‌خورد تا در تسویه‌ی
        // نماینده/فروشگاه سهمی بابتش پرداخت نشود. داخل تراکنش اعمال صدا زده می‌شود.
        private async Task MarkTestTargetSettledAsync(Entities.Entities.Payment payment)
        {
            var label = payment.CallBackTypeLabel;
            if (label == nameof(PaymentCallbackTypeEnum.ProductOrder))
            {
                var orderId = payment.CallBackId ?? payment.ProductOrderId;
                await _context.ProductOrders.Where(s => s.Id == orderId)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Permitted, true));
                return;
            }
            if (!long.TryParse(payment.CallBackId, out var targetId))
                return;
            switch (label)
            {

                case nameof(PaymentCallbackTypeEnum.PansionReserve):
                    await _context.PansionReserves.Where(s => s.Id == targetId)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Permitted, true));
                    break;
                case nameof(PaymentCallbackTypeEnum.SchoolReserve):
                    await _context.SchoolReserves.Where(s => s.Id == targetId)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Permitted, true));
                    break;
                case nameof(PaymentCallbackTypeEnum.GroomerReserve):
                    await _context.GroomerReserves.Where(s => s.Id == targetId)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Permitted, true));
                    break;

                case nameof(PaymentCallbackTypeEnum.ClinicReserve):
                    await _context.ClinicReserves.Where(s => s.Id == targetId)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Permitted, true));
                    break;
                case nameof(PaymentCallbackTypeEnum.CoachReserve):
                    await _context.CoachReserves.Where(s => s.Id == targetId)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Permitted, true));
                    break;
                case nameof(PaymentCallbackTypeEnum.ConsultationPurchase):
                    await _context.ConsultationPurchases.Where(s => s.Id == targetId)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.Permitted, true));
                    break;
            }
        }

        private async Task<PaymentDto> MapPaymentForDisplayAsync(Entities.Entities.Payment payment)
        {
            var dto = mapper.Map<PaymentDto>(payment);
            long.TryParse(payment.CallBackId, out var tripReferenceId);
            dto.ReferenceCode = payment.CallBackTypeLabel switch
            {
                TransferSettlementService.CallbackLabel => await new TransferSettlementService(_context).ReferenceCodeAsync(payment.CallBackId),
                nameof(PaymentCallbackTypeEnum.ProductOrder) =>
                    payment.ProductOrder?.OrderCode ?? await _context.ProductOrders.AsNoTracking()
                        .Where(item => item.Id == (payment.CallBackId ?? payment.ProductOrderId))
                        .Select(item => item.OrderCode)
                        .FirstOrDefaultAsync(),

                nameof(PaymentCallbackTypeEnum.Trip) =>
                    await _context.Trips.AsNoTracking()
                        .Where(item => item.Id == (payment.TripId ?? tripReferenceId))
                        .Select(item => item.ReserveCode)
                        .FirstOrDefaultAsync(),
                nameof(PaymentCallbackTypeEnum.PansionReserve) when long.TryParse(payment.CallBackId, out var pansionReserveId) =>
                    await _context.PansionReserves.AsNoTracking()
                        .Where(item => item.Id == pansionReserveId)
                        .Select(item => item.ReserveCode)
                        .FirstOrDefaultAsync(),
                nameof(PaymentCallbackTypeEnum.ConsultationPurchase) when long.TryParse(payment.CallBackId, out var consultationPurchaseRefId) =>
                    await _context.ConsultationPurchases.AsNoTracking()
                        .Where(item => item.Id == consultationPurchaseRefId)
                        .Select(item => item.PurchaseCode)
                        .FirstOrDefaultAsync(),
                nameof(PaymentCallbackTypeEnum.GroomerReserve) when long.TryParse(payment.CallBackId, out var groomerReserveId) =>
                    await _context.GroomerReserves.AsNoTracking()
                        .Where(item => item.Id == groomerReserveId)
                        .Select(item => item.ReserveCode)
                        .FirstOrDefaultAsync(),

                nameof(PaymentCallbackTypeEnum.ClinicReserve) when long.TryParse(payment.CallBackId, out var clinicReserveId) =>
                    await _context.ClinicReserves.AsNoTracking()
                        .Where(item => item.Id == clinicReserveId)
                        .Select(item => item.ReserveCode)
                        .FirstOrDefaultAsync(),
                nameof(PaymentCallbackTypeEnum.CoachReserve) when long.TryParse(payment.CallBackId, out var coachReserveId) =>
                    await _context.CoachReserves.AsNoTracking()
                        .Where(item => item.Id == coachReserveId)
                        .Select(item => item.ReserveCode)
                        .FirstOrDefaultAsync(),
                nameof(PaymentCallbackTypeEnum.SchoolReserve) when long.TryParse(payment.CallBackId, out var schoolReserveId) =>
                    await _context.SchoolReserves.AsNoTracking()
                        .Where(item => item.Id == schoolReserveId)
                        .Select(item => item.ReserveCode)
                        .FirstOrDefaultAsync(),
                _ => null
            };
            return dto;
        }

        private static bool IsValidCallbackToken(string expectedToken, string callbackToken)
        {
            if (string.IsNullOrWhiteSpace(expectedToken) || string.IsNullOrWhiteSpace(callbackToken))
                return false;

            var expectedBytes = Encoding.UTF8.GetBytes(expectedToken);
            var actualBytes = Encoding.UTF8.GetBytes(callbackToken.Trim());
            return expectedBytes.Length == actualBytes.Length &&
                   CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
        }

        private async Task HandleFailedPaymentAsync(Entities.Entities.Payment payment)
        {
            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.PastilAI.ToString() &&
                long.TryParse(payment.CallBackId, out var subscriptionId))
            {
                await _pastilAiSubscriptionActivator.MarkPaymentFailedAsync(subscriptionId, payment.Id);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.ConsultationPurchase.ToString() &&
                long.TryParse(payment.CallBackId, out var consultationPurchaseId))
            {
                await _consultationPurchaseActivator.MarkPaymentFailedAsync(consultationPurchaseId, payment.Id);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.ProductOrder.ToString())
            {
                await _productOrderService.UpdateWalletAsync(
                    payment.CallBackId ?? payment.ProductOrderId,
                    false);
            }
        }

        public BaseSearchDto<PaymentVDto> Search(PaymentInputDto baseSearchDto)
        {
            var query = _context.Payments.Include(s => s.Merchant).ThenInclude(s => s.Bank).Include(s => s.File).AsQueryable();
            if (!string.IsNullOrEmpty(baseSearchDto.ProductOrderId))
            {
                query = query.Where(s => s.ProductOrderId == baseSearchDto.ProductOrderId);
            }
            if (!string.IsNullOrWhiteSpace(baseSearchDto.PaymentCode))
            {
                var paymentCode = baseSearchDto.PaymentCode.Trim();
                query = query.Where(s => s.PaymentCode == paymentCode);
            }
            switch (baseSearchDto.SortBy)
            {
                case Common.Enumerable.SortEnum.Default:
                    {
                        query = query.OrderByDescending(s => s.Id);
                        break;
                    }
                case Common.Enumerable.SortEnum.New:
                    {
                        query = query.OrderByDescending(s => s.Id);
                        break;
                    }
                case Common.Enumerable.SortEnum.Old:
                    {
                        query = query.OrderBy(s => s.Id);
                        break;
                    }
                case Common.Enumerable.SortEnum.Expensive:
                    {
                        query = query.OrderByDescending(s => s.Amount);
                        break;
                    }
                case Common.Enumerable.SortEnum.Inexpensive:
                    {
                        query = query.OrderBy(s => s.Amount);
                        break;
                    }
                default:
                    break;
            }

            return new BaseSearchDto<Payment, PaymentVDto>(baseSearchDto, query, mapper);
        }

        public async Task<BaseResultDto> InsertPansionReservePaymentAsyncDto(PaymentStartDto dto)
        {
            var reservedetail = await _context.PansionReserves.Include(s => s.Rebate).Include(s => s.Pansion).AsTracking()
                .FirstOrDefaultAsync(s => s.Id == dto.PansionReserveId);
            if (reservedetail == null || reservedetail.BookerId != dto.UserId)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            var pansionBlocked = await GuardRetryAsync(
                reservedetail.IsCancel, reservedetail.IsReserved, Resource.Notification.PaymentReserveAlreadyPaid,
                PaymentCallbackTypeEnum.PansionReserve, reservedetail.Id.ToString());
            if (pansionBlocked != null)
                return pansionBlocked;
            var reserveDay = reservedetail.FromDate ?? reservedetail.SchoolCreateDate;
            if (reserveDay.HasValue && reserveDay.Value.Date < DateTime.Today)
                return new BaseResultDto(false, Resource.Notification.PansionReserveDatePassed);
            var pansionPetRate = await Application.Services.PansionSrvs.PansionReserveSrv.PansionReserveRules.FindRateAsync(_context, reservedetail.PansionId, reservedetail.UserPetId);
            switch (Application.Services.PansionSrvs.PansionReserveSrv.PansionReserveRules.Reprice(reservedetail, reservedetail.Pansion, pansionPetRate))
            {
                case Application.Services.PansionSrvs.PansionReserveSrv.PansionReserveRules.RepriceResult.Invalid:
                    return new BaseResultDto(false, Resource.Notification.PansionCheckoutMustBeAfterCheckin);
                case Application.Services.PansionSrvs.PansionReserveSrv.PansionReserveRules.RepriceResult.Changed:
                    await _context.SaveChangesAsync();
                    break;
            }
            ScopePaymentTarget(dto, PaymentCallbackTypeEnum.PansionReserve, null);
            var pansionRebateValidation = ValidateAppliedRebate(
                reservedetail.Rebate,
                reservedetail.RebatePrice,
                code => _rebateService.GetRebateByCodeAsync(reservedetail, code));
            if (!pansionRebateValidation.IsSuccess)
                return pansionRebateValidation;

            // پت‌رسانِ همراه رزرو (اگر ثبت شده): هزینه‌اش با همین پرداخت گرفته می‌شود (یک پرداخت برای رزرو + سفر).
            var bundled = await PendingBundledTripAsync(PaymentCallbackTypeEnum.PansionReserve, reservedetail.Id);
            var bundledPay = bundled == null ? 0 : (bundled.PaymentPrice > 0 ? bundled.PaymentPrice : bundled.Price);
            var totalPay = reservedetail.PaymentPrice + bundledPay;
            dto.Amount = totalPay;
            dto.GrossAmount = totalPay + reservedetail.RebatePrice;
            dto.RebateAmount = reservedetail.RebatePrice;
            dto.RebateId = reservedetail.RebateId;
            dto.WalletAmount = 0;

            if (dto.Amount < 0)
            {
                return new BaseResultDto(false, Resource.Notification.AmountNotCorrect);
            }
            if (reservedetail.FromWallet)
            {
                var walletAmount = await _walletService.GetSpendableAmountValueAsync(
                    reservedetail.BookerId,
                    Entities.Entities.PastilClubField.ClubRewardTargetTypeEnum.Pansion,
                    reservedetail.PansionId);
                var walletContribution = PaymentAmountHelper.GetWalletContribution(walletAmount, totalPay);
                reservedetail.WalletPrice = Math.Min(walletContribution, reservedetail.PaymentPrice);
                if (bundled != null)
                {
                    bundled.FromWallet = true;
                    bundled.WalletPrice = walletContribution - reservedetail.WalletPrice;
                }
                dto.WalletAmount = walletContribution;
                await _context.SaveChangesAsync();

                if (walletAmount >= totalPay)
                {
                    dto.Amount = 0;
                    dto.ProductOrderId = null;
                    dto.CallBackTypeLabel = PaymentCallbackTypeEnum.PansionReserve.ToString();
                    dto.CallBackId = reservedetail.Id.ToString();
                    dto.TypeId = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_PansionReserve.ToString());
                    return await StartPayment(dto);
                }
                else
                {
                    dto.Amount = totalPay - walletContribution;
                    dto.ProductOrderId = null;
                    dto.CallBackTypeLabel = PaymentCallbackTypeEnum.PansionReserve.ToString();
                    dto.CallBackId = reservedetail.Id.ToString();
                    dto.TypeId = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_PansionReserve.ToString());
                    return await StartPayment(dto);

                }
            }
            if (bundled != null && (bundled.FromWallet || bundled.WalletPrice > 0))
            {
                bundled.FromWallet = false;
                bundled.WalletPrice = 0;
                await _context.SaveChangesAsync();
            }
            var PaymentType_AgencyReserve = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_PansionReserve.ToString());
            dto.IsOnline = true;
            dto.ProductOrderId = null;
            dto.TypeId = PaymentType_AgencyReserve;
            dto.CallBackTypeLabel = PaymentCallbackTypeEnum.PansionReserve.ToString();
            dto.CallBackId = reservedetail.Id.ToString();
            return await StartPayment(dto);
        }

        public async Task<BaseResultDto> InsertGroomerReservePaymentAsyncDto(PaymentStartDto dto)
        {
            var reservedetail = await _context.GroomerReserves.Include(s => s.Rebate).Include(s => s.Groomer)
                .Include(s => s.GroomerService).AsTracking()
                .FirstOrDefaultAsync(s => s.Id == dto.GroomerReserveId);
            if (reservedetail == null || reservedetail.BookerId != dto.UserId)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            var groomerReplay = await TryReplayVenueTripCheckoutAsync(dto, PaymentCallbackTypeEnum.GroomerReserve, reservedetail.Id);
            if (groomerReplay != null)
                return groomerReplay;
            var groomerBlocked = await GuardRetryAsync(
                reservedetail.IsCancel, reservedetail.IsReserved, Resource.Notification.PaymentReserveAlreadyPaid,
                PaymentCallbackTypeEnum.GroomerReserve, reservedetail.Id.ToString());
            if (groomerBlocked != null)
                return groomerBlocked;
            if (reservedetail.DoDate <= DateTime.Now)
                return new BaseResultDto(false, Resource.Notification.GroomerReserveDatePassed);
            if (reservedetail.Groomer == null || !reservedetail.Groomer.Active || !reservedetail.Groomer.Approved || reservedetail.Groomer.Deleted)
                return new BaseResultDto(false, Resource.Notification.GroomerReserveGroomerUnavailable);
            ScopePaymentTarget(dto, PaymentCallbackTypeEnum.GroomerReserve, null);
            var groomerRebateValidation = reservedetail.Rebate?.IsAutomatic == true
                ? ValidateAutomaticVenueDiscount(reservedetail.Rebate, reservedetail.RebatePrice,
                    Entities.Entities.PastilClubField.ClubRewardTargetTypeEnum.Groomer, reservedetail.GroomerId,
                    () => new VenueServiceDiscounts(_context).Lines(reservedetail))
                : ValidateAppliedRebate(reservedetail.Rebate, reservedetail.RebatePrice,
                    code => _rebateService.GetRebateByCodeAsync(reservedetail, reservedetail.GroomerService.AssistanceId, code));
            if (!groomerRebateValidation.IsSuccess)
                return groomerRebateValidation;

            var bundled = await PendingBundledTripAsync(PaymentCallbackTypeEnum.GroomerReserve, reservedetail.Id);
            var tripQuoteFailure = await PrepareVenueTripCheckoutAsync(dto, PaymentCallbackTypeEnum.GroomerReserve,
                reservedetail.Id, reservedetail.UserPetId, reservedetail.DoDate, !reservedetail.IsHomeService && !reservedetail.PickupRequested, bundled);
            if (tripQuoteFailure != null)
                return tripQuoteFailure;
            var totalPay = reservedetail.PaymentPrice;
            dto.Amount = totalPay;
            dto.GrossAmount = totalPay + reservedetail.RebatePrice;
            dto.RebateAmount = reservedetail.RebatePrice;
            dto.RebateId = reservedetail.RebateId;
            dto.WalletAmount = 0;
            dto.VenueWalletRequested = reservedetail.FromWallet;

            if (dto.Amount < 0)
            {
                return new BaseResultDto(false, Resource.Notification.AmountNotCorrect);
            }
            var groomerTypeId = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_GroomerReserve.ToString());
            if (reservedetail.FromWallet)
            {
                var walletAmount = await _walletService.GetSpendableAmountValueAsync(
                    reservedetail.BookerId,
                    Entities.Entities.PastilClubField.ClubRewardTargetTypeEnum.Groomer,
                    reservedetail.GroomerId);
                var walletContribution = PaymentAmountHelper.GetWalletContribution(walletAmount, totalPay);
                dto.WalletAmount = walletContribution;

                dto.Amount = walletAmount >= totalPay ? 0 : totalPay - walletContribution;
                dto.ProductOrderId = null;
                dto.CallBackTypeLabel = PaymentCallbackTypeEnum.GroomerReserve.ToString();
                dto.CallBackId = reservedetail.Id.ToString();
                dto.TypeId = groomerTypeId;
                return await StartPayment(dto);
            }

            dto.IsOnline = true;
            dto.ProductOrderId = null;
            dto.TypeId = groomerTypeId;
            dto.CallBackTypeLabel = PaymentCallbackTypeEnum.GroomerReserve.ToString();
            dto.CallBackId = reservedetail.Id.ToString();
            return await StartPayment(dto);
        }

        public async Task<BaseResultDto> InsertClinicReservePaymentAsyncDto(PaymentStartDto dto)
        {
            var reservedetail = await _context.ClinicReserves.Include(s => s.Rebate).Include(s => s.Clinic)
                .Include(s => s.ClinicService).AsTracking()
                .FirstOrDefaultAsync(s => s.Id == dto.ClinicReserveId);
            if (reservedetail == null || reservedetail.BookerId != dto.UserId)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            var clinicReplay = await TryReplayVenueTripCheckoutAsync(dto, PaymentCallbackTypeEnum.ClinicReserve, reservedetail.Id);
            if (clinicReplay != null)
                return clinicReplay;
            var clinicBlocked = await GuardRetryAsync(
                reservedetail.IsCancel, reservedetail.IsReserved, Resource.Notification.PaymentReserveAlreadyPaid,
                PaymentCallbackTypeEnum.ClinicReserve, reservedetail.Id.ToString());
            if (clinicBlocked != null)
                return clinicBlocked;
            if (reservedetail.DoDate <= DateTime.Now)
                return new BaseResultDto(false, Resource.Notification.ClinicReserveDatePassed);
            if (reservedetail.Clinic == null || !reservedetail.Clinic.Active || !reservedetail.Clinic.Approved || reservedetail.Clinic.Deleted)
                return new BaseResultDto(false, Resource.Notification.ClinicReserveClinicUnavailable);
            ScopePaymentTarget(dto, PaymentCallbackTypeEnum.ClinicReserve, null);
            var clinicRebateValidation = reservedetail.Rebate?.IsAutomatic == true
                ? ValidateAutomaticVenueDiscount(reservedetail.Rebate, reservedetail.RebatePrice,
                    Entities.Entities.PastilClubField.ClubRewardTargetTypeEnum.Clinic, reservedetail.ClinicId,
                    () => new VenueServiceDiscounts(_context).Lines(reservedetail))
                : ValidateAppliedRebate(reservedetail.Rebate, reservedetail.RebatePrice,
                    code => _rebateService.GetRebateByCodeAsync(reservedetail, reservedetail.ClinicService.AssistanceId, code));
            if (!clinicRebateValidation.IsSuccess)
                return clinicRebateValidation;

            var bundled = await PendingBundledTripAsync(PaymentCallbackTypeEnum.ClinicReserve, reservedetail.Id);
            var tripQuoteFailure = await PrepareVenueTripCheckoutAsync(dto, PaymentCallbackTypeEnum.ClinicReserve,
                reservedetail.Id, reservedetail.UserPetId, reservedetail.DoDate, reservedetail.Mode == (int)Entities.Entities.ClinicField.ClinicServiceModeEnum.InPerson, bundled);
            if (tripQuoteFailure != null)
                return tripQuoteFailure;
            var totalPay = reservedetail.PaymentPrice;
            dto.Amount = totalPay;
            dto.GrossAmount = totalPay + reservedetail.RebatePrice;
            dto.RebateAmount = reservedetail.RebatePrice;
            dto.RebateId = reservedetail.RebateId;
            dto.WalletAmount = 0;
            dto.VenueWalletRequested = reservedetail.FromWallet;

            if (dto.Amount < 0)
            {
                return new BaseResultDto(false, Resource.Notification.AmountNotCorrect);
            }
            var clinicTypeId = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_ClinicReserve.ToString());
            if (reservedetail.FromWallet)
            {
                var walletAmount = await _walletService.GetSpendableAmountValueAsync(
                    reservedetail.BookerId,
                    Entities.Entities.PastilClubField.ClubRewardTargetTypeEnum.Clinic,
                    reservedetail.ClinicId);
                var walletContribution = PaymentAmountHelper.GetWalletContribution(walletAmount, totalPay);
                dto.WalletAmount = walletContribution;

                dto.Amount = walletAmount >= totalPay ? 0 : totalPay - walletContribution;
                dto.ProductOrderId = null;
                dto.CallBackTypeLabel = PaymentCallbackTypeEnum.ClinicReserve.ToString();
                dto.CallBackId = reservedetail.Id.ToString();
                dto.TypeId = clinicTypeId;
                return await StartPayment(dto);
            }

            dto.IsOnline = true;
            dto.ProductOrderId = null;
            dto.TypeId = clinicTypeId;
            dto.CallBackTypeLabel = PaymentCallbackTypeEnum.ClinicReserve.ToString();
            dto.CallBackId = reservedetail.Id.ToString();
            return await StartPayment(dto);
        }
        public async Task<BaseResultDto> InsertCoachReservePaymentAsyncDto(PaymentStartDto dto)
        {
            var reservedetail = await _context.CoachReserves.Include(s => s.Rebate).Include(s => s.Coach)
                .Include(s => s.CoachService).AsTracking()
                .FirstOrDefaultAsync(s => s.Id == dto.CoachReserveId);
            if (reservedetail == null || reservedetail.BookerId != dto.UserId)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            var coachReplay = await TryReplayVenueTripCheckoutAsync(dto, PaymentCallbackTypeEnum.CoachReserve, reservedetail.Id);
            if (coachReplay != null)
                return coachReplay;
            var coachBlocked = await GuardRetryAsync(
                reservedetail.IsCancel, reservedetail.IsReserved, Resource.Notification.PaymentReserveAlreadyPaid,
                PaymentCallbackTypeEnum.CoachReserve, reservedetail.Id.ToString());
            if (coachBlocked != null)
                return coachBlocked;
            if (reservedetail.DoDate <= DateTime.Now)
                return new BaseResultDto(false, Resource.Notification.CoachReserveDatePassed);
            if (reservedetail.Coach == null || !reservedetail.Coach.Active || !reservedetail.Coach.Approved || reservedetail.Coach.Deleted)
                return new BaseResultDto(false, Resource.Notification.CoachReserveCoachUnavailable);
            ScopePaymentTarget(dto, PaymentCallbackTypeEnum.CoachReserve, null);
            var coachRebateValidation = reservedetail.Rebate?.IsAutomatic == true
                ? ValidateAutomaticVenueDiscount(reservedetail.Rebate, reservedetail.RebatePrice,
                    Entities.Entities.PastilClubField.ClubRewardTargetTypeEnum.Coach, reservedetail.CoachId,
                    () => new VenueServiceDiscounts(_context).Lines(reservedetail))
                : ValidateAppliedRebate(reservedetail.Rebate, reservedetail.RebatePrice,
                    code => _rebateService.GetRebateByCodeAsync(reservedetail, reservedetail.CoachService.AssistanceId, code));
            if (!coachRebateValidation.IsSuccess)
                return coachRebateValidation;

            var bundled = await PendingBundledTripAsync(PaymentCallbackTypeEnum.CoachReserve, reservedetail.Id);
            var tripQuoteFailure = await PrepareVenueTripCheckoutAsync(dto, PaymentCallbackTypeEnum.CoachReserve,
                reservedetail.Id, reservedetail.UserPetId, reservedetail.DoDate, reservedetail.Mode == (int)Entities.Entities.CoachField.CoachServiceModeEnum.InPerson, bundled);
            if (tripQuoteFailure != null)
                return tripQuoteFailure;
            var totalPay = reservedetail.PaymentPrice;
            dto.Amount = totalPay;
            dto.GrossAmount = totalPay + reservedetail.RebatePrice;
            dto.RebateAmount = reservedetail.RebatePrice;
            dto.RebateId = reservedetail.RebateId;
            dto.WalletAmount = 0;
            dto.VenueWalletRequested = reservedetail.FromWallet;

            if (dto.Amount < 0)
            {
                return new BaseResultDto(false, Resource.Notification.AmountNotCorrect);
            }
            var coachTypeId = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_CoachReserve.ToString());
            if (reservedetail.FromWallet)
            {
                var walletAmount = await _walletService.GetSpendableAmountValueAsync(
                    reservedetail.BookerId,
                    Entities.Entities.PastilClubField.ClubRewardTargetTypeEnum.Coach,
                    reservedetail.CoachId);
                var walletContribution = PaymentAmountHelper.GetWalletContribution(walletAmount, totalPay);
                dto.WalletAmount = walletContribution;

                dto.Amount = walletAmount >= totalPay ? 0 : totalPay - walletContribution;
                dto.ProductOrderId = null;
                dto.CallBackTypeLabel = PaymentCallbackTypeEnum.CoachReserve.ToString();
                dto.CallBackId = reservedetail.Id.ToString();
                dto.TypeId = coachTypeId;
                return await StartPayment(dto);
            }

            dto.IsOnline = true;
            dto.ProductOrderId = null;
            dto.TypeId = coachTypeId;
            dto.CallBackTypeLabel = PaymentCallbackTypeEnum.CoachReserve.ToString();
            dto.CallBackId = reservedetail.Id.ToString();
            return await StartPayment(dto);
        }

        public async Task<BaseResultDto> InsertSchoolReservePaymentAsyncDto(PaymentStartDto dto)
        {
            var reservedetail = await _context.SchoolReserves.Include(s => s.Rebate).Include(s => s.SchoolCourse)
                .AsTracking().FirstOrDefaultAsync(s => s.Id == dto.SchoolReserveId);
            if (reservedetail == null || reservedetail.BookerId != dto.UserId)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            var schoolBlocked = await GuardRetryAsync(
                reservedetail.IsCancel, reservedetail.IsReserved, Resource.Notification.PaymentReserveAlreadyPaid,
                PaymentCallbackTypeEnum.SchoolReserve, reservedetail.Id.ToString());
            if (schoolBlocked != null)
                return schoolBlocked;
            // ثبت‌نامِ پرداخت‌نشده‌ای که جلسه‌ی اول دوره‌اش شروع شده دیگر پرداخت نمی‌شود
            if (!await Application.Services.SchoolSrvs.SchoolCourseSrv.SchoolCourseRules.IsRegistrationOpenAsync(_context, reservedetail.SchoolCourseId, Application.Common.Helpers.VenueBookingDates.TehranNow()))
                return new BaseResultDto(false, Resource.Notification.SchoolCourseRegistrationClosed);
            ScopePaymentTarget(dto, PaymentCallbackTypeEnum.SchoolReserve, null);
            var schoolRebateValidation = ValidateAppliedRebate(
                reservedetail.Rebate,
                reservedetail.RebatePrice,
                code => _rebateService.GetRebateByCodeAsync(reservedetail.Price, reservedetail.BookerId,
                    RebateTypeLabels.SchoolReserve, code, reservedetail.SchoolCourse.SchoolId, reservedetail.SchoolCourseId));
            if (!schoolRebateValidation.IsSuccess)
                return schoolRebateValidation;

            dto.Amount = reservedetail.PaymentPrice;
            dto.GrossAmount = reservedetail.PaymentPrice + reservedetail.RebatePrice;
            dto.RebateAmount = reservedetail.RebatePrice;
            dto.RebateId = reservedetail.RebateId;
            dto.WalletAmount = 0;

            if (dto.Amount < 0)
            {
                return new BaseResultDto(false, Resource.Notification.AmountNotCorrect);
            }
            if (reservedetail.FromWallet)
            {
                var walletAmount = await _walletService.GetSpendableAmountValueAsync(
                    reservedetail.BookerId,
                    Entities.Entities.PastilClubField.ClubRewardTargetTypeEnum.School,
                    reservedetail.SchoolCourseId);
                reservedetail.WalletPrice = PaymentAmountHelper.GetWalletContribution(walletAmount, reservedetail.PaymentPrice);
                dto.WalletAmount = reservedetail.WalletPrice;
                await _context.SaveChangesAsync();

                if (walletAmount >= reservedetail.PaymentPrice)
                {
                    dto.Amount = 0;
                    dto.ProductOrderId = null;
                    dto.CallBackTypeLabel = PaymentCallbackTypeEnum.SchoolReserve.ToString();
                    dto.CallBackId = reservedetail.Id.ToString();
                    dto.TypeId = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_SchoolReserve.ToString());
                    return await StartPayment(dto);
                }
                else
                {
                    dto.Amount = reservedetail.PaymentPrice - reservedetail.WalletPrice;
                    dto.ProductOrderId = null;
                    dto.CallBackTypeLabel = PaymentCallbackTypeEnum.SchoolReserve.ToString();
                    dto.CallBackId = reservedetail.Id.ToString();
                    dto.TypeId = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_SchoolReserve.ToString());
                    return await StartPayment(dto);
                }
            }

            dto.IsOnline = true;
            dto.ProductOrderId = null;
            dto.TypeId = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_SchoolReserve.ToString());
            dto.CallBackTypeLabel = PaymentCallbackTypeEnum.SchoolReserve.ToString();
            dto.CallBackId = reservedetail.Id.ToString();
            return await StartPayment(dto);
        }

        // پرداخت «سبد رزرو»: یک پرداخت واحد برای مجموع چند رزرو مستقل (هر کدام برای یک خدمت متفاوت اما
        // همگی متعلق به یک نمایندگی) که با هم در یک سبد ثبت شده‌اند. مبلغ کیف پول یک‌بار و روی مجموع کل
        // سبد محاسبه می‌شود (نه جداگانه برای هر عضو) تا از over-commitment جمع کیف‌پول جلوگیری شود، سپس
        // بین اعضا (بر اساس Id صعودی) توزیع می‌شود. نسخه اول: بدون پشتیبانی از کد تخفیف مشترک روی سبد.

        public async Task<BaseResultDto> InsertTripPaymentAsyncDto(PaymentStartDto dto)
        {
            var tripdetail = await _context.Trips.Include(s => s.Rebate).FirstOrDefaultAsync(s => s.Id == dto.TripId);
            if (tripdetail == null || tripdetail.UserId != dto.UserId)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            var tripBlocked = await GuardRetryAsync(
                false, tripdetail.IsPaid, Resource.Notification.PaymentTripAlreadyPaid,
                PaymentCallbackTypeEnum.Trip, tripdetail.Id.ToString());
            if (tripBlocked != null)
                return tripBlocked;
            ScopePaymentTarget(dto, PaymentCallbackTypeEnum.Trip, tripdetail.Id);
            var tripRebateValidation = ValidateAppliedRebate(
                tripdetail.Rebate, tripdetail.Price, tripdetail.UserId, RebateTypeLabels.Trip, tripdetail.RebatePrice);
            if (!tripRebateValidation.IsSuccess)
                return tripRebateValidation;
            dto.Amount = tripdetail.PaymentPrice;
            dto.GrossAmount = tripdetail.PaymentPrice + tripdetail.RebatePrice;
            dto.RebateAmount = tripdetail.RebatePrice;
            dto.RebateId = tripdetail.RebateId;
            dto.WalletAmount = 0;

            if (tripdetail.TripStatusId != (long)TripStatusEnum.TripStatus_Accepted)
            {
                return new BaseResultDto(false, Resource.Notification.YourCargoRequestIsNotAccepted);
            }

            if (dto.Amount < 0)
            {
                return new BaseResultDto(false, Resource.Notification.AmountNotCorrect);
            }
            if (tripdetail.FromWallet)
            {
                var walletAmount = await _walletService.GetAmountValueAsync(tripdetail.UserId);
                tripdetail.WalletPrice = PaymentAmountHelper.GetWalletContribution(walletAmount, tripdetail.PaymentPrice);
                dto.WalletAmount = tripdetail.WalletPrice;
                await _context.SaveChangesAsync();

                if (walletAmount >= tripdetail.PaymentPrice)
                {
                    dto.Amount = 0;
                    dto.ProductOrderId = null;
                    dto.CallBackTypeLabel = PaymentCallbackTypeEnum.Trip.ToString();
                    dto.CallBackId = tripdetail.Id.ToString();
                    dto.TypeId = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_Trip.ToString());
                    return await StartPayment(dto);
                }
                else
                {
                    dto.Amount = tripdetail.PaymentPrice - tripdetail.WalletPrice;
                    dto.ProductOrderId = null;
                    dto.CallBackTypeLabel = PaymentCallbackTypeEnum.Trip.ToString();
                    dto.CallBackId = tripdetail.Id.ToString();
                    dto.TypeId = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_Trip.ToString());
                    return await StartPayment(dto);

                }
            }
            var PaymentType_trip = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_Trip.ToString());
            dto.IsOnline = true;
            dto.ProductOrderId = null;
            dto.TypeId = PaymentType_trip;
            dto.CallBackTypeLabel = PaymentCallbackTypeEnum.Trip.ToString();
            dto.CallBackId = tripdetail.Id.ToString();
            return await StartPayment(dto);
        }

        public async Task<BaseResultDto> InsertCargoPaymentAsyncDto(PaymentStartDto dto)
        {
            var cargodetail = await _context.Cargoes.Include(s => s.UserPet).Include(s => s.Rebate).FirstOrDefaultAsync(s => s.Id == dto.CargoId);
            if (cargodetail == null || cargodetail.UserPet?.UserId != dto.UserId)
                return new BaseResultDto(false, Resource.Notification.NothingFound);
            var cargoBlocked = await GuardRetryAsync(
                false, cargodetail.IsPaid, Resource.Notification.PaymentCargoRequestAlreadyPaid,
                PaymentCallbackTypeEnum.Cargo, cargodetail.Id.ToString());
            if (cargoBlocked != null)
                return cargoBlocked;
            ScopePaymentTarget(dto, PaymentCallbackTypeEnum.Cargo, cargodetail.Id);
            var cargoRebateValidation = ValidateAppliedRebate(
                cargodetail.Rebate, cargodetail.Price, cargodetail.UserPet.UserId, RebateTypeLabels.Cargo, cargodetail.RebatePrice);
            if (!cargoRebateValidation.IsSuccess)
                return cargoRebateValidation;
            dto.Amount = cargodetail.PaymentPrice;
            dto.GrossAmount = cargodetail.PaymentPrice + cargodetail.RebatePrice;
            dto.RebateAmount = cargodetail.RebatePrice;
            dto.RebateId = cargodetail.RebateId;
            dto.WalletAmount = 0;

            if (cargodetail.StatusId != (long)CargoStatusEnum.CargoStatus_Accepted)
            {
                return new BaseResultDto(false, Resource.Notification.YourCargoRequestIsNotAccepted);
            }
            if (dto.Amount < 0)
            {
                return new BaseResultDto(false, Resource.Notification.AmountNotCorrect);
            }
            if (cargodetail.FromWallet)
            {
                var walletAmount = await _walletService.GetAmountValueAsync(cargodetail.UserPet.UserId);
                cargodetail.WalletPrice = PaymentAmountHelper.GetWalletContribution(walletAmount, cargodetail.PaymentPrice);
                dto.WalletAmount = cargodetail.WalletPrice;
                await _context.SaveChangesAsync();

                if (walletAmount >= cargodetail.PaymentPrice)
                {
                    dto.Amount = 0;
                    dto.ProductOrderId = null;
                    dto.CallBackTypeLabel = PaymentCallbackTypeEnum.Cargo.ToString();
                    dto.CallBackId = cargodetail.Id.ToString();
                    dto.TypeId = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_Cargo.ToString());
                    return await StartPayment(dto);
                }
                else
                {
                    dto.Amount = cargodetail.PaymentPrice - cargodetail.WalletPrice;
                    dto.ProductOrderId = null;
                    dto.CallBackTypeLabel = PaymentCallbackTypeEnum.Cargo.ToString();
                    dto.CallBackId = cargodetail.Id.ToString();
                    dto.TypeId = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_Cargo.ToString());
                    return await StartPayment(dto);

                }
            }
            var PaymentType_cargo = await _codeService.GetIdByLabelAsync(PaymentTypeEnum.PaymentType_Cargo.ToString());
            dto.IsOnline = true;
            dto.ProductOrderId = null;
            dto.TypeId = PaymentType_cargo;
            dto.CallBackTypeLabel = PaymentCallbackTypeEnum.Cargo.ToString();
            dto.CallBackId = cargodetail.Id.ToString();
            return await StartPayment(dto);
        }

        public async Task<Payment> FindAsync(long id)
        {
            return await _context.Payments.Include(s => s.User).Include(s => s.Type).Include(s => s.ProductOrder).Include(s => s.Merchant).ThenInclude(s => s.Bank).AsTracking().SingleOrDefaultAsync(s => s.Id == id);
        }

        // در بدنه‌ی PaymentStartDto فرستاده دور ریخته می‌شود. (Pansion/School/Batch روی Payment ستون جدا ندارند.)
        private static void ScopePaymentTarget(PaymentStartDto dto, PaymentCallbackTypeEnum target, long? targetId)
        {
            dto.ProductOrderId = null;
            dto.TripId = target == PaymentCallbackTypeEnum.Trip ? targetId : null;
            dto.CargoId = target == PaymentCallbackTypeEnum.Cargo ? targetId : null;
        }

        // ورودی مشترک پرداخت هر هدف: لغوشده ⇒ پیام لغو؛ پرداخت‌شده ⇒ «قبلاً پرداخت شده» (کد ۲۰)؛ وگرنه تلاش‌های رهاشده‌ی قبلی
        // همین‌جا (قبل از بازمحاسبه‌ی سهم کیف پول روی خود هدف) کنار گذاشته می‌شوند. null یعنی پرداخت تازه می‌تواند شروع شود.
        private async Task<BaseResultDto> GuardRetryAsync(
            bool isCancelled, bool isPaid, string alreadyPaidMessage, PaymentCallbackTypeEnum target, string callBackId)
        {
            if (isCancelled)
                return new BaseResultDto(false, Resource.Notification.PaymentTargetCancelled);
            var label = target.ToString();
            if (isPaid)
                return PaymentAttemptRules.AlreadyPaid(alreadyPaidMessage, label, callBackId);
            return await PaymentAttemptRules.GuardUserRetryAsync(_context, label, callBackId, alreadyPaidMessage);
        }

        private static string VenueKind(string callbackType) => callbackType switch
        {
            nameof(PaymentCallbackTypeEnum.ClinicReserve) => "clinic",
            nameof(PaymentCallbackTypeEnum.CoachReserve) => "coach",
            nameof(PaymentCallbackTypeEnum.GroomerReserve) => "groomer",
            _ => null
        };

        private async Task<BaseResultDto> ValidateRebateForPaymentAsync(long? rebateId, long userId, string callbackType, string callbackId)
        {
            if (!rebateId.HasValue)
                return new BaseResultDto(true);
            var now = DateTime.Now;
            var utcNow = DateTimeOffset.UtcNow;
            var rebate = await _context.Rebate.AsTracking().FirstOrDefaultAsync(row =>
                row.Id == rebateId.Value && row.Active && !row.Deleted &&
                row.StartDatetime <= now && row.EndDatetime >= now.Date &&
                (!row.UserId.HasValue || row.UserId == userId) &&
                (row.ClubCoupon == null || (!row.ClubCoupon.Used && row.ClubCoupon.ExpiresAt > utcNow)));
            if (rebate == null)
                return new BaseResultDto(false, Resource.Notification.ThisDiscountCodeExpired);

            var holdFrom = now.AddMinutes(-30);
            var holds = _context.Payments.AsNoTracking().Where(payment =>
                payment.RebateId == rebate.Id && payment.AppliedDate == null &&
                (payment.IsSuccess == true || payment.IsSuccess == null && payment.CreateDate >= holdFrom));
            var globalHolds = await holds.CountAsync();
            var userHolds = await holds.CountAsync(payment => payment.UserId == userId);
            var userUsage = await _context.UserRebates.AsNoTracking()
                .Where(row => row.RebateId == rebate.Id && row.UserId == userId)
                .Select(row => row.UsageCount).FirstOrDefaultAsync();
            if ((long)rebate.UsedCount + globalHolds >= rebate.UseCount ||
                (long)userUsage + userHolds >= rebate.MaxUsePerUser)
                return new BaseResultDto(false, Resource.Notification.TheLimitUsesDiscountCodeReached);

            if (VenueKind(callbackType) != null && VenueServiceDiscounts.IsScoped(rebate) &&
                !await new VenueServiceDiscounts(_context).SnapshotAsync(Enum.Parse<PaymentCallbackTypeEnum>(callbackType),
                    long.Parse(callbackId), rebate))
                return new BaseResultDto(false, Resource.Notification.NotPossibleUseRebateCode);
            return new BaseResultDto(true);
        }

        private static BaseResultDto ValidateAutomaticVenueDiscount(Rebate rebate, double appliedAmount,
            Entities.Entities.PastilClubField.ClubRewardTargetTypeEnum venueType, long venueId,
            Func<System.Collections.Generic.IReadOnlyList<VenueServiceDiscounts.Line>> loadLines)
        {
            var today = DateTime.Today;
            if (!rebate.Active || rebate.Deleted || rebate.StartDatetime.Date > today || rebate.EndDatetime.Date < today)
                return new BaseResultDto(false, Resource.Notification.ThisDiscountCodeExpired);
            if (rebate.TargetType != venueType || rebate.TargetId != venueId ||
                !VenueServiceDiscounts.SupportsAutomaticScope(rebate.ScopeType) || appliedAmount <= 0 ||
                Math.Abs(VenueServiceDiscounts.ScopedAmount(rebate, loadLines()) - appliedAmount) > 0.01)
                return new BaseResultDto(false, Resource.Notification.NotPossibleUseRebateCode);

            return new BaseResultDto(true);
        }

        private BaseResultDto ValidateAppliedRebate(
            Rebate rebate,
            double basePrice,
            long userId,
            string typeLabel,
            double appliedRebatePrice) =>
            ValidateAppliedRebate(rebate, appliedRebatePrice,
                code => _rebateService.GetRebateByCodeAsync(basePrice, userId, typeLabel, code));

        private static BaseResultDto ValidateAppliedRebate(
            Rebate rebate,
            double appliedRebatePrice,
            Func<string, BaseResultDto<RebateVDto>> validateCode)
        {
            if (rebate == null)
                return new BaseResultDto(true);

            var validation = validateCode(rebate.CodeValue);
            if (!validation.IsSuccess || validation.Data?.Id != rebate.Id)
                return new BaseResultDto(false, messages: validation.Messages);
            if (Math.Abs(validation.Data.FinalPrice - appliedRebatePrice) > 0.01)
                return new BaseResultDto(false, Resource.Notification.InvalidData);

            return new BaseResultDto(true);
        }

        private async Task<BaseResultDto> ValidatePaymentSnapshotAsync(Entities.Entities.Payment payment, VenuePetResanDraft venueTripDraft)
        {
            if (payment.VenuePetResanDraft != null && venueTripDraft == null)
                return new BaseResultDto(false, Resource.Notification.InvalidData);

            if (payment.CallBackTypeLabel == TransferSettlementService.CallbackLabel)
                return payment.GrossAmount > 0 && payment.RebateAmount == 0 &&
                    (payment.WalletAmount == 0 && payment.GrossAmount == payment.Amount ||
                     payment.GatewayStatus == "WALLET_APPROVED" && payment.Amount == 0 && payment.WalletAmount == payment.GrossAmount)
                    ? await new TransferSettlementService(_context).VerifyAsync(payment.CallBackId, payment.UserId, payment.GrossAmount, false)
                    : new BaseResultDto(false, Resource.Notification.InvalidData);
            if (payment.Amount < 0 || payment.GrossAmount < 0 ||
                payment.RebateAmount < 0 || payment.WalletAmount < 0)
            {
                return new BaseResultDto(false, Resource.Notification.InvalidData);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.Wallet.ToString())
            {
                return SnapshotMatches(payment, payment.Amount, 0, 0, payment.Amount)
                    ? new BaseResultDto(true)
                    : new BaseResultDto(false, Resource.Notification.InvalidData);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.ProductOrder.ToString())
            {
                var id = payment.CallBackId ?? payment.ProductOrderId;
                var item = await _context.ProductOrders.AsNoTracking()
                    .Where(s => s.Id == id && s.UserId == payment.UserId)
                    .Select(s => new { s.PaymentPrice, s.RebatePrice, s.WalletPrice })
                    .FirstOrDefaultAsync();
                return item != null && SnapshotMatches(
                    payment,
                    item.PaymentPrice + item.RebatePrice,
                    item.RebatePrice,
                    item.WalletPrice,
                    item.PaymentPrice - item.WalletPrice)
                    ? new BaseResultDto(true)
                    : new BaseResultDto(false, Resource.Notification.InvalidData);
            }

            if (!long.TryParse(payment.CallBackId, out var referenceId))
                return new BaseResultDto(false, Resource.Notification.InvalidData);

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.PansionReserve.ToString())
            {
                var item = await _context.PansionReserves.AsNoTracking()
                    .Where(s => s.Id == referenceId && s.BookerId == payment.UserId && !s.IsCancel)
                    .Select(s => new { s.PaymentPrice, s.RebatePrice, s.WalletPrice })
                    .FirstOrDefaultAsync();
                var bundledSnapshot = await BundledSnapshotAsync(PaymentCallbackTypeEnum.PansionReserve, referenceId);
                return item != null && SnapshotMatches(
                    payment,
                    item.PaymentPrice + item.RebatePrice + bundledSnapshot.Payable,
                    item.RebatePrice,
                    item.WalletPrice + bundledSnapshot.Wallet,
                    item.PaymentPrice + bundledSnapshot.Payable - item.WalletPrice - bundledSnapshot.Wallet)
                    ? new BaseResultDto(true)
                    : new BaseResultDto(false, Resource.Notification.InvalidData);
            }

            if (payment.CallBackTypeLabel is nameof(PaymentCallbackTypeEnum.GroomerReserve)
                or nameof(PaymentCallbackTypeEnum.ClinicReserve) or nameof(PaymentCallbackTypeEnum.CoachReserve))
            {
                var venueType = Enum.Parse<PaymentCallbackTypeEnum>(payment.CallBackTypeLabel);
                return await ValidateVenuePaymentSnapshotAsync(payment, venueType, referenceId, venueTripDraft);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.SchoolReserve.ToString())
            {
                var item = await _context.SchoolReserves.AsNoTracking()
                    .Where(s => s.Id == referenceId && s.BookerId == payment.UserId && !s.IsCancel)
                    .Select(s => new { s.PaymentPrice, s.RebatePrice, s.WalletPrice })
                    .FirstOrDefaultAsync();
                return item != null && SnapshotMatches(
                    payment,
                    item.PaymentPrice + item.RebatePrice,
                    item.RebatePrice,
                    item.WalletPrice,
                    item.PaymentPrice - item.WalletPrice)
                    ? new BaseResultDto(true)
                    : new BaseResultDto(false, Resource.Notification.InvalidData);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.PastilAI.ToString())
            {
                var item = await _context.PastilAiSubscriptions.AsNoTracking()
                    .Where(s => s.Id == referenceId && s.UserId == payment.UserId)
                    .Select(s => new { s.PriceSnapshot, s.RebatePrice, s.WalletPrice })
                    .FirstOrDefaultAsync();
                return item != null && SnapshotMatches(
                    payment,
                    (double)(item.PriceSnapshot + item.RebatePrice),
                    (double)item.RebatePrice,
                    (double)item.WalletPrice,
                    (double)(item.PriceSnapshot - item.WalletPrice))
                    ? new BaseResultDto(true)
                    : new BaseResultDto(false, Resource.Notification.InvalidData);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.ConsultationPurchase.ToString())
            {
                var item = await _context.ConsultationPurchases.AsNoTracking()
                    .Where(s => s.Id == referenceId && s.UserId == payment.UserId)
                    .Select(s => new { s.PaymentPrice, s.RebatePrice, s.WalletPrice })
                    .FirstOrDefaultAsync();
                return item != null && SnapshotMatches(
                    payment,
                    item.PaymentPrice + item.RebatePrice,
                    item.RebatePrice,
                    item.WalletPrice,
                    item.PaymentPrice - item.WalletPrice)
                    ? new BaseResultDto(true)
                    : new BaseResultDto(false, Resource.Notification.InvalidData);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.Trip.ToString())
            {
                var item = await _context.Trips.AsNoTracking()
                    .Where(s => s.Id == referenceId && s.UserPet.UserId == payment.UserId)
                    .Select(s => new { s.PaymentPrice, s.RebatePrice, s.WalletPrice })
                    .FirstOrDefaultAsync();
                return item != null && SnapshotMatches(payment, item.PaymentPrice + item.RebatePrice,
                    item.RebatePrice, item.WalletPrice, item.PaymentPrice - item.WalletPrice)
                    ? new BaseResultDto(true)
                    : new BaseResultDto(false, Resource.Notification.InvalidData);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.Cargo.ToString())
            {
                var item = await _context.Cargoes.AsNoTracking()
                    .Where(s => s.Id == referenceId && s.UserPet.UserId == payment.UserId)
                    .Select(s => new { s.PaymentPrice, s.RebatePrice, s.WalletPrice })
                    .FirstOrDefaultAsync();
                return item != null && SnapshotMatches(payment, item.PaymentPrice + item.RebatePrice,
                    item.RebatePrice, item.WalletPrice, item.PaymentPrice - item.WalletPrice)
                    ? new BaseResultDto(true)
                    : new BaseResultDto(false, Resource.Notification.InvalidData);
            }

            return new BaseResultDto(false, Resource.Notification.InvalidData);
        }

        // ---------------------------------------------------------------- پت‌رسانِ همراه رزرو

        private async Task<BaseResultDto> PrepareVenueTripCheckoutAsync(PaymentStartDto dto, PaymentCallbackTypeEnum type,
            long reserveId, long userPetId, DateTime appointmentAt, bool eligible, Trip legacyTrip)
        {
            if (dto.VenuePetResan == null)
            {
                if (legacyTrip != null)
                {
                    Application.Services.TripSrv.TripSrv.LinkedPetResanTripHelper.ApplyPlatformFunding(legacyTrip);
                    await _context.SaveChangesAsync();
                }
                return null;
            }
            if (!eligible)
                return new BaseResultDto(false, Resource.Notification.InvalidData);
            if (legacyTrip != null)
                return new BaseResultDto(false, Resource.Notification.TripPetDeliveryAlreadyExistsForReserve);

            var quote = await _tripService.QuoteVenueTripAsync(type, reserveId, dto.UserId.Value, userPetId, appointmentAt, dto.VenuePetResan);
            if (!quote.IsSuccess)
                return new BaseResultDto(false, quote.Messages);

            dto.VenuePetResanDraft = quote.Data;
            return null;
        }

        private async Task<BaseResultDto> TryReplayVenueTripCheckoutAsync(PaymentStartDto dto, PaymentCallbackTypeEnum type, long reserveId)
        {
            if (!TryGetIdempotencyKey(out var key, out var error))
                return new BaseResultDto(false, error);
            if (key == null)
                return null;

            var payment = await _context.Payments.AsNoTracking().FirstOrDefaultAsync(p => p.IdempotencyKey == key);
            if (payment?.VenuePetResanDraft == null)
                return null;

            var draft = ReadVenuePetResanDraft(payment);
            if (draft == null || dto.VenuePetResan == null || payment.UserId != dto.UserId ||
                payment.CallBackTypeLabel != type.ToString() || payment.CallBackId != reserveId.ToString() ||
                JsonSerializer.Serialize(draft.Request) != JsonSerializer.Serialize(dto.VenuePetResan))
                return new BaseResultDto(false, Resource.Notification.PaymentIdempotencyKeyAlreadyUsedForDifferentCheckout);

            if (payment.IsSuccess == false || payment.IsSuccess == null && payment.CreateDate < DateTime.Now - PaymentAttemptRules.PendingAttemptLifetime)
                return new BaseResultDto(false, Resource.Notification.PaymentPreviousCheckoutAttemptFailed);

            var checkout = new PaymentStartDto
            {
                UserId = dto.UserId,
                CallBackTypeLabel = type.ToString(),
                CallBackId = reserveId.ToString(),
                MerchantId = dto.MerchantId ?? payment.MerchantId,
                Amount = payment.Amount,
                GrossAmount = payment.GrossAmount,
                RebateAmount = payment.RebateAmount,
                RebateId = payment.RebateId,
                WalletAmount = payment.WalletAmount,
                VenuePetResanDraft = draft
            };
            return await IsSameCheckoutAsync(payment, checkout)
                ? CreateIdempotentReplayResult(payment)
                : new BaseResultDto(false, Resource.Notification.PaymentIdempotencyKeyAlreadyUsedForDifferentCheckout);
        }

        private static VenuePetResanDraft ReadVenuePetResanDraft(Payment payment)
        {
            if (payment.VenuePetResanDraft == null)
                return null;
            try
            {
                return JsonSerializer.Deserialize<VenuePetResanDraft>(payment.VenuePetResanDraft);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private sealed record VenueReservationPayment(double PaymentPrice, double RebatePrice, double WalletPrice, DateTime AppointmentAt, long UserPetId, long? RebateId, bool FromWallet);

        private async Task<BaseResultDto> ValidateVenuePaymentSnapshotAsync(Payment payment, PaymentCallbackTypeEnum type, long reserveId,
            VenuePetResanDraft draft, bool? walletRequested = null)
        {
            var item = type switch
            {
                PaymentCallbackTypeEnum.ClinicReserve => await _context.ClinicReserves.AsNoTracking()
                    .Where(s => s.Id == reserveId && s.BookerId == payment.UserId && !s.IsCancel)
                    .Select(s => new VenueReservationPayment(s.PaymentPrice, s.RebatePrice, s.WalletPrice, s.DoDate, s.UserPetId, s.RebateId, s.FromWallet))
                    .FirstOrDefaultAsync(),
                PaymentCallbackTypeEnum.CoachReserve => await _context.CoachReserves.AsNoTracking()
                    .Where(s => s.Id == reserveId && s.BookerId == payment.UserId && !s.IsCancel)
                    .Select(s => new VenueReservationPayment(s.PaymentPrice, s.RebatePrice, s.WalletPrice, s.DoDate, s.UserPetId, s.RebateId, s.FromWallet))
                    .FirstOrDefaultAsync(),
                PaymentCallbackTypeEnum.GroomerReserve => await _context.GroomerReserves.AsNoTracking()
                    .Where(s => s.Id == reserveId && s.BookerId == payment.UserId && !s.IsCancel)
                    .Select(s => new VenueReservationPayment(s.PaymentPrice, s.RebatePrice, s.WalletPrice, s.DoDate, s.UserPetId, s.RebateId, s.FromWallet))
                    .FirstOrDefaultAsync(),
                _ => null
            };
            if (item == null)
                return new BaseResultDto(false, Resource.Notification.InvalidData);

            if (walletRequested.HasValue && walletRequested.Value != item.FromWallet)
                return new BaseResultDto(false, Resource.Notification.InvalidData);

            (double Payable, double Wallet) bundled;
            if (draft != null)
            {
                if (draft.Request?.Origin == null || draft.Request.Destination == null ||
                    draft.AppointmentAt != item.AppointmentAt || draft.UserPetId != item.UserPetId ||
                    !double.IsFinite(draft.Price) || draft.Price <= 0 ||
                    !double.IsFinite(draft.WalletPrice) || draft.WalletPrice < 0 || draft.WalletPrice > draft.PayablePrice)
                    return new BaseResultDto(false, Resource.Notification.InvalidData);
                bundled = (draft.PayablePrice, draft.WalletPrice);
            }
            else
            {
                bundled = await BundledSnapshotAsync(type, reserveId);
            }

            var total = item.PaymentPrice + bundled.Payable;
            var wallet = walletRequested.HasValue ? payment.WalletAmount : payment.IsOnline ? item.WalletPrice + bundled.Wallet : 0;
            if (wallet < 0 || wallet > total || walletRequested == false && wallet > bundled.Wallet)
                return new BaseResultDto(false, Resource.Notification.InvalidData);
            return item.RebateId == payment.RebateId && SnapshotMatches(payment, total + item.RebatePrice, item.RebatePrice, wallet, total - wallet)
                ? new BaseResultDto(true)
                : new BaseResultDto(false, Resource.Notification.InvalidData);
        }

        private async Task SetVenueWalletContributionAsync(PaymentCallbackTypeEnum type, long reserveId, double wallet)
        {
            object reserve = type switch
            {
                PaymentCallbackTypeEnum.ClinicReserve => await _context.ClinicReserves.FindAsync(reserveId),
                PaymentCallbackTypeEnum.CoachReserve => await _context.CoachReserves.FindAsync(reserveId),
                PaymentCallbackTypeEnum.GroomerReserve => await _context.GroomerReserves.FindAsync(reserveId),
                _ => throw new ArgumentOutOfRangeException(nameof(type))
            };
            var amount = _context.Entry(reserve).Property(nameof(Entities.Entities.ClinicField.ClinicReserve.WalletPrice));
            amount.CurrentValue = wallet;
            amount.IsModified = true;
        }

        private async Task<BaseResultDto> WithVenueTripAsync(PaymentCallbackTypeEnum type, long reserveId, long userId,
            bool useWallet, BaseResultDto reserveResult, VenuePetResanDraft draft)
        {
            if (draft == null)
                return await WithBundledTripAsync(type, reserveId, useWallet, reserveResult);
            if (reserveResult?.IsSuccess != true)
                return reserveResult;

            var result = await _tripService.CreatePaidVenueTripAsync(type, reserveId, userId, draft);
            if (!result.IsSuccess)
                return result;

            var tripId = result.Data;
            _postCommit.Add("announce-paid-venue-trip", services => services.GetRequiredService<ITripService>().AnnouncePaidVenueTripAsync(tripId));
            return reserveResult;
        }

        // سفرِ «منتظر پرداخت رزرو» (tracked)؛ null اگر نباشد.
        private Task<Entities.Entities.Trip> PendingBundledTripAsync(PaymentCallbackTypeEnum type, long reserveId) =>
            Application.Services.TripSrv.TripSrv.LinkedPetResanTripHelper
                .PendingBundled(_context.Trips.AsTracking(), type, reserveId)
                .OrderByDescending(t => t.Id)
                .FirstOrDefaultAsync();

        // مبلغ و سهم کیف پولِ سفرِ همراه رزرو برای اعتبارسنجی Snapshot پرداخت.
        private async Task<(double Payable, double Wallet)> BundledSnapshotAsync(PaymentCallbackTypeEnum type, long reserveId)
        {
            var row = await Application.Services.TripSrv.TripSrv.LinkedPetResanTripHelper
                .PendingBundled(_context.Trips.AsNoTracking(), type, reserveId)
                .OrderByDescending(t => t.Id)
                .Select(t => new { t.Price, t.PaymentPrice, t.WalletPrice, t.Discount })
                .FirstOrDefaultAsync();
            if (row == null)
                return (0, 0);
            var payable = row.PaymentPrice > 0 || row.Discount == row.Price ? row.PaymentPrice : row.Price;
            return (payable, row.WalletPrice);
        }

        // بعد از اعمالِ موفقِ پرداخت رزرو، سفرِ همراهش هم «پرداخت‌شده» و به راننده‌ها اعلام می‌شود (در همان تراکنش؛ شکست = برگشت کل).
        private async Task<BaseResultDto> WithBundledTripAsync(PaymentCallbackTypeEnum type, long reserveId, bool useWallet, BaseResultDto reserveResult)
        {
            if (reserveResult == null || !reserveResult.IsSuccess)
                return reserveResult;
            var trip = await _tripService.ConfirmBundledTripPaidAsync(type, reserveId, useWallet);
            return trip.IsSuccess ? reserveResult : trip;
        }

        private static bool SnapshotMatches(
            Entities.Entities.Payment payment,
            double grossAmount,
            double rebateAmount,
            double walletAmount,
            double gatewayAmount)
        {
            const double tolerance = 0.01;
            if (!payment.IsOnline)
            {
                return Math.Abs(payment.Amount - Math.Max(0, gatewayAmount + walletAmount)) <= tolerance;
            }
            return Math.Abs(payment.GrossAmount - grossAmount) <= tolerance &&
                   Math.Abs(payment.RebateAmount - rebateAmount) <= tolerance &&
                   Math.Abs(payment.WalletAmount - walletAmount) <= tolerance &&
                   Math.Abs(payment.Amount - Math.Max(0, gatewayAmount)) <= tolerance;
        }

        private async Task<BaseResultDto> ApplySuccessfulPaymentAsync(Entities.Entities.Payment payment, VenuePetResanDraft venueTripDraft)
        {
            if (payment.CallBackTypeLabel == TransferSettlementService.CallbackLabel)
            {
                if (payment.WalletAmount > 0)
                {
                    var debit = await _walletService.InsertAsyncDto(new WalletDto { PaymentId = payment.Id, UserId = payment.UserId,
                        Amount = payment.WalletAmount, IsIncrease = false, Painding = false, Name = $"پرداخت کسری پیش‌پرداخت انتقال رزرو ({payment.PaymentCode})" });
                    if (!debit.IsSuccess) return debit;
                }
                return await new TransferSettlementService(_context).VerifyAsync(payment.CallBackId, payment.UserId, payment.GrossAmount, false, payment.Id);
            }
            var useWallet = payment.IsOnline;

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.PastilAI.ToString())
            {
                if (!long.TryParse(payment.CallBackId, out var subscriptionId))
                {
                    return new BaseResultDto(false, Resource.Notification.InvalidData);
                }

                return await _pastilAiSubscriptionActivator.ActivateAfterPaymentAsync(subscriptionId, payment.Id);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.ProductOrder.ToString())
            {
                return await _productOrderService.ProductPaymentCallback(payment.CallBackId ?? payment.ProductOrderId, useWallet);
            }

            if (!long.TryParse(payment.CallBackId, out var referenceId))
            {
                if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.Wallet.ToString() ||
                    payment.Type?.Label == PaymentTypeEnum.PaymentType_Wallet.ToString())
                {
                    return await _walletService.WalletPaymentCallback(payment);
                }

                return new BaseResultDto(false, Resource.Notification.InvalidData);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.PansionReserve.ToString())
            {
                return await WithBundledTripAsync(PaymentCallbackTypeEnum.PansionReserve, referenceId, useWallet, await _pansionReserve.PansionReservePaymentCallback(referenceId, useWallet));
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.GroomerReserve.ToString())
            {
                return await WithVenueTripAsync(PaymentCallbackTypeEnum.GroomerReserve, referenceId, payment.UserId, useWallet,
                    await _groomerReserve.GroomerReservePaymentCallback(referenceId, useWallet), venueTripDraft);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.ClinicReserve.ToString())
            {
                return await WithVenueTripAsync(PaymentCallbackTypeEnum.ClinicReserve, referenceId, payment.UserId, useWallet,
                    await _clinicReserve.ClinicReservePaymentCallback(referenceId, useWallet), venueTripDraft);
            }
            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.CoachReserve.ToString())
            {
                return await WithVenueTripAsync(PaymentCallbackTypeEnum.CoachReserve, referenceId, payment.UserId, useWallet,
                    await _coachReserve.CoachReservePaymentCallback(referenceId, useWallet), venueTripDraft);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.SchoolReserve.ToString())
            {
                return await _schoolReserve.SchoolReservePaymentCallback(referenceId, useWallet);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.Trip.ToString())
            {
                return await _tripService.TripPaymentCallback(referenceId, useWallet);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.Cargo.ToString())
            {
                return await _cargoService.CargoPaymentCallback(referenceId, useWallet);
            }

            if (payment.CallBackTypeLabel == PaymentCallbackTypeEnum.ConsultationPurchase.ToString())
            {
                return await _consultationPurchaseActivator.ActivateAfterPaymentAsync(referenceId, payment.Id);
            }

            return new BaseResultDto(false, Resource.Notification.InvalidData);
        }

        private async Task<ManualPaymentTargetResult> ResolveManualPaymentTargetAsync(ManualPaymentDto dto)
        {
            if (dto.TargetType == PaymentCallbackTypeEnum.Wallet)
            {
                if (!dto.UserId.HasValue || !dto.Amount.HasValue || dto.Amount.Value <= 0 ||
                    !await _context.Users.AnyAsync(s => s.Id == dto.UserId.Value))
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.InvalidData);
                }

                return ManualPaymentTargetResult.Success(dto.UserId.Value, dto.Amount.Value, null);
            }

            if (string.IsNullOrWhiteSpace(dto.ReferenceId))
            {
                return ManualPaymentTargetResult.Fail(Resource.Notification.InvalidData);
            }

            if (dto.TargetType == PaymentCallbackTypeEnum.ProductOrder)
            {
                var item = await _context.ProductOrders.AsNoTracking()
                    .Where(s => s.Id == dto.ReferenceId)
                    .Select(s => new { s.UserId, s.PaymentPrice, s.IsPaid })
                    .FirstOrDefaultAsync();
                if (item == null)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.NothingFound);
                }
                if (item.IsPaid)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.PaymentOrderAlreadyPaid);
                }
                return ManualPaymentTargetResult.Success(item.UserId, item.PaymentPrice, dto.ReferenceId);
            }

            if (!long.TryParse(dto.ReferenceId, out var referenceId))
            {
                return ManualPaymentTargetResult.Fail(Resource.Notification.InvalidData);
            }

            if (dto.TargetType == PaymentCallbackTypeEnum.PansionReserve)
            {
                var item = await _context.PansionReserves.AsNoTracking()
                    .Where(s => s.Id == referenceId)
                    .Select(s => new { s.BookerId, s.PaymentPrice, s.IsReserved })
                    .FirstOrDefaultAsync();
                if (item == null)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.NothingFound);
                }
                if (item.IsReserved)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.PaymentReserveAlreadyPaid);
                }
                // پت‌رسانِ همراه رزرو هم با همین پرداخت تسویه می‌شود.
                var bundledManual = await BundledSnapshotAsync(PaymentCallbackTypeEnum.PansionReserve, referenceId);
                return ManualPaymentTargetResult.Success(item.BookerId, item.PaymentPrice + bundledManual.Payable, dto.ReferenceId);
            }

            if (dto.TargetType == PaymentCallbackTypeEnum.GroomerReserve)
            {
                var item = await _context.GroomerReserves.AsNoTracking()
                    .Where(s => s.Id == referenceId)
                    .Select(s => new { s.BookerId, s.PaymentPrice, s.IsReserved, s.IsCancel, s.RebateId, s.RebatePrice })
                    .FirstOrDefaultAsync();
                if (item == null)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.NothingFound);
                }
                if (item.IsReserved)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.PaymentReserveAlreadyPaid);
                }
                if (item.IsCancel)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.GroomerReserveCannotCancel);
                }
                // پت‌رسانِ همراه رزرو هم با همین پرداخت تسویه می‌شود.
                var bundledManual = await BundledSnapshotAsync(PaymentCallbackTypeEnum.GroomerReserve, referenceId);
                return ManualPaymentTargetResult.Success(item.BookerId, item.PaymentPrice + bundledManual.Payable, dto.ReferenceId,
                    rebateId: item.RebateId, rebateAmount: item.RebatePrice);
            }

            if (dto.TargetType == PaymentCallbackTypeEnum.ClinicReserve)
            {
                var item = await _context.ClinicReserves.AsNoTracking()
                    .Where(s => s.Id == referenceId)
                    .Select(s => new { s.BookerId, s.PaymentPrice, s.IsReserved, s.IsCancel, s.RebateId, s.RebatePrice })
                    .FirstOrDefaultAsync();
                if (item == null)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.NothingFound);
                }
                if (item.IsReserved)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.PaymentReserveAlreadyPaid);
                }
                if (item.IsCancel)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.ClinicReserveCannotCancel);
                }
                // پت‌رسانِ همراه رزرو هم با همین پرداخت تسویه می‌شود.
                var bundledManual = await BundledSnapshotAsync(PaymentCallbackTypeEnum.ClinicReserve, referenceId);
                return ManualPaymentTargetResult.Success(item.BookerId, item.PaymentPrice + bundledManual.Payable, dto.ReferenceId,
                    rebateId: item.RebateId, rebateAmount: item.RebatePrice);
            }
            if (dto.TargetType == PaymentCallbackTypeEnum.CoachReserve)
            {
                var item = await _context.CoachReserves.AsNoTracking()
                    .Where(s => s.Id == referenceId)
                    .Select(s => new { s.BookerId, s.PaymentPrice, s.IsReserved, s.IsCancel, s.RebateId, s.RebatePrice })
                    .FirstOrDefaultAsync();
                if (item == null)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.NothingFound);
                }
                if (item.IsReserved)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.PaymentReserveAlreadyPaid);
                }
                if (item.IsCancel)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.CoachReserveCannotCancel);
                }
                // پت‌رسانِ همراه رزرو هم با همین پرداخت تسویه می‌شود.
                var bundledManual = await BundledSnapshotAsync(PaymentCallbackTypeEnum.CoachReserve, referenceId);
                return ManualPaymentTargetResult.Success(item.BookerId, item.PaymentPrice + bundledManual.Payable, dto.ReferenceId,
                    rebateId: item.RebateId, rebateAmount: item.RebatePrice);
            }

            if (dto.TargetType == PaymentCallbackTypeEnum.SchoolReserve)
            {
                var item = await _context.SchoolReserves.AsNoTracking()
                    .Where(s => s.Id == referenceId)
                    .Select(s => new { s.BookerId, s.PaymentPrice, s.IsReserved })
                    .FirstOrDefaultAsync();
                if (item == null)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.NothingFound);
                }
                if (item.IsReserved)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.PaymentReserveAlreadyPaid);
                }
                return ManualPaymentTargetResult.Success(item.BookerId, item.PaymentPrice, dto.ReferenceId);
            }

            if (dto.TargetType == PaymentCallbackTypeEnum.Trip)
            {
                var item = await _context.Trips.AsNoTracking()
                    .Where(s => s.Id == referenceId)
                    .Select(s => new { s.UserId, s.PaymentPrice, s.IsPaid })
                    .FirstOrDefaultAsync();
                if (item == null)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.NothingFound);
                }
                if (item.IsPaid)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.PaymentTripAlreadyPaid);
                }
                return ManualPaymentTargetResult.Success(item.UserId, item.PaymentPrice, dto.ReferenceId);
            }

            if (dto.TargetType == PaymentCallbackTypeEnum.Cargo)
            {
                var item = await _context.Cargoes.AsNoTracking()
                    .Where(s => s.Id == referenceId)
                    .Select(s => new { UserId = s.UserPet.UserId, s.PaymentPrice, s.IsPaid })
                    .FirstOrDefaultAsync();
                if (item == null)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.NothingFound);
                }
                if (item.IsPaid)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.PaymentCargoRequestAlreadyPaid);
                }
                return ManualPaymentTargetResult.Success(item.UserId, item.PaymentPrice, dto.ReferenceId);
            }

            if (dto.TargetType == PaymentCallbackTypeEnum.PastilAI)
            {
                if (!dto.UserId.HasValue || !await _context.Users.AnyAsync(s => s.Id == dto.UserId.Value))
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.UserNotFound);
                }

                var plan = await _context.PastilAiPlans.AsNoTracking().FirstOrDefaultAsync(s =>
                    s.Id == referenceId && s.Active && s.PurchaseEnabled &&
                    s.Code != PastilAiPlanCode.Free.ToString());
                if (plan == null)
                {
                    return ManualPaymentTargetResult.Fail(Resource.Notification.NothingFound);
                }

                return ManualPaymentTargetResult.Success(dto.UserId.Value, (double)plan.Price, null, plan.Id);
            }

            return ManualPaymentTargetResult.Fail(Resource.Notification.InvalidData);
        }

        private static string GetPaymentTypeLabel(PaymentCallbackTypeEnum targetType)
        {
            return targetType switch
            {
                PaymentCallbackTypeEnum.ProductOrder => PaymentTypeEnum.PaymentType_ProductOrder.ToString(),
                PaymentCallbackTypeEnum.PansionReserve => PaymentTypeEnum.PaymentType_PansionReserve.ToString(),
                PaymentCallbackTypeEnum.SchoolReserve => PaymentTypeEnum.PaymentType_SchoolReserve.ToString(),
                PaymentCallbackTypeEnum.GroomerReserve => PaymentTypeEnum.PaymentType_GroomerReserve.ToString(),
                PaymentCallbackTypeEnum.ClinicReserve => PaymentTypeEnum.PaymentType_ClinicReserve.ToString(),
                PaymentCallbackTypeEnum.CoachReserve => PaymentTypeEnum.PaymentType_CoachReserve.ToString(),
                PaymentCallbackTypeEnum.Trip => PaymentTypeEnum.PaymentType_Trip.ToString(),
                PaymentCallbackTypeEnum.Cargo => PaymentTypeEnum.PaymentType_Cargo.ToString(),
                PaymentCallbackTypeEnum.PastilAI => PaymentTypeEnum.PaymentType_PastilAI.ToString(),
                PaymentCallbackTypeEnum.ConsultationPurchase => PaymentTypeEnum.PaymentType_ConsultationPurchase.ToString(),
                PaymentCallbackTypeEnum.Wallet => PaymentTypeEnum.PaymentType_Wallet.ToString(),
                _ => null
            };
        }

        private static long? ParseNullableLong(string value)
        {
            return long.TryParse(value, out var result) ? result : null;
        }

        private static string AppendDescription(string description, string message)
        {
            return string.IsNullOrWhiteSpace(description) ? message : $"{description} | {message}";
        }

        private static ManualPaymentVDto MapManualPayment(Entities.Entities.Payment payment, PaymentCallbackTypeEnum targetType)
        {
            return new ManualPaymentVDto
            {
                PaymentId = payment.Id,
                PaymentCode = payment.PaymentCode,
                TargetType = targetType,
                CallbackId = payment.CallBackId,
                UserId = payment.UserId,
                Amount = payment.Amount,
                FileId = payment.FileId,
                RefNumber = payment.RefNumber,
                Description = payment.Description,
                IsSuccess = payment.IsSuccess == true
            };
        }

        private async Task<string> CreateUniquePaymentCodeAsync()
        {
            for (var attempt = 0; attempt < 10; attempt++)
            {
                var token = PaymentCodeGenerator.CreatePaymentToken();
                if (!await _context.Payments.AsNoTracking().AnyAsync(payment => payment.PaymentCode == token))
                    return token;
            }

            throw new InvalidOperationException("امکان تولید توکن یکتای پرداخت وجود ندارد.");
        }

        private bool TryGetIdempotencyKey(out string idempotencyKey, out string error)
        {
            idempotencyKey = null;
            error = null;
            var request = _httpContextAccessor.HttpContext?.Request;
            if (request == null || !request.Headers.TryGetValue("Idempotency-Key", out var values))
                return true;

            var rawValue = values.Count == 1 ? values[0]?.Trim() : null;
            if (!Guid.TryParseExact(rawValue, "D", out var parsed) || parsed == Guid.Empty)
            {
                error = Resource.Notification.PaymentIdempotencyKeyHeaderMustBeValidUuid;
                return false;
            }

            idempotencyKey = parsed.ToString("D");
            return true;
        }

        private async Task<long?> ResolveCheckoutMerchantAsync(long? requestedId)
        {
            if (requestedId.HasValue && requestedId.Value != 0)
            {
                var requestedBank = await _context.Merchants.AsNoTracking()
                    .Where(s => s.Id == requestedId.Value).Select(s => (long?)s.BankId).FirstOrDefaultAsync();
                // Keep invalid and test IDs for the existing authorization check.
                if (!requestedBank.HasValue ||
                    !Application.Services.Order.MerchantSrv.MerchantGatewayRules.IsPublicBank(requestedBank.Value))
                    return requestedId;
            }

            return await _context.Merchants.AsNoTracking()
                .Where(s => s.Active && (s.BankId == (long)Common.Enumerable.MerchantEnum.parsian ||
                                        s.BankId == (long)Common.Enumerable.MerchantEnum.zarinpal))
                .OrderBy(s => s.BankId == (long)Common.Enumerable.MerchantEnum.parsian ? 0 : 1)
                .ThenBy(s => s.Id).Select(s => (long?)s.Id).FirstOrDefaultAsync();
        }

        private async Task<bool> IsSameCheckoutAsync(Payment payment, PaymentStartDto dto)
        {
            const double tolerance = 0.01;
            var sameMerchant = payment.MerchantId == dto.MerchantId;
            if (!sameMerchant && payment.MerchantId.HasValue && dto.MerchantId.HasValue)
            {
                // Public gateways are one automatic routing policy. A fallback must not
                // turn a replay into a different checkout. Test/other merchants stay distinct.
                var banks = await _context.Merchants.AsNoTracking()
                    .Where(s => s.Id == payment.MerchantId.Value || s.Id == dto.MerchantId.Value)
                    .Select(s => s.BankId).ToListAsync();
                sameMerchant = banks.Count == 2 && banks.All(
                    Application.Services.Order.MerchantSrv.MerchantGatewayRules.IsPublicBank);
            }
            return payment.UserId == dto.UserId &&
                   string.Equals(payment.CallBackTypeLabel, dto.CallBackTypeLabel, StringComparison.Ordinal) &&
                   string.Equals(payment.CallBackId, dto.CallBackId, StringComparison.Ordinal) &&
                   string.Equals(payment.VenuePetResanDraft, dto.VenuePetResanDraft == null ? null : JsonSerializer.Serialize(dto.VenuePetResanDraft), StringComparison.Ordinal) &&
                   sameMerchant &&
                   payment.RebateId == dto.RebateId &&
                   Math.Abs(payment.Amount - dto.Amount) <= tolerance &&
                   Math.Abs(payment.GrossAmount - dto.GrossAmount) <= tolerance &&
                   Math.Abs(payment.RebateAmount - dto.RebateAmount) <= tolerance &&
                   Math.Abs(payment.WalletAmount - dto.WalletAmount) <= tolerance;
        }

        private static BaseResultDto CreateIdempotentReplayResult(Payment payment)
        {
            var dto = new PaymentStartDto
            {
                PaymentId = payment.Id,
                PaymentCode = payment.PaymentCode,
                IsOnline = payment.IsOnline,
                MerchantId = payment.MerchantId,
                RebateId = payment.RebateId,
                ProductOrderId = payment.ProductOrderId,
                TripId = payment.TripId,
                CargoId = payment.CargoId,
                Amount = payment.Amount,
                GrossAmount = payment.GrossAmount,
                RebateAmount = payment.RebateAmount,
                WalletAmount = payment.WalletAmount,
                UserId = payment.UserId,
                TypeId = payment.TypeId,
                CallBackTypeLabel = payment.CallBackTypeLabel,
                CallBackId = payment.CallBackId,
                PaymentUrl = payment.PaymentUrl,
                PaymentIsLink = payment.PaymentIsLink
            };

            if (payment.IsSuccess == false && string.IsNullOrWhiteSpace(payment.PaymentUrl))
                return new BaseResultDto<PaymentStartDto>(false, Resource.Notification.PaymentPreviousCheckoutAttemptFailed, dto);

            if (payment.IsSuccess == null && string.IsNullOrWhiteSpace(payment.PaymentUrl))
                return new BaseResultDto<PaymentStartDto>(false, Resource.Notification.PaymentRequestBeingProcessedResubmitSame, dto);

            return new BaseResultDto<PaymentStartDto>(true, dto);
        }

        private async Task MarkManualPaymentDateAsync(PaymentCallbackTypeEnum targetType, string callbackId)
        {
            if (!long.TryParse(callbackId, out var referenceId))
            {
                return;
            }

            var now = DateTime.Now;
            if (targetType == PaymentCallbackTypeEnum.Trip)
            {
                await _context.Trips.Where(s => s.Id == referenceId)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(s => s.ManualPayDate, now));
            }

        }

        private sealed class ManualPaymentTargetResult
        {
            public bool IsSuccess { get; private set; }
            public string Error { get; private set; }
            public long UserId { get; private set; }
            public double Amount { get; private set; }
            public long? RebateId { get; private set; }
            public double RebateAmount { get; private set; }
            public string ReferenceId { get; set; }
            public long? PlanId { get; private set; }

            public static ManualPaymentTargetResult Success(long userId, double amount, string referenceId, long? planId = null,
                long? rebateId = null, double rebateAmount = 0)
            {
                return new ManualPaymentTargetResult
                {
                    IsSuccess = true,
                    UserId = userId,
                    Amount = amount,
                    RebateId = rebateId,
                    RebateAmount = rebateAmount,
                    ReferenceId = referenceId,
                    PlanId = planId
                };
            }

            public static ManualPaymentTargetResult Fail(string error)
            {
                return new ManualPaymentTargetResult
                {
                    IsSuccess = false,
                    Error = error
                };
            }
        }
    }
}
