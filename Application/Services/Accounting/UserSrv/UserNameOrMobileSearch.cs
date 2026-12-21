using Application.Common.Helpers;
using Application.Common.Security;
using Entities.Entities.Security;
using System.Linq;

namespace Application.Services.Accounting.UserSrv
{
    internal static class UserNameOrMobileSearch
    {
        public static IQueryable<long> MatchingIds(IQueryable<User> users, string query)
        {
            var term = SearchNormalizeHelper.Normalize(query);
            if (term.Length == 0)
                return users.Where(user => false).Select(user => user.Id);

            var compact = term.Replace(" ", "");
            if (compact.All(char.IsDigit))
            {
                var mobile = SuperAdminIdentity.NormalizeMobile(compact);
                return users.Where(user => user.Mobile != null &&
                        (user.Mobile.Contains(compact) || (mobile.Length > 0 && user.Mobile.Contains(mobile))))
                    .Select(user => user.Id);
            }

            return users.Where(user => ((user.FirstName ?? "") + " " + (user.LastName ?? ""))
                    .Replace("ي", "ی").Replace("ك", "ک").Replace("\u200c", " ").ToLower().Contains(term))
                .Select(user => user.Id);
        }
    }
}
