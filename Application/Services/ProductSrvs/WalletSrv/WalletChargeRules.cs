using System;

namespace Application.Services.ProductSrvs.WalletSrv
{
    public static class WalletChargeRules
    {
        public const double MinAmount = 10_000;
        public const double MaxAmount = 10_000_000;

        public static bool IsValid(double amount) =>
            !double.IsNaN(amount) && !double.IsInfinity(amount) &&
            amount == Math.Floor(amount) &&
            amount >= MinAmount && amount <= MaxAmount;
    }
}
