using System.Collections.Concurrent;
using System.Globalization;
using RagbraiCore;

// ---------------------------------------------------------------------------
// ragbrai-sort — copy photos into per-RAGBRAI-year folders based on EXIF date.
//
// Guarantees:
//   * Source photos are only ever READ, never modified and never moved.
//   * Copies are idempotent: re-running skips files already present with
//     identical content, and never clobbers a different file of the same name.
// ---------------------------------------------------------------------------

return Runner.Run(args);

internal static class Runner
{
    public static int Run(string[] args)
    {
        var opts = CliOptions.Parse(args);
        if (opts is null) return 2;         // parse error already reported
        if (opts.ShowHelp) { CliOptions.PrintUsage(); return 0; }

        // ---- Load configuration -------------------------------------------
        string configPath = opts.ConfigPath ?? ConfigLoader.DefaultConfigPath;
        if (!File.Exists(configPath))
        {
            Console.Error.WriteLine($"error: configuration file not found: {configPath}");
            Console.Error.WriteLine("Provide one with --config <path>, or place ragbrai-config.json next to the executable.");
            return 2;
        }

        AppConfig cfg;
        List<ResolvedEdition> editions;
        HashSet<string> extensions;
        try
        {
            cfg = ConfigLoader.Load(configPath);
            editions = ConfigLoader.Resolve(cfg);
            extensions = ConfigLoader.BuildExtensionSet(cfg);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"error: failed to load configuration: {ex.Message}");
            return 2;
        }

        // ---- Validate paths -----------------------------------------------
        if (!System.IO.Directory.Exists(opts.Source))
        {
            Console.Error.WriteLine($"error: source directory not found: {opts.Source}");
            return 2;
        }
        string source = Path.GetFullPath(opts.Source);
        string output = Path.GetFullPath(opts.Output);

        if (PhotoFiles.IsSubPath(source, output))
        {
            Console.Error.WriteLine("error: output directory must not live inside the source directory (it would rescan its own copies).");
            return 2;
        }

        // Scale worker count to the machine's CPU cores unless overridden.
        int cores = Environment.ProcessorCount;
        int dop = opts.Jobs > 0 ? Math.Min(opts.Jobs, 1024) : cores;

        Console.WriteLine($"ragbrai-sort");
        Console.WriteLine($"  config : {configPath}");
        Console.WriteLine($"  source : {source}");
        Console.WriteLine($"  output : {output}{(opts.DryRun ? "   [DRY RUN — no files will be written]" : "")}");
        Console.WriteLine($"  years  : {string.Join(", ", editions.Select(e => e.Year))}");
        Console.WriteLine($"  jobs   : {dop} parallel worker(s) ({cores} CPU core(s) detected)");
        Console.WriteLine();

        // ---- Phase 1: enumerate --------------------------------------------
        Console.Write("Scanning for photos");
        var files = PhotoFiles.EnumeratePhotos(source, extensions, output);
        Console.WriteLine($"\rFound {files.Count:N0} candidate photo file(s).{new string(' ', 20)}");
        Console.WriteLine();

        if (files.Count == 0) return 0;

        // ---- Phase 2: classify & copy (parallel across CPU cores) ----------
        var stats = new Stats();
        long done = 0;
        var gate = new object();   // serializes console/progress-bar access
        var parallelOpts = new ParallelOptions { MaxDegreeOfParallelism = dop };

        using (var bar = new ProgressBar(files.Count))
        {
            Parallel.ForEach(files, parallelOpts, file =>
            {
                Interlocked.Increment(ref stats.Processed);
                try
                {
                    ProcessFile(file, editions, cfg.FallbackToFileDate, output, opts.DryRun, stats);
                }
                catch (Exception ex)
                {
                    Interlocked.Increment(ref stats.Errors);
                    lock (gate) bar.WriteLineAbove($"error: {Path.GetFileName(file)}: {ex.Message}");
                }

                long d = Interlocked.Increment(ref done);
                lock (gate)
                    bar.Report(d, Interlocked.Read(ref stats.Copied), Interlocked.Read(ref stats.Skipped), Path.GetFileName(file));
            });
        }

        // ---- Summary -------------------------------------------------------
        Console.WriteLine();
        Console.WriteLine("Done.");
        Console.WriteLine($"  scanned         : {stats.Processed:N0}");
        Console.WriteLine($"  copied          : {stats.Copied:N0}{(opts.DryRun ? " (would copy)" : "")}");
        Console.WriteLine($"  already present : {stats.Skipped:N0}");
        Console.WriteLine($"  outside RAGBRAI : {stats.OutOfRange:N0}");
        Console.WriteLine($"  no date found   : {stats.NoDate:N0}");
        if (stats.Errors > 0) Console.WriteLine($"  errors          : {stats.Errors:N0}");
        if (stats.PerYear.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("  by edition:");
            foreach (var kv in stats.PerYear.OrderBy(k => k.Key))
                Console.WriteLine($"    {kv.Key} : {kv.Value:N0}");
        }

