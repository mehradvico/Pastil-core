using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Application.Services.FinanceSrvs.HesabfaSrv
{
    public sealed class HesabfaProviderProfile
    {
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string Mobile { get; set; }
        public string Email { get; set; }
        public string NationalCode { get; set; }
        public string Company { get; set; }
        public string Phone { get; set; }
        public string Address { get; set; }
        public string City { get; set; }
        public string State { get; set; }
        public string Country { get; set; }
        public string Title { get; set; }
        public string ManagedNote { get; set; }
        public bool PreserveExistingManagedNote { get; set; }
        public int ContactType { get; set; }

        public Dictionary<string, string> Fields()
        {
            var fields = new Dictionary<string, string>
            {
                ["FirstName"] = FirstName, ["LastName"] = LastName, ["Mobile"] = Mobile,
                ["Email"] = Email, ["NationalCode"] = NationalCode, ["Company"] = Company,
                ["Phone"] = Phone, ["Address"] = Address, ["City"] = City,
                ["State"] = State, ["Country"] = Country, ["Title"] = Title
            };
            // The live API enforces Address <= 250 UTF-16 units. Keep the full value
            // in an empty Note rather than silently losing the rest of the address.
            if (Address?.Length > 250)
            {
                var end = char.IsHighSurrogate(Address[248]) ? 248 : 249;
                fields["Address"] = Address.Substring(0, end).TrimEnd() + "…";
                fields["Note"] = "آدرس کامل پاستیل: " + Address;
            }
            return fields.Where(x => !string.IsNullOrWhiteSpace(x.Value)).ToDictionary(x => x.Key, x => x.Value.Trim());
        }
    }

    public sealed class HesabfaContactEnrichment
    {
        public Dictionary<string, object> Contact { get; } = new();
        public List<string> ChangedFields { get; } = new();
    }

    public static class HesabfaProviderProfileRules
    {
        // Copy all documented writable fields before updating by Code. Computed balances
        // (Liability/Credits) and unrelated account data are never submitted.
        private static readonly string[] Writable =
        {
            "Code", "Name", "Company", "FirstName", "LastName", "ContactType", "NationalCode", "EconomicCode",
            "RegistrationNumber", "Title", "Address", "Country", "City", "State", "PostalCode", "Phone", "Fax",
            "Mobile", "Email", "Website", "BirthDate", "WeddingDate", "MembershipDate", "Note", "IsShareHolder",
            "IsCustomer", "IsVendor", "IsEmployee", "SharePercent", "ContactCredit", "Tag", "TaxType", "Active", "NodeFamily", "BranchCode"
        };

        public static string Value(JsonElement element, string key) => element.TryGetProperty(key, out var value)
            && value.ValueKind != JsonValueKind.Null ? value.ToString().Trim() : "";

        public static HesabfaContactEnrichment FillMissing(JsonElement existing, HesabfaProviderProfile source)
        {
            var result = new HesabfaContactEnrichment();
            foreach (var key in Writable)
                if (existing.TryGetProperty(key, out var value))
                {
                    if (key.EndsWith("Date", StringComparison.Ordinal) && string.IsNullOrWhiteSpace(Value(existing, key))) continue;
                    result.Contact[Camel(key)] = value.Clone();
                }
            if (string.IsNullOrWhiteSpace(Value(existing, "Email")) && !string.IsNullOrWhiteSpace(Value(existing, "ContactEmail")))
                result.Contact["email"] = Value(existing, "ContactEmail");
            var currentCity = Value(existing, "City");
            var compatibleLocation = string.IsNullOrWhiteSpace(currentCity) || string.Equals(currentCity, source.City?.Trim(), StringComparison.Ordinal);
            foreach (var field in source.Fields())
            {
                if (!compatibleLocation && (field.Key == "Address" || field.Key == "Note" || field.Key == "State" || field.Key == "Country")) continue;
                // Do not let Company silently convert an existing natural person into a legal person.
                if (field.Key == "Company" && (source.ContactType != 2 || Value(existing, "ContactType") == "1")) continue;
                if (field.Key == "NationalCode" && source.ContactType != 0
                    && int.TryParse(Value(existing, "ContactType"), out var type) && type != 0 && type != source.ContactType) continue;
                var current = Value(existing, field.Key);
                if (field.Key == "Email" && current.Length == 0) current = Value(existing, "ContactEmail");
                if (current.Length != 0) continue;
                result.Contact[Camel(field.Key)] = field.Value;
                result.ChangedFields.Add(field.Key);
            }
            if (source.ContactType != 0 && (Value(existing, "ContactType") == "0" || Value(existing, "ContactType") == ""))
            {
                result.Contact["contactType"] = source.ContactType;
                result.ChangedFields.Add("ContactType");
            }
            var note = result.Contact.TryGetValue("note", out var currentNote) ? currentNote?.ToString() : "";
            var mergedNote = source.PreserveExistingManagedNote && (note ?? "").Contains(HesabfaProviderMetadata.Start, StringComparison.Ordinal)
                ? note : HesabfaProviderMetadata.Merge(note, source.ManagedNote);
            if (mergedNote != (note ?? ""))
            {
                result.Contact["note"] = mergedNote;
                if (!result.ChangedFields.Contains("Note")) result.ChangedFields.Add("Note");
            }
            return result;
        }

        public static void Verify(JsonElement saved, JsonElement original, HesabfaContactEnrichment update)
        {
            if (Value(saved, "Code") != Value(original, "Code") || Value(saved, "Tag") != Value(original, "Tag"))
                throw new HesabfaException("شناسهٔ شخص تکمیل‌شده با رکورد اصلی سازگار نیست.");
            foreach (var field in update.ChangedFields)
                if (Value(saved, field) != update.Contact[Camel(field)].ToString().Trim())
                    throw new HesabfaException("فیلد تکمیل‌شده در حسابفا تأیید نشد: " + field);
            foreach (var field in Writable.Except(update.ChangedFields))
                if (!string.IsNullOrWhiteSpace(Value(original, field)) && Value(saved, field) != Value(original, field))
                    throw new HesabfaException("یکی از اطلاعات قبلی شخص هنگام تکمیل تغییر کرده؛ بررسی لازم است: " + field);
        }

        public static string Digits(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            return new string(value.Trim().Select(c => c >= '۰' && c <= '۹' ? (char)('0' + c - '۰')
                : c >= '٠' && c <= '٩' ? (char)('0' + c - '٠') : c).ToArray());
        }

        public static string National(string value, int length)
        {
            var digits = Digits(value);
            return digits.Length == length && digits.All(c => c >= '0' && c <= '9') && digits.Distinct().Count() > 1 ? digits : "";
        }

        public static string Camel(string field) => char.ToLowerInvariant(field[0]) + field.Substring(1);
    }
}
