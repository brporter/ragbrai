using System.Security.Cryptography;

namespace RagbraiCore;

/// <summary>
/// Shared filesystem helpers for recursively finding photos, comparing content,
/// and hashing — used by both the sorter and the site builder.
/// </summary>
public static class PhotoFiles
{
    /// <summary>
    /// Recursively enumerate photo files under <paramref name="source"/> whose
    /// extension is in <paramref name="extensions"/>, skipping anything under
    /// <paramref name="excludeUnder"/> (e.g. the output tree). Inaccessible
    /// directories are ignored. Emits a lightweight scan progress line to a TTY.
    /// </summary>
    public static List<string> EnumeratePhotos(string source, HashSet<string> extensions, string? excludeUnder) =>
        EnumeratePhotos(source, extensions, excludeUnder, Console.IsOutputRedirected ? null : Console.Out);

    internal static List<string> EnumeratePhotos(
        string source, HashSet<string> extensions, string? excludeUnder, TextWriter? progress)
    {
        var opts = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.System,
            ReturnSpecialDirectories = false,
        };

        var list = new List<string>();
        long seen = 0;
        foreach (var path in Directory.EnumerateFiles(source, "*", opts))
        {
            seen++;
            if (excludeUnder is not null && IsSubPath(excludeUnder, path)) continue;
            if (extensions.Contains(Path.GetExtension(path)))
                list.Add(path);

            if ((seen & 0x3FF) == 0 && progress is not null)
                progress.Write($"\rScanning for photos… {seen:N0} files, {list.Count:N0} match");
        }
        return list;
    }

    /// <summary>Byte-for-byte content comparison of two files.</summary>
    public static bool SameContent(string a, string b)
    {
        var fa = new FileInfo(a);
        var fb = new FileInfo(b);
        if (fa.Length != fb.Length) return false;

        const int bufSize = 1 << 16;
        using var sa = File.OpenRead(a);
        using var sb = File.OpenRead(b);
        Span<byte> ba = stackalloc byte[bufSize];
        Span<byte> bb = stackalloc byte[bufSize];
        while (true)
        {
            int ra = ReadFull(sa, ba);
            int rb = ReadFull(sb, bb);
            if (ra != rb) return false;
            if (ra == 0) return true;
            if (!ba[..ra].SequenceEqual(bb[..rb])) return false;
        }
    }

    private static int ReadFull(Stream s, Span<byte> buf)
    {
        int total = 0;
        while (total < buf.Length)
        {
            int n = s.Read(buf[total..]);
            if (n == 0) break;
            total += n;
        }
        return total;
    }

    /// <summary>First 8 lowercase hex chars of the file's SHA-256 — a stable short id.</summary>
    public static string ShortHash(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(stream, hash);
        return Convert.ToHexStringLower(hash[..4]);
    }

    /// <summary>True when <paramref name="child"/> is equal to or under <paramref name="parent"/>.</summary>
    public static bool IsSubPath(string parent, string child)
    {
        string p = AppendSep(Path.GetFullPath(parent));
        string c = Path.GetFullPath(child);
        var cmp = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        return AppendSep(c).StartsWith(p, cmp);
    }

    private static string AppendSep(string p) =>
        p.EndsWith(Path.DirectorySeparatorChar) ? p : p + Path.DirectorySeparatorChar;
}
