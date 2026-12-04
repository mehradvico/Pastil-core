using System.Collections.Generic;
using Application.Common.Dto.Input;
using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Service;
using Application.Services.Order.MerchantSrv.Dto;
using Application.Services.Order.MerchantSrv.Iface;
using Application.Services.Order.PaymentGatewaySrv.Dto;
using Application.Services.Order.PaymentGatewaySrv.Iface;
using Application.Services.Order.PaymentSrv.Dto;
using Application.Services.Order.PaymentSrv;
using Application.Services.ReservationTransferSrv;
using AutoMapper;
using Entities.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Persistence.Interface;
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Application.Services.Order.MerchantSrv
{
    public class MerchantService : CommonSrv<Merchant, MerchantDto>, IMerchantService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper _mapper;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IPaymentGatewayResolver _gatewayResolver;
        private readonly IPaymentTestModeService _paymentTestModeService;
        private readonly ILogger<MerchantService> _logger;
        private readonly byte[] _encryptionKey;
        private const string EncryptedPrefix = "enc:v1:";

        public MerchantService(
            IDataBaseContext context,
            IMapper mapper,
            IHttpContextAccessor httpContextAccessor,
            IPaymentGatewayResolver gatewayResolver,
            IPaymentTestModeService paymentTestModeService,
            IConfiguration configuration,
            ILogger<MerchantService> logger)
            : base(context, mapper)
        {
            _context = context;
            _mapper = mapper;
            _httpContextAccessor = httpContextAccessor;
            _gatewayResolver = gatewayResolver;
            _paymentTestModeService = paymentTestModeService;
            _logger = logger;
            _encryptionKey = ParseEncryptionKey(configuration["Security:MerchantEncryptionKey"]);
        }

        public override async Task<BaseResultDto<MerchantDto>> InsertAsyncDto(MerchantDto dto)
        {
            if (_encryptionKey == null)
                return new BaseResultDto<MerchantDto>(false, Resource.Notification.MerchantGatewayEncryptionKeyNotConfigured, null);

            var protectedDto = CopyDto(dto);
            ProtectDto(protectedDto);
            var result = await base.InsertAsyncDto(protectedDto);
            return result.IsSuccess
                ? new BaseResultDto<MerchantDto>(true, MaskDto(dto, result.Data?.Id ?? 0))
                : new BaseResultDto<MerchantDto>(false, result.Messages, null);
        }

        public async Task<BaseResultDto> UpdateSecureAsyncDto(MerchantDto dto)
        {
            if (_encryptionKey == null)
                return new BaseResultDto(false, Resource.Notification.MerchantGatewayEncryptionKeyNotConfigured);

            var merchant = await _context.Merchants.AsTracking().FirstOrDefaultAsync(s => s.Id == dto.Id);
            if (merchant == null)
                return new BaseResultDto(false, Resource.Notification.NothingFound);

            merchant.BankId = dto.BankId;
            merchant.Active = dto.Active;
            merchant.Username = ProtectIfProvided(dto.Username, merchant.Username);
            merchant.Password = ProtectIfProvided(dto.Password, merchant.Password);
            merchant.PrivateKey = ProtectIfProvided(dto.PrivateKey, merchant.PrivateKey);
            merchant.TerminalKey = ProtectIfProvided(dto.TerminalKey, merchant.TerminalKey);
            merchant.MerchantNo = ProtectIfProvided(dto.MerchantNo, merchant.MerchantNo);
            await _context.SaveChangesAsync();
            return new BaseResultDto(true);
        }

        public BaseSearchDto<MerchantVDto> Search(BaseInputDto baseSearchDto, bool hideTestGateway = false, IReadOnlyCollection<long> onlyBankIds = null)
        {
            var query = _context.Merchants
                .Include(s => s.Bank)
                .ThenInclude(s => s.Picture)
                .AsQueryable();

            if (hideTestGateway)
            {
                query = query.Where(s => s.BankId != (long)MerchantEnum.pastilTest);
            }

            if (onlyBankIds != null)
            {
                query = query.Where(s => onlyBankIds.Contains(s.BankId));
            }

            if (!string.IsNullOrEmpty(baseSearchDto.Q))
            {
                query = query.Where(s => s.Bank.Name.Contains(baseSearchDto.Q));
            }

            if (baseSearchDto.Available.HasValue)
            {
                query = query.Where(s => s.Active == baseSearchDto.Available);
            }

            query = query.OrderBy(s => s.BankId == (long)MerchantEnum.parsian ? 0 :
                s.BankId == (long)MerchantEnum.zarinpal ? 1 : 2).ThenBy(s => s.Id);
            return new BaseSearchDto<Merchant, MerchantVDto>(baseSearchDto, query, _mapper);
        }

        public async Task<BaseResultDto> StartAsync(PaymentStartDto dto)
        {
            var merchant = await _context.Merchants
                .AsTracking()
                .Include(s => s.Bank)
                .FirstOrDefaultAsync(s => s.Id == dto.MerchantId);

            if (merchant == null || !merchant.Active)
            {
                return new BaseResultDto<PaymentStartDto>(
                    false,
                    Resource.Notification.PleaseSelectTheMerchant,
                    dto);
            }

            await ProtectLegacySecretsAsync(merchant);

            if (_paymentTestModeService.IsEnabled)
            {
                _paymentTestModeService.ConfigureStartResult(dto);
                return new BaseResultDto<PaymentStartDto>(true, dto);
            }

            // پیام مشخص - قبلاً همین شرط با پیام عمومی Unsuccess برمی‌گشت و علت واقعی
            // (کلید رمزنگاری Security:MerchantEncryptionKey تنظیم نشده) کاملاً پنهان می‌ماند؛
            // این دقیقاً همون پیامیه که InsertAsyncDto/UpdateSecureAsyncDto از قبل برای همین
            // شرط استفاده می‌کنن، فقط اینجا (مسیر واقعی پرداخت مشتری) استفاده نشده بود.
            if (_encryptionKey == null)
                return new BaseResultDto(false, Resource.Notification.MerchantGatewayEncryptionKeyNotConfigured);

            var gateway = _gatewayResolver.Resolve((MerchantEnum)merchant.BankId);
            var gatewayMerchant = TryCreateGatewayMerchant(merchant);
            if (gatewayMerchant == null)
                return new BaseResultDto(false, Resource.Notification.MerchantGatewayCredentialsDecryptionFailed);
            var gatewayWatch = System.Diagnostics.Stopwatch.StartNew();
            var gatewayResult = await gateway.StartAsync(dto, gatewayMerchant);
            _logger.LogInformation("Payment gateway {Provider} start for payment {PaymentId} took {ElapsedMs} ms (success: {Success}).",
                gateway.Provider, dto.PaymentId, gatewayWatch.ElapsedMilliseconds, gatewayResult.IsSuccess);

            // A start timeout happens before redirecting the user. Never switch providers
            // during callback/verify, where money may already have been collected.
            if (MerchantGatewayRules.ShouldFallbackToZarinpal(merchant.BankId, dto.Amount, gatewayResult))
            {
                var fallback = await _context.Merchants.AsTracking().Include(s => s.Bank)
                    .Where(s => s.Active && s.BankId == (long)MerchantEnum.zarinpal)
                    .OrderBy(s => s.Id).FirstOrDefaultAsync();
                if (fallback != null)
                {
                    await ProtectLegacySecretsAsync(fallback);
                    var fallbackMerchant = TryCreateGatewayMerchant(fallback);
                    if (fallbackMerchant != null)
                    {
                        _logger.LogWarning("Parsian unavailable for payment {PaymentId}; starting ZarinPal merchant {MerchantId}.",
                            dto.PaymentId, fallback.Id);
                        merchant = fallback;
                        gateway = _gatewayResolver.Resolve(MerchantEnum.zarinpal);
                        gatewayWatch.Restart();
                        gatewayResult = await gateway.StartAsync(dto, fallbackMerchant);
                        _logger.LogInformation("Payment gateway {Provider} fallback start for payment {PaymentId} took {ElapsedMs} ms (success: {Success}).",
                            gateway.Provider, dto.PaymentId, gatewayWatch.ElapsedMilliseconds, gatewayResult.IsSuccess);
                    }
                }
            }

            dto.MerchantId = merchant.Id;
            dto.Merchant = _mapper.Map<MerchantVDto>(merchant);

            if (!gatewayResult.IsSuccess)
            {
                return new BaseResultDto<PaymentStartDto>(
                    false,
                    gatewayResult.ErrorMessage,
                    dto);
            }

            dto.PaymentIsLink = gatewayResult.PaymentIsLink;
            dto.PaymentUrl = gatewayResult.PaymentIsLink
                ? gatewayResult.PaymentUrl
                : gatewayResult.HtmlForm;
            dto.GatewayToken = gatewayResult.Token;

            return new BaseResultDto<PaymentStartDto>(true, dto);
        }

        public async Task<BaseResultDto> CallbackAsync(Payment payment)
        {
            if (payment == null)
            {
                return new BaseResultDto(false, Resource.Notification.Unsuccess);
            }

            var request = _httpContextAccessor.HttpContext?.Request;
            if (request == null)
            {
                return new BaseResultDto(false, Resource.Notification.Unsuccess);
            }

            if (_paymentTestModeService.IsEnabled)
            {
                var testResult = _paymentTestModeService.CreateCallbackResult(payment, request);
                return await SaveCallbackResultAsync(payment, testResult, true);
            }

            var merchant = await _context.Merchants
                .AsTracking()
                .Include(s => s.Bank)
                .FirstOrDefaultAsync(s => s.Id == payment.MerchantId);

            if (merchant == null || !merchant.Active)
            {
                return new BaseResultDto(false, Resource.Notification.Unsuccess);
            }

            await ProtectLegacySecretsAsync(merchant);

            if (_encryptionKey == null)
                return new BaseResultDto(false, Resource.Notification.MerchantGatewayEncryptionKeyNotConfigured);

            var gateway = _gatewayResolver.Resolve((MerchantEnum)merchant.BankId);
            var gatewayMerchant = TryCreateGatewayMerchant(merchant);
            if (gatewayMerchant == null)
                return new BaseResultDto(false, Resource.Notification.MerchantGatewayCredentialsDecryptionFailed);
            var gatewayWatch = System.Diagnostics.Stopwatch.StartNew();
            var gatewayResult = await gateway.CallbackAsync(payment, gatewayMerchant, request);
            // Once a confirmation has an unknown outcome, a browser decline or malformed repeat callback cannot release the money.
            if (payment.CallBackTypeLabel == TransferSettlementService.CallbackLabel &&
                (payment.GatewayStatus is PaymentAttemptRules.TransferBankPending or PaymentAttemptRules.TransferVerifyingPending or PaymentAttemptRules.VerifyingGatewayStatus) &&
                !gatewayResult.IsSuccess && !gatewayResult.IsPending &&
                !(merchant.BankId == (long)MerchantEnum.zarinpal && gatewayResult.Token == payment.Token && int.TryParse(gatewayResult.Description, out _)))
                gatewayResult.IsPending = true;
            _logger.LogInformation("Payment gateway {Provider} callback for payment {PaymentId} took {ElapsedMs} ms (success: {Success}, pending: {Pending}).",
                gateway.Provider, payment.Id, gatewayWatch.ElapsedMilliseconds, gatewayResult.IsSuccess, gatewayResult.IsPending);

            // درگاه تستی پاستیل پول واقعی جابه‌جا نمی‌کند: نتیجه‌اش TEST_ ثبت می‌شود تا از تسویه و بازپرداخت کنار بماند
            return await SaveCallbackResultAsync(payment, gatewayResult, merchant.BankId == (long)MerchantEnum.pastilTest);
        }

        // کاربر در زرین‌پال پرداخت کرد ولی مرورگرش هرگز به callback برنگشت (بستن صفحه، قطع اینترنت، WebView): بدون این، پول
        // تأیید نمی‌شد، بانک برمی‌گرداند و رزرو ثبت نمی‌شد. نتیجه‌ی ناموفق ذخیره نمی‌شود چون ممکن است کاربر هنوز روی درگاه باشد
        // و callback واقعی‌اش بعداً برسد. فعلاً فقط زرین‌پال (verify با Authority ذخیره‌شده و مبلغ همین پرداخت).
        public async Task<BaseResultDto> ReconcileUnconfirmedAsync(Payment payment)
        {
            if (payment == null || _paymentTestModeService.IsEnabled || string.IsNullOrWhiteSpace(payment.Token))
                return new BaseResultDto(false);

            var merchant = await _context.Merchants.AsTracking().Include(s => s.Bank)
                .FirstOrDefaultAsync(s => s.Id == payment.MerchantId);
            if (merchant == null || !merchant.Active || merchant.BankId != (long)MerchantEnum.zarinpal || _encryptionKey == null)
                return new BaseResultDto(false);

            await ProtectLegacySecretsAsync(merchant);
            if (_gatewayResolver.Resolve(MerchantEnum.zarinpal) is not Application.Services.Order.PaymentGatewaySrv.Gateways.ZarinPalGateway zarinPal)
                return new BaseResultDto(false);
            var gatewayMerchant = TryCreateGatewayMerchant(merchant);
            if (gatewayMerchant == null)
                return new BaseResultDto(false);

            var result = await zarinPal.VerifyStoredAuthorityAsync(payment, gatewayMerchant);
            if (!result.IsSuccess)
            {
                if (payment.CallBackTypeLabel == TransferSettlementService.CallbackLabel &&
                    (result.IsPending || payment.CreateDate < DateTime.Now - PaymentAttemptRules.PendingAttemptLifetime))
                    return await SaveCallbackResultAsync(payment, result, false);
                return new BaseResultDto(false);
            }
            return await SaveCallbackResultAsync(payment, result, false);
        }

        // برگشت وجه یک پرداخت تأییدشده‌ی اعمال‌نشده به کارت مشتری از طریق خود بانک. فعلاً فقط پارسیان (سند ۱۰۰۱۲۱).
        // IsSuccess = برگشت انجام شد؛ Code=PaymentVerificationPending = جواب قطعی نرسید؛ بقیه = برگشت انجام نشد/پشتیبانی نمی‌شود.
        // نتیجه روی پرداخت ذخیره نمی‌شود؛ PaymentService وضعیت را خودش ثبت می‌کند.
        public async Task<BaseResultDto> ReverseAsync(Payment payment)
        {
            if (payment == null || _paymentTestModeService.IsEnabled || string.IsNullOrWhiteSpace(payment.Token))
                return new BaseResultDto(false);

            var merchant = await _context.Merchants.AsTracking().Include(s => s.Bank)
                .FirstOrDefaultAsync(s => s.Id == payment.MerchantId);
            if (merchant == null || !merchant.Active || merchant.BankId != (long)MerchantEnum.parsian || _encryptionKey == null)
                return new BaseResultDto(false);

            await ProtectLegacySecretsAsync(merchant);
            if (_gatewayResolver.Resolve(MerchantEnum.parsian) is not Application.Services.Order.PaymentGatewaySrv.Gateways.ParsianGateway parsian)
                return new BaseResultDto(false);
            var gatewayMerchant = TryCreateGatewayMerchant(merchant);
            if (gatewayMerchant == null)
                return new BaseResultDto(false);

            var result = await parsian.ReverseAsync(payment, gatewayMerchant);
            if (result.IsPending)
                return new BaseResultDto(false, Resource.Notification.PaymentVerificationPending, (int)ResultCodeEnum.PaymentVerificationPending);
            return new BaseResultDto(result.IsSuccess, result.Description);
        }

        private async Task<BaseResultDto> SaveCallbackResultAsync(
            Payment payment,
            GatewayCallbackResultDto result,
            bool isTestMode)
        {
            // verify جواب قطعی نگرفت: قبلاً همین حالت «ناموفق» ثبت می‌شد و پرداختی که بانک تأیید کرده بود برای همیشه از job تطبیق
            // (که فقط پرداخت‌های بدون نتیجه را می‌بیند) و اعمال روی سفارش جا می‌ماند. حالا بدون نتیجه می‌ماند تا قطعی شود.
            if (result.IsPending)
            {
                if (payment.CallBackTypeLabel == TransferSettlementService.CallbackLabel)
                    await _context.Payments.Where(p => p.Id == payment.Id && p.IsSuccess == null)
                        .ExecuteUpdateAsync(s => s.SetProperty(p => p.GatewayStatus, PaymentAttemptRules.TransferBankPending));
                return new BaseResultDto(false, result.ErrorMessage ?? Resource.Notification.PaymentVerificationPending, (int)ResultCodeEnum.PaymentVerificationPending);
            }

            var gatewayStatus = isTestMode
                ? result.IsSuccess ? "TEST_SUCCESS" : "TEST_FAILED"
                : result.IsSuccess ? "SUCCESS" : "FAILED";
            var description = result.Description ?? result.ErrorMessage;

            // Callback providers and browsers may deliver the same result at the
            // same time. Only the first result may transition an unverified payment;
            // a late verification must never overwrite an already-applied payment.
            var updatedRows = await _context.Payments
                .Where(item => item.Id == payment.Id &&
                               item.IsSuccess == null &&
                               item.AppliedDate == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.IsSuccess, result.IsSuccess)
                    .SetProperty(item => item.RefNumber, result.RefNumber)
                    .SetProperty(item => item.Token, result.Token)
                    .SetProperty(item => item.GatewayStatus, gatewayStatus)
                    .SetProperty(item => item.Description, description));

            await _context.Entry(payment).ReloadAsync();
            if (updatedRows == 1)
                return new BaseResultDto(result.IsSuccess, result.ErrorMessage);

            // Another request already persisted the gateway result (or applied the
            // payment). Return that durable outcome instead of overwriting it.
            return new BaseResultDto(
                payment.IsSuccess == true || payment.AppliedDate.HasValue,
                payment.IsSuccess == true || payment.AppliedDate.HasValue
                    ? null
                    : payment.Description ?? result.ErrorMessage);
        }

        private static byte[] ParseEncryptionKey(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;
            try
            {
                var key = Convert.FromBase64String(value.Trim());
                return key.Length == 32 ? key : null;
            }
            catch (FormatException)
            {
                return null;
            }
        }

        private string ProtectIfProvided(string value, string currentValue) =>
            string.IsNullOrWhiteSpace(value) ? currentValue : Protect(value.Trim());

        private async Task ProtectLegacySecretsAsync(Merchant merchant)
        {
            if (_encryptionKey == null || merchant == null)
                return;

            var values = new[]
            {
                merchant.Username,
                merchant.Password,
                merchant.PrivateKey,
                merchant.TerminalKey,
                merchant.MerchantNo
            };
            if (!values.Any(value => !string.IsNullOrWhiteSpace(value) &&
                                     !value.StartsWith(EncryptedPrefix, StringComparison.Ordinal)))
                return;

            merchant.Username = Protect(merchant.Username);
            merchant.Password = Protect(merchant.Password);
            merchant.PrivateKey = Protect(merchant.PrivateKey);
            merchant.TerminalKey = Protect(merchant.TerminalKey);
            merchant.MerchantNo = Protect(merchant.MerchantNo);
            await _context.SaveChangesAsync();
        }

        private void ProtectDto(MerchantDto dto)
        {
            dto.Username = ProtectIfProvided(dto.Username, null);
            dto.Password = ProtectIfProvided(dto.Password, null);
            dto.PrivateKey = ProtectIfProvided(dto.PrivateKey, null);
            dto.TerminalKey = ProtectIfProvided(dto.TerminalKey, null);
            dto.MerchantNo = ProtectIfProvided(dto.MerchantNo, null);
        }

        private string Protect(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.StartsWith(EncryptedPrefix, StringComparison.Ordinal))
                return value;
            var nonce = RandomNumberGenerator.GetBytes(12);
            var tag = new byte[16];
            var plain = Encoding.UTF8.GetBytes(value);
            var cipher = new byte[plain.Length];
            using var aes = new AesGcm(_encryptionKey, 16);
            aes.Encrypt(nonce, plain, cipher, tag);
            var payload = new byte[nonce.Length + tag.Length + cipher.Length];
            Buffer.BlockCopy(nonce, 0, payload, 0, nonce.Length);
            Buffer.BlockCopy(tag, 0, payload, nonce.Length, tag.Length);
            Buffer.BlockCopy(cipher, 0, payload, nonce.Length + tag.Length, cipher.Length);
            return EncryptedPrefix + Convert.ToBase64String(payload);
        }

        private string Unprotect(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || !value.StartsWith(EncryptedPrefix, StringComparison.Ordinal))
                return value;
            var payload = Convert.FromBase64String(value[EncryptedPrefix.Length..]);
            if (payload.Length < 29)
                throw new CryptographicException();
            var nonce = payload[..12];
            var tag = payload[12..28];
            var cipher = payload[28..];
            var plain = new byte[cipher.Length];
            using var aes = new AesGcm(_encryptionKey, 16);
            aes.Decrypt(nonce, cipher, tag, plain);
            return Encoding.UTF8.GetString(plain);
        }

        private Merchant TryCreateGatewayMerchant(Merchant source)
        {
            if (_encryptionKey == null)
                return null;
            try
            {
                return new Merchant
                {
                    Id = source.Id,
                    BankId = source.BankId,
                    Active = source.Active,
                    Bank = source.Bank,
                    Username = Unprotect(source.Username),
                    Password = Unprotect(source.Password),
                    PrivateKey = Unprotect(source.PrivateKey),
                    TerminalKey = Unprotect(source.TerminalKey),
                    MerchantNo = Unprotect(source.MerchantNo)
                };
            }
            catch (CryptographicException ex)
            {
                _logger.LogError(ex, "Failed to decrypt gateway credentials for merchant {MerchantId}. The stored ciphertext may not match Security:MerchantEncryptionKey.", source.Id);
                return null;
            }
        }

        private static MerchantDto CopyDto(MerchantDto dto) => new()
        {
            Id = dto.Id,
            BankId = dto.BankId,
            Active = dto.Active,
            Username = dto.Username,
            Password = dto.Password,
            PrivateKey = dto.PrivateKey,
            TerminalKey = dto.TerminalKey,
            MerchantNo = dto.MerchantNo
        };

        private static MerchantDto MaskDto(MerchantDto dto, long id) => new()
        {
            Id = id,
            BankId = dto.BankId,
            Active = dto.Active
        };
    }
}
