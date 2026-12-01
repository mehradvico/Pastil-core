using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.HesabfaSrv
{
    public sealed class HesabfaProviderProfileReader
    {
        private readonly IDataBaseContext _db;
        private readonly HesabfaOptions _options;
        public HesabfaProviderProfileReader(IDataBaseContext db, HesabfaOptions options) { _db = db; _options = options; }
        private sealed class Business
        {
            public string Name { get; set; }
            public string Phone { get; set; }
            public string Email { get; set; }
            public string Address { get; set; }
            public string City { get; set; }
            public string State { get; set; }
            public string Country { get; set; }
        }

        public async Task<HesabfaProviderProfile> ReadAsync(long providerId, CancellationToken ct)
        {
            var owner = await _db.Providers.AsNoTracking().Where(x => x.Id == providerId && !x.Deleted)
                .Select(x => new { x.UserId, x.User.FirstName, x.User.LastName, x.User.Mobile, x.User.Email, x.User.NaturalCode })
                .SingleOrDefaultAsync(ct);
            if (owner == null) throw new HesabfaException("ارائه‌دهندهٔ انتخاب‌شده دیگر در فهرست فعال منبع وجود ندارد.");
            var approved = await _db.ProviderOnboardingApplications.AsNoTracking()
                .Where(x => x.Kind == "Provider" && x.Status == "Approved" && x.UserId == owner.UserId
                    && (x.ProviderId == providerId || x.ProviderId == null))
                .OrderByDescending(x => x.ReviewedAt ?? x.UpdatedAt).ThenByDescending(x => x.Id)
                .Select(x => new { x.FirstName, x.LastName, x.NationalCode, x.ApplicantType, x.CompanyName,
                    x.CompanyNationalId, x.BusinessName, x.BusinessAddress, x.BusinessPhone, x.City, x.CardNumber, x.Iban }).FirstOrDefaultAsync(ct);

            var businesses = new List<Business>();
            // Each field is taken only when the non-empty business values agree; do not pick
            // an arbitrary branch or use a customer's shipping address.
            businesses.AddRange(await _db.Stores.AsNoTracking().Where(x => x.ProviderId == providerId && !x.Deleted)
                .Select(x => new Business { Name = x.Name, Phone = x.Phone, Email = x.Email, Address = x.Address,
                    City = x.City.Name, State = x.City.State.Name, Country = x.City.State.Country.Name }).ToListAsync(ct));
            businesses.AddRange(await _db.Clinics.AsNoTracking().Where(x => x.ProviderId == providerId && !x.Deleted)
                .Select(x => new Business { Name = x.Name, Phone = x.Phone, Address = x.AddressValue,
                    City = x.City.Name, State = x.City.State.Name, Country = x.City.State.Country.Name }).ToListAsync(ct));
            businesses.AddRange(await _db.Groomers.AsNoTracking().Where(x => x.ProviderId == providerId && !x.Deleted)
                .Select(x => new Business { Name = x.Name, Phone = x.Phone, Address = x.AddressValue,
                    City = x.City.Name, State = x.City.State.Name, Country = x.City.State.Country.Name }).ToListAsync(ct));
            businesses.AddRange(await _db.Coaches.AsNoTracking().Where(x => x.ProviderId == providerId && !x.Deleted)
                .Select(x => new Business { Name = x.Name, Phone = x.Phone, Address = x.AddressValue,
                    City = x.City.Name, State = x.City.State.Name, Country = x.City.State.Country.Name }).ToListAsync(ct));
            businesses.AddRange(await _db.Pansions.AsNoTracking().Where(x => x.ProviderId == providerId && !x.Deleted)
                .Select(x => new Business { Name = x.Name, Address = x.AddressValue,
                    City = x.City.Name, State = x.City.State.Name, Country = x.City.State.Country.Name }).ToListAsync(ct));
            businesses.AddRange(await _db.Schools.AsNoTracking().Where(x => x.ProviderId == providerId && !x.Deleted)
                .Select(x => new Business { Name = x.Name, Address = x.AddressValue,
                    City = x.City.Name, State = x.City.State.Name, Country = x.City.State.Country.Name }).ToListAsync(ct));

            var legal = string.Equals(approved?.ApplicantType, "Legal", StringComparison.OrdinalIgnoreCase);
            var natural = string.Equals(approved?.ApplicantType, "Natural", StringComparison.OrdinalIgnoreCase);
            var result = new HesabfaProviderProfile
            {
                FirstName = First(owner.FirstName, approved?.FirstName), LastName = First(owner.LastName, approved?.LastName),
                Mobile = HesabfaProviderProfileRules.Digits(owner.Mobile), Email = First(owner.Email, Agree(businesses.Select(x => x.Email))),
                NationalCode = legal ? HesabfaProviderProfileRules.National(approved.CompanyNationalId, 11)
                    : First(HesabfaProviderProfileRules.National(owner.NaturalCode, 10), natural ? HesabfaProviderProfileRules.National(approved.NationalCode, 10) : null),
                ContactType = legal ? 2 : natural ? 1 : 0,
                // Hesabfa infers a legal person whenever Company is populated. A venue's
                // trade name is not evidence of a registered company.
                Company = legal ? First(approved.CompanyName) : null,
                Phone = First(approved?.BusinessPhone, Agree(businesses.Select(x => x.Phone))),
                Address = First(approved?.BusinessAddress, Agree(businesses.Select(x => x.Address)))
            };
            if (!string.IsNullOrWhiteSpace(approved?.City))
            {
                result.City = approved.City.Trim();
                if (string.IsNullOrWhiteSpace(approved.BusinessAddress)
                    && businesses.Any(x => !string.IsNullOrWhiteSpace(x.Address) && !string.IsNullOrWhiteSpace(x.City)
                        && !string.Equals(x.City.Trim(), result.City, StringComparison.Ordinal))) result.Address = null;
                var locations = await _db.Cities.AsNoTracking().Where(x => x.Name == result.City)
                    .Select(x => new { State = x.State.Name, Country = x.State.Country.Name }).Take(2).ToListAsync(ct);
                if (locations.Count == 1) { result.State = locations[0].State; result.Country = locations[0].Country; }
            }
            else
            {
                var locations = businesses.Where(x => !string.IsNullOrWhiteSpace(x.City))
                    .Select(x => new { x.City, x.State, x.Country }).Distinct().ToList();
                if (locations.Count == 1)
                {
                    result.City = locations[0].City; result.State = locations[0].State; result.Country = locations[0].Country;
                }
            }
            var businessNames = businesses.Select(x => x.Name).Append(approved?.BusinessName)
                .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
            result.Title = businessNames.Count == 1 ? businessNames[0] : null;
            var accounts = new List<HesabfaSettlementAccount>();
            if (_options.IncludeProviderSettlementDetails)
            {
                accounts = await _db.UserBankCards.AsNoTracking().Where(x => x.UserId == owner.UserId && x.Approved && !x.Deleted)
                    .OrderBy(x => x.Id).Select(x => new HesabfaSettlementAccount
                    { CardNumber = x.CardNumber, Iban = x.ShebaNumber, BankName = x.BankCard.BankName, Holder = x.CardHolderName }).ToListAsync(ct);
                if (approved != null) accounts.Add(new HesabfaSettlementAccount { CardNumber = approved.CardNumber, Iban = approved.Iban });
            }
            result.ManagedNote = HesabfaProviderMetadata.Block(businessNames, accounts);
            result.PreserveExistingManagedNote = !_options.IncludeProviderSettlementDetails;
            return result;
        }

        private static string First(params string[] values) => values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x))?.Trim();
        private static string Agree(IEnumerable<string> values)
        {
            var distinct = values.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).Distinct(StringComparer.Ordinal).Take(2).ToList();
            return distinct.Count == 1 ? distinct[0] : null;
        }
    }
}
