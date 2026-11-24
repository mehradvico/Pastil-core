using System;
namespace Application.Common.Helpers
{
    public static class PetAgeRules
    {
        public static int AgeMonths(DateTime birthday, DateTime now)
        {
            if (birthday == default || birthday > now) return 0;
            var months = (now.Year - birthday.Year) * 12 + now.Month - birthday.Month;
            if (now.Day < birthday.Day) months--;
            return Math.Max(0, months);
        }
    }
}
