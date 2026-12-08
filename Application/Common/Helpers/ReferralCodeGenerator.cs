using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace Application.Common.Helpers
{
    public static class ReferralCodeGenerator
    {
        private const int MaximumAttemptCount = 50;

        public static Task<string> CreateUserCodeAsync(IDataBaseContext context)
        {
            return CreateAsync(context, prefix: null, randomDigitCount: 7);
        }

        public static Task<string> CreateClinicCodeAsync(IDataBaseContext context)
        {
            return CreateAsync(context, prefix: "1", randomDigitCount: 9);
        }

        public static Task<string> CreateStoreCodeAsync(IDataBaseContext context)
        {
            return CreateAsync(context, prefix: "2", randomDigitCount: 9);
        }

        public static Task<string> CreateGroomerCodeAsync(IDataBaseContext context)
        {
            return CreateAsync(context, prefix: "3", randomDigitCount: 9);
        }

        public static Task<string> CreateCoachCodeAsync(IDataBaseContext context)
        {
            return CreateAsync(context, prefix: "4", randomDigitCount: 9);
        }

        private static async Task<string> CreateAsync(
            IDataBaseContext context,
            string prefix,
            int randomDigitCount)
        {
            var minimum = randomDigitCount == 7 ? 1_000_000 : 0;
            var maximum = randomDigitCount == 7 ? 10_000_000 : 1_000_000_000;
            var codes = context.Users.Select(item => item.ReferralCode);
            if (prefix != null)
            {
                codes = codes.Concat(context.Clinics.Select(item => item.ReferralCode))
                    .Concat(context.Stores.Select(item => item.ReferralCode))
                    .Concat(context.Groomers.Select(item => item.ReferralCode))
                    .Concat(context.Coaches.Select(item => item.ReferralCode));
            }

            for (var attempt = 0; attempt < MaximumAttemptCount; attempt++)
            {
                var randomPart = RandomNumberGenerator.GetInt32(minimum, maximum)
                    .ToString($"D{randomDigitCount}");
                var code = string.Concat(prefix, randomPart);

                if (!await codes.AnyAsync(existing => existing == code))
                {
                    return code;
                }
            }

            throw new InvalidOperationException("Unable to generate a unique referral code.");
        }
    }
}
