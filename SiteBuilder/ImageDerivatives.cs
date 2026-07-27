using System.Diagnostics;

namespace SiteBuilder;

/// <summary>
/// Generates web-ready JPEG derivatives from source photos (HEIC/JPG/PNG/…) using
/// libvips (<c>vipsthumbnail</c>). Source files are only ever read.
///
/// vipsthumbnail auto-rotates using the source's orientation metadata — both the
/// HEIC container <c>irot</c> transform and classic JPEG EXIF Orientation (via
/// libheif) — so portrait photos come out upright. It also resizes, converts to
/// sRGB (so wide-gamut Display P3 iPhone photos keep correct colors after the ICC
/// profile is dropped), and strips all metadata (EXIF/GPS/XMP) in one pass.
/// </summary>
public static class ImageDerivatives
{
    /// <summary>Verify the `vips` CLI is available; throws with guidance if not.</summary>
    public static void EnsureAvailable()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("vips", "--version")
            { RedirectStandardOutput = true, RedirectStandardError = true });
            p!.WaitForExit(5000);
            if (p.ExitCode != 0) throw new InvalidOperationException($"vips exited {p.ExitCode}");
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                "The `vips` CLI (libvips) was not found. Install it with `brew install vips` on macOS, " +
                "or `apt install libvips-tools` (with HEIF support) on Linux. Underlying error: " + ex.Message);
        }
    }

    /// <summary>
    /// Copy a source photo to a local temp file (preserving its extension so vips
    /// picks the right loader). libheif does random seeks while decoding HEIC, which
    /// fail on cloud filesystems like OneDrive CloudStorage; reading from a real
    /// local file avoids that. Dispose to delete the temp copy.
    /// </summary>
    public static StagedFile StageLocal(string srcPath)
    {
        string ext = Path.GetExtension(srcPath);
        string tmp = Path.Combine(Path.GetTempPath(), "ragbrai-stage-" + Guid.NewGuid().ToString("N") + ext);
        File.Copy(srcPath, tmp, overwrite: true);
        return new StagedFile(tmp);
    }

    /// <summary>
    /// Produce an orientation-corrected, resized JPEG at <paramref name="destPath"/>
    /// (longest edge ≤ <paramref name="maxPx"/>). Idempotent: skips when the
    /// destination already exists. Returns true if a file was written this call.
    /// </summary>
    public static bool Generate(string srcPath, string destPath, int maxPx, int quality, bool stripExif)
    {
        if (File.Exists(destPath)) return false;

        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        string tmp = destPath + ".tmp.jpg";
        if (File.Exists(tmp)) File.Delete(tmp);

        // `vips thumbnail <in> <out> <width>` fits the image into a width×width box
        // (longest edge ≤ maxPx), auto-rotates by default (so portraits come out
        // upright), --export-profile srgb keeps colors correct after the ICC profile
        // is dropped, and the out-path save options set JPEG quality and (optionally)
        // strip all metadata (EXIF/GPS/XMP).
        string saveOpts = stripExif ? $"[Q={quality},strip]" : $"[Q={quality}]";
        var args = new[]
        {
            "thumbnail",
            srcPath,
            tmp + saveOpts,
            maxPx.ToString(),
            "--export-profile", "srgb",
        };

        var psi = new ProcessStartInfo("vips") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using (var proc = Process.Start(psi)!)
        {
            proc.StandardOutput.ReadToEnd();
            string err = proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            if (proc.ExitCode != 0 || !File.Exists(tmp))
            {
                if (File.Exists(tmp)) File.Delete(tmp);
                throw new InvalidOperationException($"vips thumbnail failed ({proc.ExitCode}): {err.Trim()}");
            }
        }

        File.Move(tmp, destPath, overwrite: true);
        return true;
    }
}

/// <summary>A local temp copy of a source photo; deletes itself on Dispose.</summary>
public sealed class StagedFile : IDisposable
{
    public string Path { get; }
    public StagedFile(string path) => Path = path;
    public void Dispose()
    {
        try { if (File.Exists(Path)) File.Delete(Path); } catch { /* best effort */ }
    }
}
