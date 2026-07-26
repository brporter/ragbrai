namespace SiteBuilder;

/// <summary>Geographic distance helpers.</summary>
public static class Geo
{
    private const double EarthRadiusMiles = 3958.7613;

    /// <summary>Great-circle distance in miles between two lat/lng points.</summary>
    public static double Miles(double lat1, double lon1, double lat2, double lon2)
    {
        double dLat = Deg2Rad(lat2 - lat1);
        double dLon = Deg2Rad(lon2 - lon1);
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                 + Math.Cos(Deg2Rad(lat1)) * Math.Cos(Deg2Rad(lat2))
                 * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return EarthRadiusMiles * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static double Deg2Rad(double d) => d * Math.PI / 180.0;
}
