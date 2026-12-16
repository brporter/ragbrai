using System.Text;
using System.Text.Json;
using RagbraiCore;
using SiteBuilder;

namespace Tests;

public partial class PhotoTests
{
    // Construct a tiny TIFF with nested EXIF and GPS directories. All offsets
    // are relative to the TIFF header. No personal metadata or images needed.
    private string Photo(string name, int dateTag = 0x9003, int latitude = 42)
    {
        string file = AddFile(name);
        using var writer = new BinaryWriter(File.Create(file));
        void Entry(ushort tag, ushort type, int count, int value)
        {
            writer.Write(tag);
            writer.Write(type);
            writer.Write(count);
            writer.Write(value);
        }
        void Coordinate(int degrees)
        {
            foreach (int value in new[] { degrees, 0, 0 })
            {
                writer.Write(value);
                writer.Write(1);
            }
        }
        writer.Write("II"u8);
        writer.Write((ushort)42);
        writer.Write(8);
        writer.Write((ushort)3);
        Entry(0x0132, 2, 20, 122); // Modified
        Entry(0x8769, 4, 1, 50);   // EXIF
        Entry(0x8825, 4, 1, 68);   // GPS
        writer.Write(0);
        writer.Write((ushort)1);
        Entry((ushort)dateTag, 2, 20, 122);
        writer.Write(0);
        writer.Write((ushort)4);
        Entry(1, 2, 2, 'N');
        Entry(2, 5, 3, 142);
        Entry(3, 2, 2, 'W');
        Entry(4, 5, 3, 166);
        writer.Write(0);
        writer.Write("2024:07:01 12:34:56\0"u8);
        Coordinate(latitude);
        Coordinate(93);
        return file;
    }

    [Theory]
    [InlineData(0x9003, PhotoMetadata.DateSource.ExifOriginal)]
    [InlineData(0x9004, PhotoMetadata.DateSource.ExifDigitized)]
    [InlineData(0x9286, PhotoMetadata.DateSource.ExifModify)]
    public void EmbeddedDatesBeatFileTimeAndPreserveGps(int tag, PhotoMetadata.DateSource source)
    {
        var meta = PhotoMetadata.Resolve(Photo("ride.jpg", tag), true);
        Assert.Equal(source, meta.From);
        Assert.Equal(new DateTime(2024, 7, 1, 12, 34, 56), meta.Taken);
        Assert.Equal(42, meta.Latitude);
        Assert.Equal(-93, meta.Longitude);
    }

    [Fact]
    public void QuickTimeCreationDateUsesMovieEpoch()
    {
        var file = AddFile("clip.mov");
        using (var stream = File.Create(file))
        {
            stream.Write("\0\0\0\u0014ftypqt  \0\0\0\0qt  "u8);
            stream.Write("\0\0\0\x74moov\0\0\0\x6cmvhd"u8);
            stream.Write(new byte[4]);
            stream.Write(new byte[] { 0, 1, 0x51, 0x80 }); // 86400 seconds
            stream.Write(new byte[92]);
        }
        var meta = PhotoMetadata.Resolve(file, false);
        Assert.Equal(PhotoMetadata.DateSource.QuickTime, meta.From);
        Assert.Equal(new DateOnly(1904, 1, 2), meta.Date);
    }

