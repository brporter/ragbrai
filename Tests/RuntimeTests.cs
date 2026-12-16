using RagbraiCore;

namespace Tests;

public partial class PhotoTests
{
    [Fact]
    public void ZeroGpsIsNotALocation()
    {
        var path = Photo("unknown.jpg", latitude: 0);
        using (var file = File.OpenWrite(path))
        {
            file.Position = 166;
            file.Write(new byte[4]);
        }
        var meta = PhotoMetadata.Resolve(path, false);
        Assert.True(meta.Found);
        Assert.False(meta.HasLocation);
    }

    [Fact]
    public void LargeScansWriteProgressOnlyToTheRequestedStream()
    {
        for (int i = 0; i < 1024; i++) AddFile($"{i}.txt");
        using var progress = new StringWriter();
        var files = PhotoFiles.EnumeratePhotos(Input, [".jpg"], null, progress);
        Assert.Empty(files);
        Assert.Contains("0 match", progress.ToString());
    }

    [Fact]
    public void InteractiveProgressHandlesNarrowOrUnavailableTerminals()
    {
        var original = Console.Out;
        using var output = new StringWriter();
        var cursors = new List<bool>();
        int width = 120;
        try
        {
            Console.SetOut(output);
            using var bar = new ProgressBar(10, true, () => width, cursors.Add);
            bar.Report(1, 1, 0, new string('x', 180));
            Assert.Contains("ETA", output.ToString());
            Assert.Contains("…", output.ToString());
            bar.WriteLineAbove("retrying");
            width = 42;
            bar.Report(2, 1, 1, "brief");
            bar.Report(10, 9, 1, "last");
            Assert.Contains("100%", output.ToString());
            Assert.True(bar.Elapsed >= TimeSpan.Zero);
        }
        finally { Console.SetOut(original); }
        Assert.Equal([false, true], cursors);

        using var unavailable = new ProgressBar(0, true, () => throw new IOException(), _ => throw new IOException());
        unavailable.Report(0, 0, 0, "");
        Assert.Equal("1:02:03", ProgressBar.FormatTime(new TimeSpan(1, 2, 3)));
        Assert.Equal("02:03", ProgressBar.FormatTime(new TimeSpan(0, 2, 3)));
    }

    [Fact]
    public void CopyRetriesIfAnotherWorkerCreatesDestination()
    {
        string source = AddFile("race.jpg");
        Directory.CreateDirectory(Output);
        string target = Path.Combine(Output, "race.jpg");
        File.Copy(source, target);
        // Other workers win each race between our check and the exclusive copy.
        bool Race(string _) => false;
        Assert.Equal(Runner.CopyOutcome.AlreadyPresent,
            Runner.CopyIdempotent(source, Output, false, Race, File.SetCreationTimeUtc));
        Assert.Equal("abc", File.ReadAllText(target));
        File.Delete(target);
        Assert.Equal(Runner.CopyOutcome.Copied,
            Runner.CopyIdempotent(source, Output, false, File.Exists, (_, _) => throw new IOException()));
        Assert.Equal("abc", File.ReadAllText(target));
    }
}
