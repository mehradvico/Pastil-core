using System;

namespace Application.Services.Order.ShippingSrv
{
    public static class ShippingGeoRules
    {
        private const double EarthRadiusKm = 6371.0088;

        public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
        {
            static double Rad(double deg) => deg * Math.PI / 180.0;
            var dLat = Rad(lat2 - lat1);
            var dLon = Rad(lon2 - lon1);
            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                    Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return 2 * EarthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(a)));
        }

        public static bool IsWithinRange(double distanceKm, double maxKm) => maxKm <= 0 || distanceKm <= maxKm;
    }
}
