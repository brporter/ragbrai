using System.Text.Json;
using System.Text.Json.Serialization;

namespace SiteBuilder;

// ---------------------------------------------------------------------------
// Input: data/site-config.json
// ---------------------------------------------------------------------------
public sealed class SiteConfig
{
    public Dictionary<string, string> Colors { get; set; } = new();
    public Dictionary<string, string> EditionNames { get; set; } = new();
    public double TownRadiusMiles { get; set; } = 0.9;
    public double ClusterRadiusMiles { get; set; } = 1.0;
    public int ThumbMaxPx { get; set; } = 480;
    public int LargeMaxPx { get; set; } = 1600;
    public int JpegQuality { get; set; } = 82;
    public bool StripExifFromDerivatives { get; set; } = true;
    public bool RestrictToIowaBounds { get; set; }
    public IowaBounds? IowaBounds { get; set; }
}

public sealed class IowaBounds
{
    public double MinLat { get; set; }
    public double MaxLat { get; set; }
    public double MinLng { get; set; }
    public double MaxLng { get; set; }
}

// ---------------------------------------------------------------------------
// Input: data/towns.json
// ---------------------------------------------------------------------------
public sealed class TownsFile
{
    public string? Source { get; set; }
    public string? Notes { get; set; }
    public Dictionary<string, YearTowns> Years { get; set; } = new();
}

public sealed class YearTowns
{
    public string Name { get; set; } = "";
    public List<TownEntry> Towns { get; set; } = new();
}

public sealed class TownEntry
{
    public string Name { get; set; } = "";
    public string Type { get; set; } = "passthrough"; // overnight | meeting | passthrough
    public int Day { get; set; }
    public double? Lat { get; set; }
    public double? Lng { get; set; }
}

// ---------------------------------------------------------------------------
// Output: web/public/data/ragbrai.json
// ---------------------------------------------------------------------------
public sealed class SiteData
{
    public string GeneratedAt { get; set; } = "";
    public double[][] Bounds { get; set; } = new double[2][]; // [[minLat,minLng],[maxLat,maxLng]]
    public List<YearData> Years { get; set; } = new();
}

public sealed class YearData
{
    public int Year { get; set; }
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#888888";
    public bool Ridden { get; set; } = true;
    public List<TownMarker> Towns { get; set; } = new();
    public List<ClusterMarker> Clusters { get; set; } = new();
    public YearStats Stats { get; set; } = new();
}

public sealed class TownMarker
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Type { get; set; } = "passthrough";
    public double Lat { get; set; }
    public double Lng { get; set; }
    public int Day { get; set; }
    public List<PhotoRef> Photos { get; set; } = new();
}

public sealed class ClusterMarker
{
    public string Id { get; set; } = "";
    public double Lat { get; set; }
    public double Lng { get; set; }
    public int Count { get; set; }
    public List<PhotoRef> Photos { get; set; } = new();
}

public sealed class PhotoRef
{
    public string Id { get; set; } = "";
    public string Thumb { get; set; } = "";
    public string Large { get; set; } = "";
    public string? Time { get; set; }
}

public sealed class YearStats
{
    public int Photos { get; set; }
    public int Placed { get; set; }
    public int InTowns { get; set; }
    public int InClusters { get; set; }
    public int NoGps { get; set; }
    public int NoDate { get; set; }
}

// Source-generated (de)serialization — AOT-ready and gives camelCase output.
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
[JsonSerializable(typeof(SiteConfig))]
[JsonSerializable(typeof(TownsFile))]
[JsonSerializable(typeof(SiteData))]
internal partial class SiteJsonContext : JsonSerializerContext { }
