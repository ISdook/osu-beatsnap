using System;
using System.IO;
using System.Linq;
using OsuBeatsnap.Core.Export;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class Mp3ManifestStoreTests : IDisposable
{
    private readonly string _songs = TestMaps.TempDir();

    public void Dispose()
    {
        try { Directory.Delete(_songs, true); } catch (IOException) { }
    }

    private string Mp3(string folder, string name, int size = 10)
    {
        string dir = Path.Combine(_songs, folder);
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, name);
        File.WriteAllBytes(path, new byte[size]);
        return path;
    }

    private string Osu(string folder, string name)
    {
        string dir = Path.Combine(_songs, folder);
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, name);
        File.WriteAllText(path, "x");
        return path;
    }

    [Fact]
    public void AppendWritesTheDocumentedLineAndDeduplicates()
    {
        var store = new Mp3ManifestStore(_songs);
        string osu = Path.Combine(_songs, "1 A - B", "a.osu");
        store.Append(Path.Combine("1 A - B", "b 1.100x.mp3"), osu);
        store.Append(Path.Combine("1 A - B", "b 1.100x.mp3"), osu);
        string[] lines = File.ReadAllLines(store.ManifestPath);
        Assert.Equal(new[] { Path.Combine("1 A - B", "b 1.100x.mp3") + " | " + osu }, lines);
        Assert.Equal(new byte[] { (byte)'1' }, File.ReadAllBytes(store.ManifestPath).Take(1).ToArray()); // no BOM
    }

    [Fact]
    public void ToRelativeMp3PathHandlesInsideAndOutsideTheSongsFolder()
    {
        var store = new Mp3ManifestStore(_songs);
        Assert.Equal(Path.Combine("123 Artist - Song feat. X", "a.mp3"), store.ToRelativeMp3Path(Path.Combine(_songs, "123 Artist - Song feat. X"), "a.mp3"));
        Assert.Equal(Path.Combine("elsewhere", "a.mp3"), store.ToRelativeMp3Path(Path.Combine(Path.GetTempPath(), "x", "elsewhere"), "a.mp3"));
    }

    [Fact]
    public void AppendIsANoOpWhenTheSongsFolderDoesNotExist()
    {
        var store = new Mp3ManifestStore(Path.Combine(_songs, "missing"));
        store.Append("a\\b.mp3", "c.osu");
        Assert.False(File.Exists(store.ManifestPath));
    }

    [Fact]
    public void UnusedMeansNoListedOsuSurvivesAndTheMp3StillExists()
    {
        var store = new Mp3ManifestStore(_songs);
        // set A: its only .osu is gone -> unused
        string a = Mp3("A", "a 1.100x.mp3", 123);
        store.Append(Path.Combine("A", "a 1.100x.mp3"), Path.Combine(_songs, "A", "gone.osu"));
        // set B: two diffs share the mp3, one still exists -> in use
        string b = Mp3("B", "b 1.100x.mp3");
        store.Append(Path.Combine("B", "b 1.100x.mp3"), Path.Combine(_songs, "B", "gone.osu"));
        string alive = Osu("B", "alive.osu");
        store.Append(Path.Combine("B", "b 1.100x.mp3"), alive);
        // set C: osu gone and mp3 gone too -> nothing to offer
        store.Append(Path.Combine("C", "c.mp3"), Path.Combine(_songs, "C", "gone.osu"));

        var unused = store.GetUnusedMp3s();
        Assert.Single(unused);
        Assert.Equal(a, unused[0].FullPath);
        Assert.Equal(123L, unused[0].SizeBytes);
        Assert.True(File.Exists(b));
    }

    [Fact]
    public void CleanUpDropsLinesWhoseMp3IsGoneAndMalformedLines()
    {
        var store = new Mp3ManifestStore(_songs);
        Mp3("A", "keep.mp3");
        store.Append(Path.Combine("A", "keep.mp3"), Path.Combine(_songs, "A", "k.osu"));
        store.Append(Path.Combine("A", "gone.mp3"), Path.Combine(_songs, "A", "g.osu"));
        File.AppendAllText(store.ManifestPath, "this line is garbage" + Environment.NewLine);
        store.CleanUpManifestFile();
        string[] lines = File.ReadAllLines(store.ManifestPath);
        Assert.Single(lines);
        Assert.StartsWith(Path.Combine("A", "keep.mp3"), lines[0]);
        Assert.False(File.Exists(store.ManifestPath + ".tmp"));
    }

    [Fact]
    public void CleanUpWithoutAManifestDoesNothing()
    {
        new Mp3ManifestStore(_songs).CleanUpManifestFile();
        Assert.False(File.Exists(Path.Combine(_songs, Mp3ManifestStore.FileName)));
    }

    [Fact]
    public void DeleteRemovesOnlyCurrentlyUnusedSelectionsAndTidiesTheManifest()
    {
        var store = new Mp3ManifestStore(_songs);
        string a = Mp3("A", "a.mp3", 50);
        string b = Mp3("B", "b.mp3", 70);
        store.Append(Path.Combine("A", "a.mp3"), Path.Combine(_songs, "A", "gone.osu"));
        string alive = Osu("B", "alive.osu");
        store.Append(Path.Combine("B", "b.mp3"), alive);

        var stale = new[]
        {
            new OsuBeatsnap.Core.Models.UnusedMp3Entry(a, DateTime.Now, 50),
            new OsuBeatsnap.Core.Models.UnusedMp3Entry(b, DateTime.Now, 70),    // stale selection: B is in use again
            new OsuBeatsnap.Core.Models.UnusedMp3Entry(Path.Combine(_songs, "A", "not-in-manifest.mp3"), DateTime.Now, 1),
        };
        var result = store.DeleteUnusedMp3s(stale);

        Assert.Equal(1, result.Deleted);
        Assert.Equal(50L, result.BytesFreed);
        Assert.Empty(result.Failed);
        Assert.False(File.Exists(a));
        Assert.True(File.Exists(b));
        string[] lines = File.ReadAllLines(store.ManifestPath);
        Assert.Single(lines);
        Assert.StartsWith(Path.Combine("B", "b.mp3"), lines[0]);
    }

    [Fact]
    public void LinesWithSpacesAndUnicodeSurvive()
    {
        var store = new Mp3ManifestStore(_songs);
        string rel = Path.Combine("123 Ａrtist - Söng feat. X", "テスト 1.100x (pitch raised).mp3");
        Mp3("123 Ａrtist - Söng feat. X", "テスト 1.100x (pitch raised).mp3");
        store.Append(rel, Path.Combine(_songs, "123 Ａrtist - Söng feat. X", "gone.osu"));
        Assert.Single(store.GetUnusedMp3s());
    }
}
