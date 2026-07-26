namespace SiteBuilder;

/// <summary>A photo that has a location and generated derivatives.</summary>
public sealed record PhotoRecord(string Id, double Lat, double Lng, DateTime? Taken, string Thumb, string Large);

/// <summary>Assigns photos to town markers or consolidated cluster markers.</summary>
public static class Placement
{
    public static (List<TownMarker> towns, List<ClusterMarker> clusters, int inTowns, int inClusters) Assign(
        IEnumerable<PhotoRecord> photos, List<TownEntry> townEntries, double townRadiusMiles, double clusterRadiusMiles)
    {
        // Build a town marker for every town that has coordinates.
        var towns = new List<TownMarker>();
        foreach (var t in townEntries)
        {
            if (t.Lat is not { } lat || t.Lng is not { } lng) continue;
            towns.Add(new TownMarker
            {
                Id = $"t-{Slug(t.Name)}-{t.Day}",
                Name = t.Name,
                Type = NormalizeType(t.Type),
                Lat = lat,
                Lng = lng,
                Day = t.Day,
            });
        }

        // Deterministic order so runs are reproducible.
        var ordered = photos.OrderBy(p => p.Lat).ThenBy(p => p.Lng).ThenBy(p => p.Id, StringComparer.Ordinal).ToList();

        int inTowns = 0;
        var pool = new List<PhotoRecord>();
        foreach (var p in ordered)
        {
            TownMarker? best = null;
            double bestDist = double.MaxValue;
            foreach (var t in towns)
            {
                double d = Geo.Miles(p.Lat, p.Lng, t.Lat, t.Lng);
                if (d < bestDist) { bestDist = d; best = t; }
            }
            if (best is not null && bestDist <= townRadiusMiles)
            {
                best.Photos.Add(ToRef(p));
                inTowns++;
            }
            else
            {
                pool.Add(p);
            }
        }

        // Greedy leader clustering: a photo joins the first existing cluster whose
        // running centroid is within the radius, else it seeds a new cluster.
        var acc = new List<ClusterAcc>();
        foreach (var p in pool)
        {
            ClusterAcc? hit = null;
            foreach (var c in acc)
                if (Geo.Miles(p.Lat, p.Lng, c.Lat, c.Lng) <= clusterRadiusMiles) { hit = c; break; }
            if (hit is null) { hit = new ClusterAcc(); acc.Add(hit); }
            hit.Add(p);
        }

        var clusters = new List<ClusterMarker>();
        int ci = 0;
        foreach (var c in acc)
        {
            var refs = Dedup(c.Photos);
            clusters.Add(new ClusterMarker
            {
                Id = $"c-{ci++:D4}",
                Lat = Math.Round(c.Lat, 6),
                Lng = Math.Round(c.Lng, 6),
                Count = refs.Count,
                Photos = refs,
            });
        }

        // Finalize town photo lists (sort + dedup).
        foreach (var t in towns)
            t.Photos = Dedup(t.Photos.Select(FromRef));

        int inClusters = clusters.Sum(c => c.Count);
        return (towns, clusters, inTowns, inClusters);
    }

    private sealed class ClusterAcc
    {
        private double _sumLat, _sumLng;
        public int N { get; private set; }
        public readonly List<PhotoRecord> Photos = new();
        public double Lat => N == 0 ? 0 : _sumLat / N;
        public double Lng => N == 0 ? 0 : _sumLng / N;
        public void Add(PhotoRecord p) { _sumLat += p.Lat; _sumLng += p.Lng; N++; Photos.Add(p); }
    }

    private static List<PhotoRef> Dedup(IEnumerable<PhotoRecord> recs)
    {
        var seen = new HashSet<string>();
        var list = new List<PhotoRef>();
        foreach (var p in recs.OrderBy(p => p.Taken ?? DateTime.MaxValue).ThenBy(p => p.Id, StringComparer.Ordinal))
            if (seen.Add(p.Id)) list.Add(ToRef(p));
        return list;
    }

    // Round-trip helpers so town photo dedup can reuse the record ordering.
    private static PhotoRef ToRef(PhotoRecord p) => new()
    {
        Id = p.Id,
        Thumb = p.Thumb,
        Large = p.Large,
        Time = p.Taken?.ToString("yyyy-MM-ddTHH:mm:ss"),
    };
    private static PhotoRecord FromRef(PhotoRef r) =>
        new(r.Id, 0, 0, r.Time is null ? null : DateTime.Parse(r.Time), r.Thumb, r.Large);

    private static string NormalizeType(string t) => t.Trim().ToLowerInvariant() switch
    {
        "overnight" => "overnight",
        "meeting" => "meeting",
        _ => "passthrough",
    };

    private static string Slug(string name)
    {
        var chars = name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        return new string(chars).Trim('-');
    }
}
