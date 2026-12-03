using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Difficulty;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class BeatmapMutatorTests
{
    [Theory]
    [InlineData("Normal Text", "Normal Text")]
    [InlineData("a\"b*c\\d/e?f<g>h|i:j", "abcdefghij")]
    [InlineData("feat. X (Y) [Z]", "feat. X (Y) [Z]")]
    [InlineData("テスト 曲", "テスト 曲")]
    [InlineData("", "")]
    public void NormalizeText_StripsForbiddenCharacters(string input, string expected)
        => Assert.Equal(expected, BeatmapMutator.NormalizeText(input));

    [Fact]
    public void NormalizeText_Null_IsEmpty() => Assert.Equal("", BeatmapMutator.NormalizeText(null));

    [Theory]
    [InlineData("audio.mp3", "1.1", false, false, "audio 1.100x.mp3")]
    [InlineData("audio.mp3", "1.1", false, true, "audio 1.100x (pitch raised).mp3")]
    [InlineData("audio.mp3", "0.8", false, true, "audio 0.800x (pitch lowered).mp3")]
    [InlineData("audio.mp3", "1.25", true, false, "audio 1.250x withDT.mp3")]
    [InlineData("audio.mp3", "1.25", true, true, "audio 1.250x withDT (pitch raised).mp3")]
    [InlineData("audio.mp3", "1.0", true, false, "audio 1.000x withDT.mp3")]   // preDT at 1.00x still produces a new file
    [InlineData("audio.mp3", "1.0", true, true, "audio 1.000x withDT.mp3")]    // no pitch suffix without a rate change
    [InlineData("audio.mp3", "1.0", false, false, "audio.mp3")]
    [InlineData("audio.mp3", "1.0005", false, true, "audio.mp3")]               // within +-0.001: no re-encode
    [InlineData("My Song.ogg", "1.5", false, false, "My Song 1.500x.mp3")]       // output is always mp3
    public void ExportAudioFilename(string original, string multiplier, bool preDt, bool pitch, string expected)
        => Assert.Equal(expected, BeatmapMutator.GetExportAudioFilename(original, decimal.Parse(multiplier, System.Globalization.CultureInfo.InvariantCulture), preDt, pitch));

    private static (BeatmapDocument original, BeatmapDocument @new) Pair(int mode = 0, decimal rate = 1.1m)
    {
        var original = TestMaps.Parse(TestMaps.Standard(mode));
        var n = original.Clone();
        n.SetRate(rate);
        n.ApproachRate = DifficultyMath.CalculateMultipliedAR(original, rate);
        n.OverallDifficulty = DifficultyMath.CalculateMultipliedOD(original, rate);
        return (original, n);
    }

    [Fact]
    public void Version_AppendsRateAndBpm()
    {
        var (o, n) = Pair();
        var export = n.Clone();
        BeatmapMutator.ModifyMetadata(export, n, o, preDoubleTime: false, changePitch: false);
        Assert.Equal("Insane 1.1x (165bpm)", export.Version);
        Assert.Equal("tag1 tag2 osubeatsnap", export.Tags);
        Assert.Equal("audio 1.100x.mp3", export.AudioFilename);
        Assert.Equal("Some Artist - Test Song Remix (Mapper) [Insane 1.1x (165bpm)].osu", export.OutputFileName);
    }

    [Fact]
    public void Version_AppendsChangedDifficultyValues()
    {
        var (o, n) = Pair();
        n.HPDrainRate = 6m;
        n.CircleSize = 4.5m;
        n.ApproachRate = 9.7m;       // differs from the scaled AR (9.4)
        n.OverallDifficulty = 10.4m; // > 10 always shows
        var export = n.Clone();
        BeatmapMutator.ModifyMetadata(export, n, o, false, false);
        Assert.Equal("Insane 1.1x (165bpm) HP6 CS4.5 AR9.7 OD10.4", export.Version);
    }

    [Fact]
    public void Version_UnchangedMapKeepsVersionButStillGetsTag()
    {
        var o = TestMaps.Parse(TestMaps.Standard());
        var n = o.Clone();
        n.SetRate(1m);
        n.ApproachRate = DifficultyMath.CalculateMultipliedAR(o, 1m);
        n.OverallDifficulty = DifficultyMath.CalculateMultipliedOD(o, 1m);
        var export = n.Clone();
        BeatmapMutator.ModifyMetadata(export, n, o, false, false);
        Assert.Equal("Insane", export.Version);
        Assert.Equal("audio.mp3", export.AudioFilename);
        Assert.True(export.HasOsuBeatsnapTag);
    }

    [Fact]
    public void Version_PreDoubleTimeShowsRateEvenAtOnePointZero()
    {
        var o = TestMaps.Parse(TestMaps.Standard());
        var n = o.Clone();
        n.SetRate(1m);
        n.ApproachRate = 10.5m;
        var export = n.Clone();
        BeatmapMutator.ModifyMetadata(export, n, o, preDoubleTime: true, changePitch: false);
        Assert.Equal("Insane 1x (150bpm) AR10.5", export.Version);
        Assert.Equal("audio 1.000x withDT.mp3", export.AudioFilename);
    }

    [Theory]
    [InlineData(1)]   // taiko
    [InlineData(3)]   // mania
    public void TaikoAndMania_OmitCsAndArSuffixes(int mode)
    {
        var (o, n) = Pair(mode);
        n.CircleSize = 7m;
        n.ApproachRate = 3m;
        var export = n.Clone();
        BeatmapMutator.ModifyMetadata(export, n, o, false, false);
        Assert.DoesNotContain("CS", export.Version);
        Assert.DoesNotContain("AR", export.Version);
    }

    [Fact]
    public void OsuBeatsnapTagIsNeverDuplicated()
    {
        var (o, n) = Pair();
        n.Tags = "tag1 osubeatsnap";
        var export = n.Clone();
        BeatmapMutator.ModifyMetadata(export, n, o, false, false);
        Assert.Equal("tag1 osubeatsnap", export.Tags);
    }

    [Fact]
    public void EmptyTagsBecomeJustTheMarker()
    {
        var o = TestMaps.Parse(TestMaps.Standard(tags: ""));
        var n = o.Clone();
        var export = n.Clone();
        BeatmapMutator.ModifyMetadata(export, n, o, false, false);
        Assert.Equal("osubeatsnap", export.Tags);
    }

    [Fact]
    public void WrittenFileCarriesNewMetadata()
    {
        var (o, n) = Pair();
        var export = n.Clone();
        BeatmapMutator.ModifyMetadata(export, n, o, false, true);
        string text = new OsuBeatmapParser().Serialize(export);
        Assert.Contains("Version:Insane 1.1x (165bpm)", text);
        Assert.Contains("Tags:tag1 tag2 osubeatsnap", text);
        Assert.Contains("AudioFilename: audio 1.100x (pitch raised).mp3", text);
        Assert.Contains("BeatmapID:123", text);      // ids are kept so the original diff can be found again
        Assert.Contains("BeatmapSetID:456", text);
    }

    [Theory]
    [InlineData("0.1", true)]
    [InlineData("5", true)]
    [InlineData("0.09", false)]
    [InlineData("0", false)]
    [InlineData("5.01", false)]
    public void UserRateRange(string rate, bool valid)
        => Assert.Equal(valid, BeatmapMutator.IsValidUserRate(decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture)));
}
