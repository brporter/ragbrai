using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using RagbraiCore;
using SiteBuilder;

return Builder.Run(args);

internal static partial class Builder
{
    public static int Run(string[] args)
    {
        var opts = SiteOptions.Parse(args);
        if (opts is null) return 2;
        if (opts.ShowHelp) { SiteOptions.PrintUsage(); return 0; }

        // ---- Resolve inputs -----------------------------------------------
        string photosDir = Path.GetFullPath(opts.PhotosDir);
        string outDir = Path.GetFullPath(opts.OutDir);
        string dataDir = Path.GetFullPath(opts.DataDir);
        string windowsPath = Path.GetFullPath(opts.WindowsPath);
        string siteConfigPath = Path.Combine(dataDir, "site-config.json");
        string townsPath = Path.Combine(dataDir, "towns.json");

        foreach (var (label, p) in new[] { ("photos dir", photosDir), ("windows config", windowsPath),
                                           ("site-config", siteConfigPath), ("towns", townsPath) })
        {
            bool ok = label == "photos dir" ? Directory.Exists(p) : File.Exists(p);
            if (!ok) { Console.Error.WriteLine($"error: {label} not found: {p}"); return 2; }
        }

        List<ResolvedEdition> editions;
        SiteConfig site;
        TownsFile towns;
        try
        {
            editions = ConfigLoader.Resolve(ConfigLoader.Load(windowsPath));
            site = JsonSerializer.Deserialize(File.ReadAllText(siteConfigPath), SiteJsonContext.Default.SiteConfig)!;
            towns = JsonSerializer.Deserialize(File.ReadAllText(townsPath), SiteJsonContext.Default.TownsFile)!;
        }
        catch (Exception ex) { Console.Error.WriteLine($"error: failed to load configuration: {ex.Message}"); return 2; }

        var targetYears = site.Colors.Keys
            .Select(k => int.TryParse(k, out var y) ? y : -1).Where(y => y > 0)
            .OrderBy(y => y).ToList();

        if (!opts.NoImages) ImageDerivatives.EnsureAvailable();

        int cores = Environment.ProcessorCount;
        int dop = opts.Jobs > 0 ? Math.Min(opts.Jobs, 1024) : cores;

        Console.WriteLine("sitebuilder");
        Console.WriteLine($"  photos : {photosDir}");
        Console.WriteLine($"  output : {outDir}");
        Console.WriteLine($"  data   : {dataDir}");
        Console.WriteLine($"  years  : {string.Join(", ", targetYears)}");
        Console.WriteLine($"  jobs   : {dop}{(opts.NoImages ? "   [--no-images: JSON only]" : "")}{(opts.Limit > 0 ? $"   [--limit {opts.Limit}]" : "")}");
        Console.WriteLine();

        // ---- Phase 1: enumerate -------------------------------------------
        var extensions = ConfigLoader.BuildExtensionSet(ConfigLoader.Load(windowsPath));
        Console.Write("Scanning for photos");
        var files = PhotoFiles.EnumeratePhotos(photosDir, extensions, outDir);
        if (opts.Limit > 0 && files.Count > opts.Limit) files = files.Take(opts.Limit).ToList();
        Console.WriteLine($"\rFound {files.Count:N0} candidate photo file(s).{new string(' ', 20)}\n");
        if (files.Count == 0) return 0;

        // ---- Phase 2: read metadata + generate derivatives (parallel) -----
        var bags = new ConcurrentDictionary<int, ConcurrentBag<PhotoRecord>>();
        var yc = new ConcurrentDictionary<int, YearCounters>();
        long outOfRange = 0, errors = 0, excluded = 0, generated = 0, done = 0;
        var gate = new object();

        using (var bar = new ProgressBar(files.Count))
        {
            Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = dop }, file =>
            {
                try
                {
                    var meta = PhotoMetadata.Resolve(file, fallbackToFileDate: true);

                    int year = ResolveYear(meta, file, editions, targetYears);
                    if (year < 0) { Interlocked.Increment(ref outOfRange); return; }

                    var counters = yc.GetOrAdd(year, _ => new YearCounters());
                    Interlocked.Increment(ref counters.Photos);

                    if (!meta.HasLocation) { Interlocked.Increment(ref counters.NoGps); return; }
                    double lat = meta.Latitude!.Value, lng = meta.Longitude!.Value;

                    if (site.RestrictToIowaBounds && site.IowaBounds is { } bb &&
                        (lat < bb.MinLat || lat > bb.MaxLat || lng < bb.MinLng || lng > bb.MaxLng))
                    { Interlocked.Increment(ref excluded); Interlocked.Decrement(ref counters.Photos); return; }

                    string id = PhotoFiles.ShortHash(file);
                    string thumbRel = $"photos/{year}/{id}_thumb.jpg";
                    string largeRel = $"photos/{year}/{id}_large.jpg";

                    if (!opts.NoImages)
                    {
                        string largeAbs = Path.Combine(outDir, largeRel);
                        string thumbAbs = Path.Combine(outDir, thumbRel);
                        // Only stage/convert when a derivative is actually missing (idempotent).
                        if (!File.Exists(largeAbs) || !File.Exists(thumbAbs))
                        {
                            // Stage the source locally once: libheif's random seeks fail when
                            // reading HEIC directly off the OneDrive filesystem.
                            using var staged = ImageDerivatives.StageLocal(file);
                            bool w1 = ImageDerivatives.Generate(staged.Path, largeAbs, site.LargeMaxPx, site.JpegQuality, site.StripExifFromDerivatives);
                            bool w2 = ImageDerivatives.Generate(staged.Path, thumbAbs, site.ThumbMaxPx, site.JpegQuality, site.StripExifFromDerivatives);
                            if (w1 || w2) Interlocked.Increment(ref generated);
                        }
                    }

                    if (meta.Taken is null) Interlocked.Increment(ref counters.NoTime);
                    bags.GetOrAdd(year, _ => new ConcurrentBag<PhotoRecord>())
                        .Add(new PhotoRecord(id, Math.Round(lat, 6), Math.Round(lng, 6), meta.Taken, thumbRel, largeRel));
                }
                catch (Exception ex)
                {
                    Interlocked.Increment(ref errors);
                    lock (gate) bar.WriteLineAbove($"error: {Path.GetFileName(file)}: {ex.Message}");
                }
                finally
                {
                    long d = Interlocked.Increment(ref done);
                    lock (gate) bar.Report(d, Interlocked.Read(ref generated), Interlocked.Read(ref outOfRange), Path.GetFileName(file));
                }
            });
        }
        Console.WriteLine();

        // ---- Phase 3: build per-year data ---------------------------------
        var data = new SiteData { GeneratedAt = opts.NowIso };
        double minLat = double.MaxValue, minLng = double.MaxValue, maxLat = double.MinValue, maxLng = double.MinValue;
        void Extend(double la, double ln) { minLat = Math.Min(minLat, la); maxLat = Math.Max(maxLat, la); minLng = Math.Min(minLng, ln); maxLng = Math.Max(maxLng, ln); }

        foreach (var year in targetYears)
        {
            var records = bags.TryGetValue(year, out var bag) ? bag.ToList() : new List<PhotoRecord>();
            var yearTowns = towns.Years.TryGetValue(year.ToString(), out var yt) ? yt : null;
            var townEntries = yearTowns?.Towns ?? new List<TownEntry>();

            var (townMarkers, clusters, inTowns, inClusters) =
                Placement.Assign(records, townEntries, site.TownRadiusMiles, site.ClusterRadiusMiles);

            var counters = yc.TryGetValue(year, out var c) ? c : new YearCounters();
            string name = site.EditionNames.TryGetValue(year.ToString(), out var n) ? n
                        : (yearTowns?.Name ?? editions.FirstOrDefault(e => e.Year == year)?.Name ?? year.ToString());

            var yd = new YearData
            {
                Year = year,
                Name = name,
                Color = site.Colors.TryGetValue(year.ToString(), out var col) ? col : "#888888",
                Towns = townMarkers,
                Clusters = clusters,
                Stats = new YearStats
                {
                    Photos = counters.Photos,
                    Placed = inTowns + inClusters,
                    InTowns = inTowns,
                    InClusters = inClusters,
                    NoGps = counters.NoGps,
                    NoDate = counters.NoTime,
                },
            };
            data.Years.Add(yd);

            foreach (var t in townMarkers) Extend(t.Lat, t.Lng);
            foreach (var cl in clusters) Extend(cl.Lat, cl.Lng);
        }

        if (minLat > maxLat) { minLat = 40.2; maxLat = 43.6; minLng = -96.7; maxLng = -90.1; } // fallback: all of Iowa
        data.Bounds = new[] { new[] { Math.Round(minLat, 6), Math.Round(minLng, 6) }, new[] { Math.Round(maxLat, 6), Math.Round(maxLng, 6) } };

        // ---- Write ragbrai.json -------------------------------------------
        string jsonPath = Path.Combine(outDir, "data", "ragbrai.json");
        Directory.CreateDirectory(Path.GetDirectoryName(jsonPath)!);
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(data, SiteJsonContext.Default.SiteData));

        // ---- Summary ------------------------------------------------------
        Console.WriteLine("Done.");
        Console.WriteLine($"  scanned          : {files.Count:N0}");
        Console.WriteLine($"  derivatives made : {generated:N0}{(opts.NoImages ? " (skipped)" : "")}");
        Console.WriteLine($"  out of range     : {outOfRange:N0}");
        if (excluded > 0) Console.WriteLine($"  excluded (bounds): {excluded:N0}");
        if (errors > 0)   Console.WriteLine($"  errors           : {errors:N0}");
        Console.WriteLine($"  json             : {jsonPath}");
        Console.WriteLine();
        Console.WriteLine("  by edition:");
        Console.WriteLine("    year  photos  placed  towns  clusters  noGps");
        foreach (var yd in data.Years)
            Console.WriteLine($"    {yd.Year}  {yd.Stats.Photos,6}  {yd.Stats.Placed,6}  {yd.Stats.InTowns,5}  {yd.Stats.InClusters,8}  {yd.Stats.NoGps,5}");

        return errors > 0 ? 1 : 0;
    }

    /// <summary>Determine the target year for a photo from its date, falling back to the folder name.</summary>
    private static int ResolveYear(PhotoMetadata.Result meta, string path, List<ResolvedEdition> editions, List<int> targetYears)
    {
        if (meta.Found)
            foreach (var e in editions)
                if (e.Contains(meta.Date) && targetYears.Contains(e.Year)) return e.Year;

        var m = FolderYear().Match(path);
        if (m.Success && int.TryParse(m.Groups[1].Value, out var y) && targetYears.Contains(y)) return y;
        return -1;
    }

    [GeneratedRegex(@"RAGBRAI[_-]?(\d{4})", RegexOptions.IgnoreCase)]
    private static partial Regex FolderYear();
}

