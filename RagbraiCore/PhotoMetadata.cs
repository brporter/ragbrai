using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.QuickTime;
using Directory = MetadataExtractor.Directory;

namespace RagbraiCore;

/// <summary>
/// Reads a photo's capture date and (when present) GPS coordinates from its
/// embedded metadata. The file is only ever opened for reading.
/// </summary>
public static class PhotoMetadata
{
    public enum DateSource { None, ExifOriginal, ExifDigitized, ExifModify, QuickTime, FileSystem }

    public readonly record struct Result(
        DateTime? Taken,
        DateOnly Date,
        DateSource From,
        double? Latitude,
        double? Longitude)
    {
        /// <summary>True when a usable capture date was found.</summary>
        public bool Found => From != DateSource.None;

        /// <summary>True when GPS coordinates were embedded in the photo.</summary>
        public bool HasLocation => Latitude is not null && Longitude is not null;
    }

    /// <summary>
    /// Determine when a photo was taken and where. For the date, prefers EXIF
    /// "DateTimeOriginal", then other embedded dates, then the QuickTime
    /// container date (HEIC/MOV), then the filesystem last-write time when
    /// <paramref name="fallbackToFileDate"/> is set. GPS is read from the EXIF
    /// <c>GpsDirectory</c> if available (independent of which date source won).
    /// </summary>
    public static Result Resolve(string path, bool fallbackToFileDate)
    {
        DateTime? taken = null;
        DateSource from = DateSource.None;
        double? lat = null, lng = null;

        try
        {
            IReadOnlyList<Directory> dirs = ImageMetadataReader.ReadMetadata(path);

            // ---- capture date (first match wins) ----
            foreach (var sub in dirs.OfType<ExifSubIfdDirectory>())
                if (from == DateSource.None && sub.TryGetDateTime(ExifDirectoryBase.TagDateTimeOriginal, out var dto))
                { taken = dto; from = DateSource.ExifOriginal; }
            foreach (var sub in dirs.OfType<ExifSubIfdDirectory>())
                if (from == DateSource.None && sub.TryGetDateTime(ExifDirectoryBase.TagDateTimeDigitized, out var dtd))
                { taken = dtd; from = DateSource.ExifDigitized; }
            foreach (var ifd0 in dirs.OfType<ExifIfd0Directory>())
                if (from == DateSource.None && ifd0.TryGetDateTime(ExifDirectoryBase.TagDateTime, out var dtm))
                { taken = dtm; from = DateSource.ExifModify; }
            foreach (var qt in dirs.OfType<QuickTimeMovieHeaderDirectory>())
                if (from == DateSource.None && qt.TryGetDateTime(QuickTimeMovieHeaderDirectory.TagCreated, out var qtc))
                { taken = qtc; from = DateSource.QuickTime; }

            // ---- GPS location (independent of date source) ----
            foreach (var gps in dirs.OfType<GpsDirectory>())
            {
                var geo = gps.GetGeoLocation();
                if (geo is not null && !geo.IsZero)
                {
                    lat = geo.Latitude;
                    lng = geo.Longitude;
                    break;
                }
            }
        }
        catch
        {
            // Corrupt/unsupported metadata: fall through to the filesystem date.
        }

        if (from == DateSource.None && fallbackToFileDate)
        {
            try { taken = File.GetLastWriteTime(path); from = DateSource.FileSystem; }
            catch { /* ignore */ }
        }

        var date = taken is { } t ? DateOnly.FromDateTime(t) : default;
        return new Result(taken, date, from, lat, lng);
    }
}