    private void StubVips(string script)
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Requires a Unix shell");
        string path = Path.Combine(root, "vips");
        File.WriteAllText(path, "#!/bin/sh\n" + script + "\n");
        File.SetUnixFileMode(path, UnixFileMode.UserExecute | UnixFileMode.UserRead | UnixFileMode.UserWrite);
        Environment.SetEnvironmentVariable("PATH", root + Path.PathSeparator + originalPath);
    }

    private const string CopyImage = """
        if [ "$1" = "--version" ]; then exit 0; fi
        [ "$1" = thumbnail ] || exit 2
        [ "$5" = --export-profile ] && [ "$6" = srgb ] || exit 3
        cp "$2" "${3%%\[*}"
        """;

    [Fact]
    public void ConversionIsAtomicIdempotentAndCleansStage()
    {
        StubVips("exit 1");
        Assert.Contains("vips", Assert.Throws<InvalidOperationException>(ImageDerivatives.EnsureAvailable).Message);
        var input = AddFile("with spaces.jpg");
        string output = Path.Combine(Output, "a.jpg");
        using var staged = ImageDerivatives.StageLocal(input);
        Assert.True(PhotoFiles.SameContent(input, staged.Path));
        StubVips(CopyImage + "\nexit 1");
        Assert.Throws<InvalidOperationException>(() => ImageDerivatives.Generate(input, output, 512, 85, false));
        Assert.False(File.Exists(output));
        Assert.False(File.Exists(output + ".tmp.jpg"));
        File.WriteAllText(output + ".tmp.jpg", "stale");
        StubVips(CopyImage);
        Assert.True(ImageDerivatives.Generate(staged.Path, output, 512, 85, true));
        Assert.False(ImageDerivatives.Generate(staged.Path, output, 512, 85, true));
        Assert.Equal("abc", File.ReadAllText(output));
        staged.Dispose();
        Assert.False(File.Exists(staged.Path));
        Assert.True(File.Exists(input));
    }

    private string[] SiteArgs()
    {
        File.WriteAllText(Path.Combine(root, "site-config.json"), """
            {"colors":{"2024":"#123456","2025":"#aabbcc","other":"#666666"},
             "editionNames":{"2024":"Ride"},"restrictToIowaBounds":true,
             "iowaBounds":{"minLat":40,"maxLat":43.5,"minLng":-97,"maxLng":-90},
             "townRadiusMiles":1,"clusterRadiusMiles":1,"thumbMaxPx":480,
             "largeMaxPx":1600,"jpegQuality":85,"stripExifFromDerivatives":true}
            """);
        File.WriteAllText(Path.Combine(root, "towns.json"), """
            {"source":"tests","notes":"synthetic","years":{"2024":{"name":"West",
            "towns":[{"name":"Town","lat":42,"lng":-93,"type":"meeting","day":1}]}}}
            """);
        return [Input, "--out", Output, "--windows", Config, "--data", root, "--jobs", "1"];
    }

    private JsonElement ReadSite() =>
        JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(Path.Combine(Output, "data", "ragbrai.json")));

    [Fact]
    public void BuildReportsBadInputAndSupportsNoImages()
    {
        var args = SiteArgs();
        Assert.Equal(0, Build([.. args, "--no-images"]));
        File.WriteAllText(Path.Combine(root, "towns.json"), "{}");
        AddFile("one.jpg");
        AddFile("two.jpg");
        Assert.Equal(0, Build([.. args, "--no-images", "--limit", "1"]));
        var data = ReadSite();
        Assert.Equal(40.2, data.GetProperty("bounds")[0][0].GetDouble());
        Assert.Equal(1, data.GetProperty("years")[0].GetProperty("stats").GetProperty("noGps").GetInt32());
        Assert.False(Directory.Exists(Path.Combine(Output, "photos")));
        File.WriteAllText(Config, "{}");
        Assert.Equal(2, Build(args));
    }

    [Fact]
    public void BuildEnforcesBoundsAndUsesFolderFallback()
    {
        var args = SiteArgs();
        Photo("one.jpg");
        Photo("two.jpg", latitude: 43);
        Photo("outside.jpg", latitude: 52);
        var folderFile = AddFile("RAGBRAI-2025/no-gps.jpg");
        var other = AddFile("unmatched.jpg");
        foreach (var path in new[] { folderFile, other })
            File.SetLastWriteTime(path, new DateTime(2022, 1, 1));
        StubVips("test \"$1\" = --version");
        Assert.Equal(1, Build(args));
        StubVips(CopyImage);
        Assert.Equal(0, Build(args));
        Assert.Equal(0, Build(args));
        var data = ReadSite();
        var years = data.GetProperty("years");
        Assert.Equal(2, years.GetArrayLength());
        Assert.Equal(2, years[0].GetProperty("stats").GetProperty("placed").GetInt32());
        Assert.Equal(1, years[1].GetProperty("stats").GetProperty("noGps").GetInt32());
        Assert.Equal(1, years[0].GetProperty("towns")[0].GetProperty("photos").GetArrayLength());
        Assert.Equal(1, years[0].GetProperty("clusters").GetArrayLength());
        Assert.Equal(4, Directory.GetFiles(Path.Combine(Output, "photos", "2024")).Length);
    }
}
