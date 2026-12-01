using Entities.Entities.Security;
using System.Collections.Generic;
using System.Linq;

namespace Application.Services.Accounting.UserSrv.Dto
{
    public sealed record ReferralSourceOptionDto(RegistrationReferralSource Value, string Label, int CodeLength, int OtherTextMaxLength = 0)
    {
        public static IReadOnlyList<ReferralSourceOptionDto> Options { get; } = new List<ReferralSourceOptionDto>
        {
            new(RegistrationReferralSource.Clinic, "کلینیک", 10),
            new(RegistrationReferralSource.PetShop, "پت‌شاپ", 10),
            new(RegistrationReferralSource.Groomer, "آرایشگاه", 10),
            new(RegistrationReferralSource.Coach, "مربی", 10),
            new(RegistrationReferralSource.SocialMedia, "شبکه‌های اجتماعی", 0),
            new(RegistrationReferralSource.Google, "گوگل", 0),
            new(RegistrationReferralSource.Acquaintances, "دوستان و آشنایان", 7),
            new(RegistrationReferralSource.Other, "سایر", 0, User.ReferralOtherTextMaxLength)
        }.AsReadOnly();

        public static ReferralSourceOptionDto Find(RegistrationReferralSource source) =>
            Options.FirstOrDefault(option => option.Value == source);
    }
}
