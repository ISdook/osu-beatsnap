using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Import;
using OsuBeatsnap.Core.Models;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class MapFileImporterTests : IDisposable
{
    private readonly string _dir = TestMaps.TempDir();
    private string ImportRoot => Path.Combine(_dir, "imports");

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private MapFileImporter Importer() => new MapFileImporter(new OsuBeatmapParser(), ImportRoot);

    private string MakeOsz(string name, params (string Entry, string Content)[] files)
    {
        string path = Path.Combine(_dir, name);
        using (var stream = new FileStream(path, FileMode.Create))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, false, Encoding.UTF8))
        {
            foreach (var (entry, content) in files)
            {
                using (var w = new StreamWriter(zip.CreateEntry(entry).Open(), new UTF8Encoding(false)))
                    w.Write(content);
            }
        }
        return path;
    }

    [Theory]
    [InlineData("map.osz", true)]
    [InlineData("MAP.OSU", true)]
    [InlineData("song.mp3", false)]
    [InlineData("noextension", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsSupported_AcceptsOnlyOszAndOsu(string? path, bool expected) => Assert.Equal(expected, MapFileImporter.IsSupported(path));

    [Fact]
    public void SingleOsuFile_IsReturnedInPlace()
    {
        string osu = TestMaps.WriteMap(_dir, "single.osu", TestMaps.Standard(version: "Hard"));
        var result = Importer().Import(osu);

        var only = Assert.Single(result);
        Assert.Equal(Path.GetFullPath(osu), only.OsuPath);
        Assert.Equal("Hard", only.Version);
        Assert.Equal("Some Artist", only.Artist);
        Assert.False(only.IsGenerated);
        Assert.False(Directory.Exists(ImportRoot)); // nothing is extracted for a loose .osu
    }

    [Fact]
    public void Osz_IsExtracted_AndOriginalDifficultiesComeFirst()
    {
        string osz = MakeOsz("123 Artist - Song.osz",
            ("b-insane.osu", TestMaps.Standard(version: "Insane")),
            ("a-gen.osu", TestMaps.Standard(version: "Insane 1.2x (240bpm)", tags: "osubeatsnap")),
            ("c-easy.osu", TestMaps.Standard(version: "Easy", mode: 1)),
            ("audio.mp3", "not really audio"),
            ("sb/sprite.png", "png"));

        var result = Importer().Import(osz);

        Assert.Equal(new[] { "Easy", "Insane", "Insane 1.2x (240bpm)" }, result.Select(d => d.Version).ToArray());
        Assert.True(result[2].IsGenerated);
        Assert.Equal(GameMode.Taiko, result[0].Mode);
        Assert.Equal("[Easy] (taiko)", result[0].DisplayName);

        string folder = Path.Combine(ImportRoot, "123 Artist - Song");
        Assert.All(result, d => Assert.Equal(folder, Path.GetDirectoryName(d.OsuPath)));
        Assert.True(File.Exists(Path.Combine(folder, "audio.mp3")));
        Assert.True(File.Exists(Path.Combine(folder, "sb", "sprite.png")));
    }

    [Fact]
    public void Osz_OpenedTwice_ReplacesThePreviousExtraction()
    {
        string osz = MakeOsz("set.osz", ("x.osu", TestMaps.Standard()));
        var importer = Importer();
        importer.Import(osz);
        string folder = Path.Combine(ImportRoot, "set");
        File.WriteAllText(Path.Combine(folder, "stale.txt"), "left over");

        importer.Import(osz);

        Assert.False(File.Exists(Path.Combine(folder, "stale.txt")));
        Assert.True(File.Exists(Path.Combine(folder, "x.osu")));
    }

    [Fact]
    public void Osz_EntriesThatEscapeTheTargetFolder_AreSkipped()
    {
        string osz = MakeOsz("evil.osz",
            ("ok.osu", TestMaps.Standard()),
            ("../outside.txt", "should not be written"),
            ("sub/../../outside2.txt", "should not be written"));

        Importer().Import(osz);

        Assert.False(File.Exists(Path.Combine(ImportRoot, "outside.txt")));
        Assert.False(File.Exists(Path.Combine(ImportRoot, "outside2.txt")));
        Assert.False(File.Exists(Path.Combine(_dir, "outside.txt")));
    }

    [Fact]
    public void Osz_WithoutUsableDifficulties_IsRejected()
    {
        string osz = MakeOsz("empty.osz", ("audio.mp3", "x"), ("broken.osu", "this is not a beatmap"));
        Assert.Throws<InvalidDataException>(() => Importer().Import(osz));
    }

    [Fact]
    public void NotAZipFile_IsRejectedWithAClearMessage()
    {
        string fake = Path.Combine(_dir, "fake.osz");
        File.WriteAllText(fake, "definitely not a zip");
        var ex = Assert.Throws<InvalidDataException>(() => Importer().Import(fake));
        Assert.Contains("fake.osz", ex.Message);
    }

    [Fact]
    public void MissingFile_AndWrongExtension_AreRejected()
    {
        Assert.Throws<FileNotFoundException>(() => Importer().Import(Path.Combine(_dir, "missing.osz")));
        string mp3 = Path.Combine(_dir, "song.mp3");
        File.WriteAllText(mp3, "x");
        Assert.Throws<NotSupportedException>(() => Importer().Import(mp3));
    }

    [Fact]
    public void CleanUp_RemovesOnlyOldExtractions()
    {
        var importer = Importer();
        string oldDir = Path.Combine(ImportRoot, "old");
        string newDir = Path.Combine(ImportRoot, "new");
        Directory.CreateDirectory(oldDir);
        Directory.CreateDirectory(newDir);
        Directory.SetLastWriteTimeUtc(oldDir, DateTime.UtcNow.AddDays(-10));

        importer.CleanUp(TimeSpan.FromDays(7));

        Assert.False(Directory.Exists(oldDir));
        Assert.True(Directory.Exists(newDir));
    }

    [Theory]
    [InlineData("tag1 osubeatsnap", true)]
    [InlineData("tag1 osutrainer", true)]   // difficulties made by FunOrange's osu-trainer are recognised too
    [InlineData("tag1 OSUBEATSNAP", true)]
    [InlineData("tag1 tag2", false)]
    [InlineData("osubeatsnapx", false)]
    public void GeneratedTag_IsRecognised(string tags, bool expected)
        => Assert.Equal(expected, TestMaps.Parse(TestMaps.Standard(tags: tags)).HasOsuBeatsnapTag);
}
