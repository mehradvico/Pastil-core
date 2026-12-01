using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;

namespace Application.Services.FinanceSrvs.HesabfaSrv
{
    public sealed class HesabfaOptions
    {
        public bool Enabled { get; set; }
        public bool AutoSync { get; set; }
        public bool NativeIncomeAutoSync { get; set; }
        public DateTime? NativeIncomeStartDate { get; set; }
        public string NativeGrossIncomeAccount { get; set; }
        public string NativeIncomeClearingAccount { get; set; }
        public string NativeCustomerAdvanceAccount { get; set; }
        public int NativeIncomeBatchSize { get; set; } = 25;
        public int NativeIncomeMaxSources { get; set; } = 10000;
        public bool IncludeOpeningBalances { get; set; }
        public bool IncludeProviderSettlementDetails { get; set; }
        public string ApiKey { get; set; }
        public string LoginToken { get; set; }
        public int YearId { get; set; }
        public string Instance { get; set; } = "Pastil";
        public int MaxRowsPerDay { get; set; } = 10000;
        public string CustomerAccount { get; set; } = "دارایی ها : دارایی های جاری : حساب های دریافتنی : حساب های دریافتنی";
        public string ProviderAccount { get; set; } = "بدهی ها : بدهیهای جاری : حساب ها و اسناد پرداختنی : حساب های پرداختنی";
        public string FundsAccount { get; set; } = "دارایی ها : دارایی های جاری : موجودی نقد و بانک : وجوه در راه";
        public string DeliveryAccount { get; set; } = "بدهی ها : بدهیهای جاری : سایر حساب های پرداختنی : سایر هزینه های پرداختنی";
        public string RevenueAccount { get; set; } = "درآمد : درآمد های عملیاتی : درآمد حاصل از فروش خدمات";
        public string AdjustmentAccount { get; set; } = "دارایی ها : دارایی های جاری : سایر حساب های دریافتنی : سایر حساب های دریافتنی";
        public string OpeningEquityAccount { get; set; } = "حقوق صاحبان سهام : حقوق صاحبان سهام : سود یا زیان انباشته (سنواتی)";
        public string PromotionAccount { get; set; } = "هزینه ها : هزینه های بازاریابی و توزیع و فروش : هزینه آگهی و تبلیغات";

        public HesabfaOptions ForYear(int yearId)
        {
            var copy = (HesabfaOptions)MemberwiseClone();
            copy.YearId = yearId;
            copy.Validate();
            return copy;
        }

        public static HesabfaOptions Read(IConfiguration configuration)
        {
            var options = new HesabfaOptions();
            configuration.GetSection("Hesabfa").Bind(options);
            return options;
        }

        public void Validate()
        {
            if (!Enabled || string.IsNullOrWhiteSpace(ApiKey) || string.IsNullOrWhiteSpace(LoginToken))
                throw new HesabfaException("اتصال حسابفا فعال نیست یا کلید و توکن در تنظیمات امن سرور وارد نشده‌اند.");
            if (YearId <= 0)
                throw new HesabfaException("Hesabfa:YearId باید شناسهٔ صریح سال مالی مقصد باشد.");
            if (string.IsNullOrWhiteSpace(Instance) || Instance.Length > 40)
                throw new HesabfaException("Hesabfa:Instance باید شناسه‌ای ثابت با حداکثر ۴۰ کاراکتر باشد.");
            if (MaxRowsPerDay < 100 || MaxRowsPerDay > 50000)
                throw new HesabfaException("Hesabfa:MaxRowsPerDay باید بین ۱۰۰ و ۵۰۰۰۰ باشد.");
        }

        public IEnumerable<(string Path, int Detail)> Accounts()
        {
            yield return (CustomerAccount, 1);
            yield return (ProviderAccount, 1);
            yield return (RevenueAccount, 5);
            yield return (FundsAccount, 6);
            yield return (DeliveryAccount, 6);
            yield return (AdjustmentAccount, 6);
            yield return (PromotionAccount, 6);
            if (IncludeOpeningBalances) yield return (OpeningEquityAccount, 0);
        }

        public void ValidateNativeIncome()
        {
            Validate();
            if (!NativeIncomeStartDate.HasValue || NativeIncomeStartDate.Value.Year < 2000)
                throw new HesabfaException("تاریخ شروع رسیدهای درآمد باید صریحاً تنظیم شود؛ سوابق قبلی نیاز به مهاجرت جداگانه دارند.");
            var paths = new[] { NativeGrossIncomeAccount, NativeIncomeClearingAccount, NativeCustomerAdvanceAccount };
            if (Array.Exists(paths, string.IsNullOrWhiteSpace) || new HashSet<string>(paths, StringComparer.Ordinal).Count != 3)
                throw new HesabfaException("سه حساب مستقل درآمد ناخالص، واسط رسید و پیش‌دریافت مشتری برای رسید درآمد لازم است.");
            if (Array.Exists(paths, path => path == RevenueAccount || path == CustomerAccount || path == ProviderAccount
                || path == FundsAccount || path == DeliveryAccount || path == AdjustmentAccount))
                throw new HesabfaException("حساب‌های اختصاصی رسید درآمد نباید با حساب‌های دفتر فعلی یکی باشند.");
            if (!NativeGrossIncomeAccount.StartsWith("درآمد : ", StringComparison.Ordinal)
                || !NativeIncomeClearingAccount.StartsWith("دارایی ها : ", StringComparison.Ordinal)
                || !NativeCustomerAdvanceAccount.StartsWith("بدهی ها : ", StringComparison.Ordinal))
                throw new HesabfaException("حساب درآمد ناخالص باید درآمدی و حساب پیش‌دریافت باید بدهی باشد.");
            if (NativeIncomeBatchSize < 1 || NativeIncomeBatchSize > 100 || NativeIncomeMaxSources < NativeIncomeBatchSize || NativeIncomeMaxSources > 100000)
                throw new HesabfaException("سقف پردازش رسید درآمد معتبر نیست.");
        }
    }

    public class HesabfaException : Exception
    {
        public int ErrorCode { get; }
        public bool OutcomeUnknown { get; }
        public HesabfaException(string message, int errorCode = 0, bool outcomeUnknown = false) : base(message)
        {
            ErrorCode = errorCode;
            OutcomeUnknown = outcomeUnknown;
        }
    }

    internal sealed class HesabfaLedgerLimitException : HesabfaException
    {
        public HesabfaLedgerLimitException() : base("تعداد آرتیکل‌های روز از سقف تنظیم‌شده بیشتر است؛ سند ناقص ارسال نمی‌شود.") { }
    }
}
