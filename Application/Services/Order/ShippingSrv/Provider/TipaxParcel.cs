using Entities.Entities.ShippingField;
using System;
using System.Globalization;

namespace Application.Services.Order.ShippingSrv.Provider;

// ShippingQuote.ExternalQuoteId is nvarchar(250). The numeric section is culture-independent
// and versioned; no addresses, names, phone numbers or credentials enter this snapshot.
internal sealed record TipaxParcel(
    long LocalOrigin, long LocalDestination, int Origin, int Destination, int Service,
    int Payment, int PackType, int Content, int? Packing, int Grams,
    decimal Length, decimal Width, decimal Height, long ValueRials, string ServiceTitle)
{
    internal static int PaymentCode(ShippingPaymentModeEnum mode) => mode switch
    {
        ShippingPaymentModeEnum.Prepaid => 10,
        ShippingPaymentModeEnum.ReceiverPays => 20,
        _ => 0
    };

    internal string Snapshot()
    {
        var prefix = FormattableString.Invariant(
            $"TPX4|{LocalOrigin}|{LocalDestination}|{Origin}|{Destination}|{Service}|{Payment}|{PackType}|{Content}|{Packing ?? 0}|{Grams}|{Length:G29}|{Width:G29}|{Height:G29}|{ValueRials}|");
        if (prefix.Length > 250)
            throw new TipaxException("مشخصات بسته برای استعلام تیپاکس معتبر نیست.");
        var title = ServiceTitle?.Trim() ?? "";
        return prefix + title[..Math.Min(title.Length, 250 - prefix.Length)];
    }

    internal static TipaxParcel Read(string snapshot)
    {
        if (string.IsNullOrEmpty(snapshot) || snapshot.Length > 250) return null;
        var parts = snapshot.Split('|', 16);
        if (parts.Length != 16 || parts[0] != "TPX4") return null;
        var ids = new long[10];
        for (int i = 0; i < ids.Length; i++)
        {
            if (!long.TryParse(parts[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out ids[i]) ||
                (ids[i] <= 0 && i != 8) || (i >= 2 && ids[i] > int.MaxValue)) return null;
        }
        var dimensions = new decimal[3];
        for (int i = 0; i < dimensions.Length; i++)
        {
            if (!decimal.TryParse(parts[i + 11], NumberStyles.Float, CultureInfo.InvariantCulture, out dimensions[i]) ||
                dimensions[i] <= 0) return null;
        }
        if (ids[5] is not (10 or 20) ||
            !long.TryParse(parts[14], NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value <= 0) return null;
        return new TipaxParcel(ids[0], ids[1], (int)ids[2], (int)ids[3], (int)ids[4], (int)ids[5],
            (int)ids[6], (int)ids[7], ids[8] > 0 ? (int)ids[8] : null, (int)ids[9],
            dimensions[0], dimensions[1], dimensions[2], value, parts[15]);
    }

    internal TipaxPackage Package() => new()
    {
        Origin = new TipaxAddress(Origin), Destination = new TipaxAddress(Destination),
        ServiceId = Service, PaymentType = Payment, PackType = PackType, PackageContentId = Content,
        PackingId = Packing, Weight = Grams / 1000m, PackageValue = ValueRials,
        Length = Length, Width = Width, Height = Height
    };
}

internal sealed record TipaxAddress(int CityId, string FullAddress = null, string Latitude = null,
    string Longitude = null, string PostalCode = null, TipaxBeneficiary Beneficiary = null);
internal sealed record TipaxBeneficiary(string FullName, string Mobile);

internal sealed record TipaxPackage
{
    public TipaxAddress Origin { get; init; }
    public TipaxAddress Destination { get; init; }
    public int ServiceId { get; init; }
    public int PaymentType { get; init; }
    public int PackType { get; init; }
    public int PackageContentId { get; init; }
    public int? PackingId { get; init; }
    public int PickupType => 10;
    public int DistributionType => 10;
    public decimal Weight { get; init; }
    public long PackageValue { get; init; }
    public decimal Length { get; init; }
    public decimal Width { get; init; }
    public decimal Height { get; init; }
    public string CustomParcelTitle { get; init; }
    public decimal? Cod { get; init; }
}
