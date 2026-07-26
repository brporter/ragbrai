using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RagbraiCore;

/// <summary>Top-level configuration loaded from ragbrai-config.json.</summary>
public sealed class AppConfig
{
    public List<Edition> Editions { get; set; } = new();
    public List<string> Extensions { get; set; } = new();
    public bool FallbackToFileDate { get; set; } = true;
    public string FolderNameFormat { get; set; } = "RAGBRAI_{year}";
}

/// <summary>A single RAGBRAI edition and its (inclusive) date window.</summary>
public sealed class Edition
{
    public int Year { get; set; }
    public string Name { get; set; } = "";
    public string Start { get; set; } = "";
    public string End { get; set; } = "";
}

/// <summary>An edition with its date strings parsed into DateOnly values.</summary>
public sealed record ResolvedEdition(int Year, string Name, DateOnly Start, DateOnly End, string FolderName)
{
    public bool Contains(DateOnly d) => d >= Start && d <= End;
}

// Source-generated (de)serialization so the tool works under NativeAOT, where
// reflection-based System.Text.Json is unavailable.
[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(AppConfig))]
internal partial class ConfigJsonContext : JsonSerializerContext { }

public static class ConfigLoader
{
    /// <summary>The default config written next to the executable when none exists.</summary>
    public static string DefaultConfigPath =>
        Path.Combine(AppContext.BaseDirectory, "ragbrai-config.json");

    public static AppConfig Load(string path)
    {
        using var stream = File.OpenRead(path);
        var cfg = JsonSerializer.Deserialize(stream, ConfigJsonContext.Default.AppConfig)
                  ?? throw new InvalidDataException("Configuration file is empty or invalid.");

        if (cfg.Editions.Count == 0)
            throw new InvalidDataException("Configuration contains no RAGBRAI editions.");
        if (cfg.Extensions.Count == 0)
            throw new InvalidDataException("Configuration contains no file extensions.");

        return cfg;
    }

    /// <summary>Parse and validate editions into resolved date windows, sorted by start date.</summary>
    public static List<ResolvedEdition> Resolve(AppConfig cfg)
    {
        var list = new List<ResolvedEdition>(cfg.Editions.Count);
        foreach (var e in cfg.Editions)
        {
            if (!DateOnly.TryParseExact(e.Start, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start))
                throw new InvalidDataException($"Edition {e.Year}: invalid start date '{e.Start}' (expected yyyy-MM-dd).");
            if (!DateOnly.TryParseExact(e.End, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
                throw new InvalidDataException($"Edition {e.Year}: invalid end date '{e.End}' (expected yyyy-MM-dd).");
            if (end < start)
                throw new InvalidDataException($"Edition {e.Year}: end date precedes start date.");

            var folder = cfg.FolderNameFormat
                .Replace("{year}", e.Year.ToString(CultureInfo.InvariantCulture))
                .Replace("{name}", e.Name);

            list.Add(new ResolvedEdition(e.Year, e.Name, start, end, folder));
        }

        list.Sort((a, b) => a.Start.CompareTo(b.Start));

        // Warn (do not fail) on overlapping windows since the first match wins.
        for (int i = 1; i < list.Count; i++)
            if (list[i].Start <= list[i - 1].End)
                Console.Error.WriteLine(
                    $"warning: {list[i - 1].Name} and {list[i].Name} have overlapping date windows.");

        return list;
    }

    /// <summary>Normalize configured extensions into a fast lookup set.</summary>
    public static HashSet<string> BuildExtensionSet(AppConfig cfg)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ext in cfg.Extensions)
        {
            var e = ext.Trim();
            if (e.Length == 0) continue;
            if (!e.StartsWith('.')) e = "." + e;
            set.Add(e);
        }
        return set;
    }
}