internal sealed class YearCounters { public int Photos, NoGps, NoTime; }

internal sealed class SiteOptions
{
    public string PhotosDir = "";
    public string OutDir = "web/public";
    public string DataDir = "data";
    public string WindowsPath = "RagbraiSorter/ragbrai-config.json";
    public int Jobs, Limit;
    public bool NoImages, ShowHelp;
    public string NowIso = "";

    public static SiteOptions? Parse(string[] args)
    {
        var o = new SiteOptions { NowIso = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss") };
        var positional = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            switch (a)
            {
                case "-h" or "--help": o.ShowHelp = true; return o;
                case "--no-images": o.NoImages = true; break;
                case "--out": if (!Next(args, ref i, out o.OutDir)) return null; break;
                case "--data": if (!Next(args, ref i, out o.DataDir)) return null; break;
                case "--windows": if (!Next(args, ref i, out o.WindowsPath)) return null; break;
                case "-j" or "--jobs":
                    if (!Next(args, ref i, out var js) || !int.TryParse(js, out o.Jobs) || o.Jobs < 1)
                    { Console.Error.WriteLine("error: --jobs needs a positive integer"); return null; } break;
                case "--limit":
                    if (!Next(args, ref i, out var ls) || !int.TryParse(ls, out o.Limit) || o.Limit < 1)
                    { Console.Error.WriteLine("error: --limit needs a positive integer"); return null; } break;
                default:
                    if (a.StartsWith('-')) { Console.Error.WriteLine($"error: unknown option '{a}'"); return null; }
                    positional.Add(a); break;
            }
        }
        if (positional.Count != 1)
        {
            Console.Error.WriteLine("error: expected exactly one <photos-directory>.");
            PrintUsage();
            return null;
        }
        o.PhotosDir = positional[0];
        return o;
    }

    private static bool Next(string[] args, ref int i, out string val)
    {
        if (i + 1 >= args.Length) { Console.Error.WriteLine($"error: {args[i]} requires a value"); val = ""; return false; }
        val = args[++i]; return true;
    }

    public static void PrintUsage() => Console.WriteLine(
"""
sitebuilder — pre-compute the RAGBRAI photo-map data (JSON + web image derivatives).

USAGE:
  sitebuilder [options] <photos-directory>

Recursively reads photos (only ever READ), extracts GPS + capture date, converts
HEIC/etc. to web JPEGs via `sips`, assigns each photo to a town or a consolidated
cluster, and writes web/public/data/ragbrai.json.

OPTIONS:
  --out <dir>       Output root for data/ + photos/ (default: web/public).
  --data <dir>      Folder with site-config.json + towns.json (default: data).
  --windows <file>  RAGBRAI date-window config (default: RagbraiSorter/ragbrai-config.json).
  -j, --jobs <n>    Parallel workers (default: one per CPU core).
  --limit <n>       Process only the first n photos (for testing).
  --no-images       Skip derivative generation; rebuild JSON only.
  -h, --help        Show this help.

Run from the repository root so the default paths resolve.
""");
}
