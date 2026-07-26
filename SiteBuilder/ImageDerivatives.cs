using System.Diagnostics;

namespace SiteBuilder;

/// <summary>
/// Generates web-ready JPEG derivatives from source photos (HEIC/JPG/PNG/…)
/// using macOS <c>sips</c>. Source files are only ever read. Optionally strips
/// EXIF (including GPS) from the generated JPEGs for privacy.
/// </summary>
public static class ImageDerivatives
{
    /// <summary>Verify `sips` is available; throws with guidance if not.</summary>
    public static void EnsureAvailable()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("sips", "--help")
            { RedirectStandardOutput = true, RedirectStandardError = true });
            p!.WaitForExit(5000);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                "`sips` was not found. This tool relies on macOS `sips` for HEIC→JPEG conversion. " +
                "Run on macOS, or adapt ImageDerivatives to use ImageMagick. Underlying error: " + ex.Message);
        }
    }

    /// <summary>
    /// Produce a resized JPEG at <paramref name="destPath"/> (longest edge
    /// ≤ <paramref name="maxPx"/>). Idempotent: skips when the destination already
    /// exists. Returns true if a file was written this call.
    /// </summary>
    public static bool Generate(string srcPath, string destPath, int maxPx, int quality, bool stripExif)
    {
        if (File.Exists(destPath)) return false;

        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        string tmp = destPath + ".tmp";
        if (File.Exists(tmp)) File.Delete(tmp);

        // -Z resamples so the longest edge == maxPx (preserving aspect); sips also
        // bakes in EXIF orientation, yielding upright pixels.
        var args = new[]
        {
            "-s", "format", "jpeg",
            "-Z", maxPx.ToString(),
            "-s", "formatOptions", quality.ToString(),
            srcPath,
            "--out", tmp,
        };

        var psi = new ProcessStartInfo("sips") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);

        using (var proc = Process.Start(psi)!)
        {
            proc.StandardOutput.ReadToEnd();
            string err = proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            if (proc.ExitCode != 0 || !File.Exists(tmp))
            {
                if (File.Exists(tmp)) File.Delete(tmp);
                throw new InvalidOperationException($"sips failed ({proc.ExitCode}): {err.Trim()}");
            }
        }

        if (stripExif)
        {
            try { JpegExif.StripMetadata(tmp); }
            catch { /* if stripping fails, keep the valid image rather than fail the build */ }
        }

        File.Move(tmp, destPath, overwrite: true);
        return true;
    }
}

/// <summary>Removes metadata segments (APP1 Exif/XMP, APP13 Photoshop/IPTC) from a JPEG in place, keeping JFIF and the ICC profile.</summary>
internal static class JpegExif
{
    public static void StripMetadata(string path)
    {
        byte[] b = File.ReadAllBytes(path);
        if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) return; // not a JPEG we recognize

        using var outp = new MemoryStream(b.Length);
        outp.WriteByte(0xFF); outp.WriteByte(0xD8); // SOI
        int i = 2;
        while (i + 1 < b.Length)
        {
            if (b[i] != 0xFF) { break; } // malformed — bail out, keep original
            byte marker = b[i + 1];

            // Start of Scan: copy the rest verbatim (entropy-coded data follows).
            if (marker == 0xDA)
            {
                outp.Write(b, i, b.Length - i);
                i = b.Length;
                break;
            }
            // Standalone markers (no length payload).
            if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7))
            {
                outp.WriteByte(0xFF); outp.WriteByte(marker);
                i += 2;
                continue;
            }
            if (i + 3 >= b.Length) break;
            int len = (b[i + 2] << 8) | b[i + 3]; // includes the 2 length bytes
            if (len < 2 || i + 2 + len > b.Length) break; // malformed — bail out

            if (marker != 0xE1 && marker != 0xED) // drop APP1 (Exif/XMP) & APP13 (Photoshop/IPTC); keep the rest (incl. ICC)
                outp.Write(b, i, 2 + len);

            i += 2 + len;
        }

        if (i >= b.Length) // only rewrite if we cleanly reached the scan/end
            File.WriteAllBytes(path, outp.ToArray());
    }
}