        return stats.Errors > 0 ? 1 : 0;
    }

    // -----------------------------------------------------------------------
    private static void ProcessFile(
        string file, List<ResolvedEdition> editions, bool fallbackToFileDate,
        string output, bool dryRun, Stats stats)
    {
        var date = PhotoMetadata.Resolve(file, fallbackToFileDate);
        if (!date.Found) { Interlocked.Increment(ref stats.NoDate); return; }

        ResolvedEdition? match = null;
        foreach (var e in editions)
            if (e.Contains(date.Date)) { match = e; break; }

        if (match is null) { Interlocked.Increment(ref stats.OutOfRange); return; }

        string destDir = Path.Combine(output, match.FolderName);
        var outcome = CopyIdempotent(file, destDir, dryRun, File.Exists, File.SetCreationTimeUtc);

        switch (outcome)
        {
            case CopyOutcome.Copied:
                Interlocked.Increment(ref stats.Copied);
                stats.PerYear.AddOrUpdate(match.Year, 1, static (_, v) => v + 1);
                break;
            case CopyOutcome.AlreadyPresent:
                Interlocked.Increment(ref stats.Skipped);
                break;
        }
    }

    internal enum CopyOutcome { Copied, AlreadyPresent }

    /// <summary>
    /// Copy <paramref name="source"/> into <paramref name="destDir"/> without
    /// ever overwriting differing content. Idempotent across runs:
    ///   * destination missing            -> copy
    ///   * destination exists, same bytes  -> skip (already done)
    ///   * destination exists, diff bytes  -> copy under a content-hashed name
    /// </summary>
    internal static CopyOutcome CopyIdempotent(string source, string destDir, bool dryRun,
        Func<string, bool> exists, Action<string, DateTime> setCreationTimeUtc)
    {
        string name = Path.GetFileNameWithoutExtension(source);
        string ext = Path.GetExtension(source);
        string primary = Path.Combine(destDir, name + ext);
        string? tagged = null;   // content-hashed name, computed lazily on a clash

        // Retry loop tolerates concurrency: under parallel workers another
        // worker may create a file between our existence check and our copy.
        for (int attempt = 0; attempt < 8; attempt++)
        {
            string candidate = tagged ?? primary;

            if (exists(candidate))
            {
                if (PhotoFiles.SameContent(source, candidate))
                    return CopyOutcome.AlreadyPresent;      // identical copy already here
                if (tagged is null)
                {
                    // Same name, different bytes: disambiguate by content hash.
                    tagged = Path.Combine(destDir, $"{name}_{PhotoFiles.ShortHash(source)}{ext}");
                    continue;
                }
                // Even the hashed name holds different bytes (a SHA-256 prefix
                // collision — effectively impossible): never clobber it.
                return CopyOutcome.AlreadyPresent;
            }

            if (dryRun) return CopyOutcome.Copied;

            System.IO.Directory.CreateDirectory(destDir);   // idempotent, thread-safe
            try
            {
                File.Copy(source, candidate, overwrite: false);
            }
            catch (IOException) when (File.Exists(candidate))
            {
                // Lost a race: the destination appeared after our check.
                // Loop again to compare content against it.
                continue;
            }

            // Preserve original timestamps on the COPY (the source is untouched).
            try
            {
                File.SetLastWriteTimeUtc(candidate, File.GetLastWriteTimeUtc(source));
                setCreationTimeUtc(candidate, File.GetCreationTimeUtc(source));
            }
            catch { /* timestamp preservation is best-effort */ }

            return CopyOutcome.Copied;
        }

        // Persistent contention: treat as present rather than risk a duplicate.
        return CopyOutcome.AlreadyPresent;
    }
}

/// <summary>Run counters shared across worker threads (update via Interlocked).</summary>
internal sealed class Stats
{
    public long Processed, Copied, Skipped, OutOfRange, NoDate, Errors;
    public readonly ConcurrentDictionary<int, long> PerYear = new();
}

/// <summary>Parsed command-line options.</summary>
internal sealed class CliOptions
{
    public string Source = "";
    public string Output = "";
    public string? ConfigPath;
    public bool DryRun;
    public bool ShowHelp;
    public int Jobs;   // 0 = auto (scale to CPU core count)

    public static CliOptions? Parse(string[] args)
    {
        var o = new CliOptions();
        var positional = new List<string>();

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            switch (a)
            {
                case "-h" or "--help":
                    o.ShowHelp = true;
                    return o;
                case "--dry-run" or "-n":
                    o.DryRun = true;
                    break;
                case "--config" or "-c":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine("error: --config requires a path"); return null; }
                    o.ConfigPath = args[++i];
                    break;
                case "--jobs" or "-j":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine("error: --jobs requires a number"); return null; }
                    if (!int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out o.Jobs) || o.Jobs < 1)
                    { Console.Error.WriteLine("error: --jobs must be a positive integer"); return null; }
                    break;
                default:
                    if (a.StartsWith('-')) { Console.Error.WriteLine($"error: unknown option '{a}'"); return null; }
                    positional.Add(a);
                    break;
            }
        }

        if (o.ShowHelp) return o;
        if (positional.Count != 2)
        {
            Console.Error.WriteLine("error: expected <source-directory> and <output-directory>.");
            PrintUsage();
            return null;
        }
        o.Source = positional[0];
        o.Output = positional[1];
        return o;
    }

    public static void PrintUsage()
    {
        Console.WriteLine(
"""
ragbrai-sort — copy photos into folders organized by RAGBRAI year (by EXIF date).

USAGE:
  ragbrai-sort [options] <source-directory> <output-directory>

Recursively scans <source-directory> for photos, reads each photo's capture
date from its EXIF/QuickTime metadata, and COPIES (never moves, never modifies)
photos taken during a RAGBRAI into <output-directory>/RAGBRAI_<year>/.
Running it again is safe and idempotent.

OPTIONS:
  -c, --config <path>   Path to the RAGBRAI config JSON
                        (default: ragbrai-config.json next to the executable).
  -j, --jobs <n>        Number of parallel workers
                        (default: one per detected CPU core).
  -n, --dry-run         Report what would be copied without writing anything.
  -h, --help            Show this help.

EXAMPLES:
  ragbrai-sort ~/Pictures ~/RAGBRAI-sorted
  ragbrai-sort --dry-run /Volumes/Backup/Photos ./sorted
  ragbrai-sort -c ./my-dates.json ~/Pictures ~/out
""");
    }
}
