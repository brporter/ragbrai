using System.Reflection;
using System.Text.Json;
using RagbraiCore;
using SiteBuilder;

// The CLI writes to the console and invokes vips from PATH.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Tests;

public partial class PhotoTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("photo-tests-").FullName;
    private readonly string? originalPath = Environment.GetEnvironmentVariable("PATH");
    private string Input => Path.Combine(root, "photos");
    private string Output => Path.Combine(root, "output");
    private string Config => Path.Combine(root, "windows.json");

    public PhotoTests()
    {
        Directory.CreateDirectory(Input);
        File.WriteAllText(Config, """
            {
              "editions": [
                {"name":"Late","year":2025,"start":"2025-07-01","end":"2025-07-31"},
                {"name":"Ride","year":2024,"start":"2024-07-01","end":"2024-07-31"}
              ],
              "extensions":["JPG", ".png", " ", " jpg "],
              "folderNameFormat":"{name}-{year}"
            }
            """);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("PATH", originalPath);
        Directory.Delete(root, recursive: true);
    }

    private string AddFile(string name, string text = "abc")
    {
        string path = Path.Combine(Input, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        File.SetLastWriteTime(path, new DateTime(2024, 7, 1, 12, 0, 0));
        return path;
    }

    [Fact]
    public void EditionsAreInclusiveSortedAndPermitOverlap()
    {
        var cfg = ConfigLoader.Load(Config);
        cfg.Editions.Add(new Edition { Year = 2023, Name = "Other", Start = "2024-07-31", End = "2024-08-01" });
        var editions = ConfigLoader.Resolve(cfg);
        Assert.Equal([2024, 2023, 2025], editions.Select(e => e.Year));
        Assert.Equal("Ride-2024", editions[0].FolderName);
        Assert.True(editions[0].Contains(new DateOnly(2024, 7, 31)));
        Assert.False(editions[0].Contains(new DateOnly(2024, 8, 1)));
        Assert.True(ConfigLoader.BuildExtensionSet(cfg).SetEquals([".jpg", ".PNG"]));
    }

    [Theory]
    [InlineData("invalid", "2024-07-01")]
    [InlineData("2024-07-01", "2024-02-30")]
    [InlineData("2024-07-02", "2024-07-01")]
    public void RejectMalformedOrReversedWindows(string start, string end)
    {
        var cfg = new AppConfig { Editions = [new Edition { Start = start, End = end }] };
        Assert.Throws<InvalidDataException>(() => ConfigLoader.Resolve(cfg));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"editions\":[{}]}")]
    public void RejectIncompleteConfig(string json)
    {
        File.WriteAllText(Config, json);
        Assert.Throws<InvalidDataException>(() => ConfigLoader.Load(Config));
    }

    [Fact]
    public void FilterSubtreesAndCompareWholeFiles()
    {
        var photo = AddFile("ride/one.JPG");
        var excluded = AddFile("ride-copy/another.jpg");
        AddFile("ride/notes.txt");
        var matches = PhotoFiles.EnumeratePhotos(Input, ConfigLoader.BuildExtensionSet(ConfigLoader.Load(Config)),
            Path.GetDirectoryName(excluded));
        Assert.Equal(photo, Assert.Single(matches));
        Assert.Equal("ba7816bf", PhotoFiles.ShortHash(photo));
        Assert.True(PhotoFiles.SameContent(photo, excluded));
        string prefix = new('x', 65536);
        var other = AddFile("other.jpg", prefix + "a");
        Assert.False(PhotoFiles.SameContent(other, photo));
        Assert.False(PhotoFiles.SameContent(other, AddFile("different.jpg", prefix + "b")));
    }

    [Fact]
    public void UnsupportedPhotoCanUseFileTime()
    {
        var file = AddFile("no-date.jpg");
        Assert.False(PhotoMetadata.Resolve(file, false).Found);
        var meta = PhotoMetadata.Resolve(file, true);
        Assert.Equal(PhotoMetadata.DateSource.FileSystem, meta.From);
        Assert.Equal(new DateOnly(2024, 7, 1), meta.Date);
        Assert.False(meta.HasLocation);
        Assert.False(PhotoMetadata.Resolve("\0", true).Found);
    }

    [Fact]
    public void PlacementUsesNearestTownAndCentroidClusters()
    {
        var date = new DateTime(2024, 7, 1, 13, 14, 15);
        var a = new PhotoRecord("a", 42, -93, null, "a.jpg", "large-a.jpg");
        var b = a with { Id = "b", Taken = date };
        var c = a with { Id = "c", Lat = 43 };
        var d = a with { Id = "d", Lat = 43.01 };
        var result = Placement.Assign([c, b, d, a, a, a with { Lat = 45 }],
            [
                new TownEntry { Name = "unknown" },
                new TownEntry { Name = "near", Lat = 42.001, Lng = -93, Type = "meeting" },
                new TownEntry { Name = "River Town", Lat = 42, Lng = -93, Type = " Overnight ", Day = 1 },
                new TownEntry { Name = "far", Lat = 41, Lng = -90 },
            ], 1, 1);
        Assert.Equal(["meeting", "overnight", "passthrough"], result.towns.Select(t => t.Type));
        var town = result.towns[1];
        Assert.Equal("t-river-town-1", town.Id);
        Assert.Equal(["b", "a"], town.Photos.Select(p => p.Id));
        Assert.Equal("2024-07-01T13:14:15", town.Photos[0].Time);
        Assert.Equal(2, result.clusters.Count);
        Assert.Equal(3, result.inClusters);
        Assert.Equal(43.005, result.clusters[0].Lat);
        Assert.Equal(2, result.clusters[0].Count);
        Assert.InRange(Geo.Miles(42, -93, 43, -93), 69, 70);
    }

    private static int Sort(params string[] args) =>
        (int)Assembly.Load("ragbrai-sort").EntryPoint!.Invoke(null, [args])!;

    private static int Build(params string[] args) =>
        (int)typeof(Placement).Assembly.EntryPoint!.Invoke(null, [args])!;

    [Fact]
    public void CommandLineValidation()
    {
        Assert.Equal(0, Sort("-h"));
        Assert.Equal(0, Build("--help"));
        foreach (var arg in new[] { "-j", "--bad", "-c", "--config", "one" })
            Assert.Equal(2, Sort(arg));
        foreach (var arg in new[] { "--out", "--data", "--windows", "--limit", "-j", "--bad" })
            Assert.Equal(2, Build(arg));
        Assert.Equal(2, Sort("-j", "0"));
        Assert.Equal(2, Sort("-c", Output, Input, Output));
        Assert.Equal(2, Sort("--config", Config, Output, Input));
        Assert.Equal(2, Sort("--config", Config, Input, Path.Combine(Input, "out")));
        Assert.Equal(2, Build("--no-images"));
        Assert.Equal(2, Build(Output));
        Assert.Equal(0, Sort(Input, Output));
        File.WriteAllText(Config, "null");
        Assert.Equal(2, Sort("-c", Config, Input, Output));
    }

    [Fact]
    public void SortPreservesSourceAndDisambiguatesDuplicateNames()
    {
        var first = AddFile("one/rose.jpg");
        var second = AddFile("two/rose.jpg", "xyz");
        File.SetLastWriteTime(AddFile("outside.jpg"), new DateTime(2020, 1, 1));
        string[] args = ["-c", Config, "-j", "1", Input, Output];
        Assert.Equal(0, Sort(["-n", .. args]));
        Assert.False(Directory.Exists(Output));
        Assert.Equal(0, Sort(args));
        Assert.Equal(0, Sort(args));
        string folder = Path.Combine(Output, "Ride-2024");
        var copies = Directory.GetFiles(folder);
        Assert.Equal(["abc", "xyz"], copies.Select(File.ReadAllText).Order());
        var disambiguated = Assert.Single(copies, c => Path.GetFileName(c) != "rose.jpg");
        Assert.Contains(PhotoFiles.ShortHash(disambiguated), disambiguated);
        File.WriteAllText(disambiguated, "other");
        Assert.Equal(0, Sort(args));
        Assert.Equal("other", File.ReadAllText(disambiguated));
        Assert.Equal("abc", File.ReadAllText(first));
        Assert.Equal("xyz", File.ReadAllText(second));
        Assert.Equal(1, Sort("-c", Config, Input, Config));
        File.WriteAllText(Config, File.ReadAllText(Config).Replace("\"extensions\"", "\"fallbackToFileDate\":false,\"extensions\""));
        Assert.Equal(0, Sort("-c", Config, Input, Config));
    }
}
