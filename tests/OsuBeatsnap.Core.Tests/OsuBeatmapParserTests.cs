using System;
using System.IO;
using System.Linq;
using System.Text;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Models;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class OsuBeatmapParserTests : IDisposable
{
    private readonly string _dir = TestMaps.TempDir();
    private readonly OsuBeatmapParser _parser = new OsuBeatmapParser();

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private BeatmapDocument RoundTrip(BeatmapDocument doc, string name = "out.osu")
    {
        string path = Path.Combine(_dir, name);
        _parser.WriteFile(doc, path);
        return _parser.ParseFile(path);
    }

    // ---- parsing -----------------------------------------------------------------------------------------------

    [Fact]
    public void ParsesStandardMap()
    {
        var d = TestMaps.Parse(TestMaps.Standard());
        Assert.Equal("Some Artist", d.Artist);
        Assert.Equal("Test Song: Remix?", d.Title);
        Assert.Equal("Mapper", d.Creator);
        Assert.Equal("Insane", d.Version);
        Assert.Equal("audio.mp3", d.AudioFilename);
        Assert.Equal(123, d.BeatmapID);
        Assert.Equal(456, d.BeatmapSetID);
        Assert.Equal(GameMode.Osu, d.Mode);
        Assert.Equal(5m, d.HPDrainRate);
        Assert.Equal(4m, d.CircleSize);
        Assert.Equal(8m, d.OverallDifficulty);
        Assert.Equal(9m, d.ApproachRate);
        Assert.Equal(10000, d.PreviewTime);
        Assert.Equal(5, d.HitObjectCount);
        Assert.Equal("bg, name.jpg", d.BackgroundFilename); // quote-aware CSV keeps the comma
        Assert.Equal(3, d.Original.TimingPoints.Count);
        Assert.False(d.HasOsuBeatsnapTag);
    }

    [Theory]
    [InlineData(0, GameMode.Osu)]
    [InlineData(1, GameMode.Taiko)]
    [InlineData(2, GameMode.CatchTheBeat)]
    [InlineData(3, GameMode.Mania)]
    public void ParsesAllModes(int mode, GameMode expected)
        => Assert.Equal(expected, TestMaps.Parse(TestMaps.Standard(mode)).Mode);

    [Fact]
    public void LegacyV5_SixFieldTimingPointsAndMissingApproachRate()
    {
        var d = TestMaps.Parse(TestMaps.LegacyV5);
        Assert.Equal(6m, d.OverallDifficulty);
        Assert.Equal(6m, d.ApproachRate);          // AR falls back to OD
        Assert.False(d.Original.HasApproachRateLine);
        Assert.Equal(2, d.Original.TimingPoints.Count);
        var red = d.Original.TimingPoints[0];
        var green = d.Original.TimingPoints[1];
        Assert.True(red.Uninherited);
        Assert.Equal(0, red.Effects);
        Assert.False(green.Uninherited);           // negative beat length on a legacy line = inherited
        Assert.Equal(-100m, green.BeatLength);
        Assert.Equal(100m, d.OriginalBpms.Bpm);
        Assert.Equal(-1, d.PreviewTime);
    }

    [Fact]
    public void LegacyV5_WriterAppendsApproachRate()
    {
        var d = TestMaps.Parse(TestMaps.LegacyV5);
        string text = _parser.Serialize(d);
        Assert.Contains("ApproachRate:6", text);
        Assert.Equal(6m, RoundTrip(d).ApproachRate);
    }

    [Fact]
    public void SevenFieldTimingPointsUseTheUninheritedFlag()
    {
        string text = TestMaps.Standard().Replace("1000,500,4,2,0,60,1,0", "1000,500,4,2,0,60,0")
                                         .Replace("5000,-50,4,2,0,60,0,0", "5000,-50,4,2,0,60,1");
        var d = TestMaps.Parse(text);
        Assert.False(d.Original.TimingPoints[0].Uninherited);
        Assert.True(d.Original.TimingPoints[1].Uninherited);
        Assert.Equal(0, d.Original.TimingPoints[0].Effects);
    }

    [Fact]
    public void EmptyMapParsesWithZeroHitObjects()
    {
        var d = TestMaps.Parse(TestMaps.EmptyMap);
        Assert.Equal(0, d.HitObjectCount);
        Assert.Equal(120m, d.OriginalBpms.Bpm);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not an osu file\r\n[General]\r\nAudioFilename: a.mp3")]
    [InlineData("osu file format v14\r\n\r\n[Metadata]\r\nTitle:x")]                       // no [General]
    [InlineData("osu file format v14\r\n\r\n[General]\r\nMode: 0")]                        // no AudioFilename
    [InlineData("osu file format v14\r\n\r\n[General]\r\nAudioFilename: a.mp3\r\n\r\n[TimingPoints]\r\nabc,def\r\n")]
    [InlineData("osu file format v14\r\n\r\n[General]\r\nAudioFilename: a.mp3\r\n\r\n[HitObjects]\r\n1,2\r\n")]
    public void CorruptFilesThrowParseException(string text)
        => Assert.Throws<BeatmapParseException>(() => TestMaps.Parse(text));

    [Fact]
    public void ToleratesBomBlankLinesAndMixedLineEndings()
    {
        string text = "﻿" + TestMaps.Standard().Replace("\r\n", "\n").Replace("\n", "\r\n\r\n");
        Assert.Equal(5, TestMaps.Parse(text).HitObjectCount);
    }

    [Fact]
    public void DuplicateSectionsAreMerged()
    {
        string text = TestMaps.Standard() + "\r\n[HitObjects]\r\n10,10,40000,1,0,0:0:0:0:\r\n";
        Assert.Equal(6, TestMaps.Parse(text).HitObjectCount);
    }

    // ---- writing / round trip ------------------------------------------------------------------------------------

    [Fact]
    public void WritesHeaderEightSectionsInOrderAndUtf8()
    {
        string path = Path.Combine(_dir, "w.osu");
        _parser.WriteFile(TestMaps.Parse(TestMaps.Standard()), path);
        byte[] bytes = File.ReadAllBytes(path);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray()); // UTF-8 with BOM like File.WriteAllLines(UTF8)
        string text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.StartsWith("osu file format v14\r\n\r\n[General]", text);
        int last = -1;
        foreach (string s in new[] { "[General]", "[Editor]", "[Metadata]", "[Difficulty]", "[Events]", "[TimingPoints]", "[Colours]", "[HitObjects]" })
        {
            int at = text.IndexOf(s, StringComparison.Ordinal);
            Assert.True(at > last, s + " out of order");
            last = at;
        }
    }

    [Fact]
    public void RoundTripPreservesEverythingAtRate1()
    {
        var a = TestMaps.Parse(TestMaps.Standard());
        var b = RoundTrip(a);
        Assert.Equal(a.Artist, b.Artist);
        Assert.Equal("Test Song: Remix?", b.Title);
        Assert.Equal(a.Working.HitObjects.Select(h => h.Serialize()), b.Working.HitObjects.Select(h => h.Serialize()));
        Assert.Equal(a.Working.TimingPoints.Select(t => t.Serialize()), b.Working.TimingPoints.Select(t => t.Serialize()));
        Assert.Equal(a.Working.Events.Select(e => e.Serialize()), b.Working.Events.Select(e => e.Serialize()));
        Assert.Equal(a.Working.Editor, b.Working.Editor);
        Assert.Equal(a.Working.Colours, b.Working.Colours);
        Assert.Equal(a.PreviewTime, b.PreviewTime);
    }

    [Fact]
    public void ColoursKeepSliderBorderAndSliderTrackOverride()
    {
        string text = _parser.Serialize(TestMaps.Parse(TestMaps.Standard()));
        Assert.Contains("SliderBorder : 4,5,6", text);
        Assert.Contains("SliderTrackOverride : 1,2,3", text);
        Assert.Contains("Combo1 : 255,0,0", text);
    }

    [Fact]
    public void UnknownGeneralLinesCommentsAndStoryboardAreKept()
    {
        string text = _parser.Serialize(TestMaps.Parse(TestMaps.Standard()));
        Assert.Contains("CustomUnknownKey: keep me", text);
        Assert.Contains("//Background and Video events", text);
        Assert.Contains("Sprite,Background,Centre,\"sb.png\",320,240", text);
        Assert.Contains("\r\n F,0,1000,,1\r\n", text);
        Assert.Contains("Bookmarks: 1000,2000", text);
    }

    [Fact]
    public void EventsAreWrittenInDocumentedForm()
    {
        string text = _parser.Serialize(TestMaps.Parse(TestMaps.Standard()));
        Assert.Contains("0,0,\"bg, name.jpg\",0,0", text);
        Assert.Contains("Video,500,\"video.avi\"", text);
        Assert.DoesNotContain("video.avi\",0,0", text); // offsets are dropped
        Assert.Contains("2,20000,25000", text);
    }

    [Fact]
    public void UnicodeMetadataSurvives()
    {
        var b = RoundTrip(TestMaps.Parse(TestMaps.Standard()));
        string text = File.ReadAllText(Path.Combine(_dir, "out.osu"), Encoding.UTF8);
        Assert.Contains("TitleUnicode:テスト", text);
        Assert.Contains("ArtistUnicode:アーティスト", text);
        Assert.Equal("Some Artist", b.Artist);
    }

    [Fact]
    public void UnknownSectionsAreCarriedAlong()
    {
        string text = TestMaps.Standard() + "\r\n[Variables]\r\n$x=5\r\n";
        string written = _parser.Serialize(TestMaps.Parse(text));
        Assert.Contains("[Variables]\r\n$x=5", written);
    }

    // ---- SetRate -------------------------------------------------------------------------------------------------

    [Fact]
    public void SetRate_ScalesEveryTimestampKind()
    {
        var d = TestMaps.Parse(TestMaps.Standard());
        d.SetRate(1.25m);
        var tps = d.Working.TimingPoints;
        Assert.Equal(800, tps[0].Time);                    // 1000 / 1.25
        Assert.Equal(400m, tps[0].BeatLength);             // uninherited: beatLength / rate
        Assert.Equal(4000, tps[1].Time);                   // 5000 / 1.25
        Assert.Equal(-50m, tps[1].BeatLength);             // inherited: unchanged
        Assert.Equal(8000, tps[2].Time);
        Assert.Equal(320m, tps[2].BeatLength);
        Assert.Equal(8000, d.PreviewTime);                 // (1 / 1.25) * 10000
        Assert.Equal(new[] { 800, 1600, 2400, 16000, 24000 }, d.Working.HitObjects.Select(h => h.Time).ToArray());
        Assert.Equal(4800, d.Working.HitObjects[2].EndTime); // spinner end 6000 / 1.25
        var video = d.Working.Events.OfType<VideoEvent>().Single();
        Assert.Equal(400, video.StartTime);
        var brk = d.Working.Events.OfType<BreakEvent>().Single();
        Assert.Equal(16000, brk.Start);
        Assert.Equal(20000, brk.End);
        Assert.Equal("1000,2000", d.Working.Editor.Single(l => l.StartsWith("Bookmarks")).Substring("Bookmarks: ".Length)); // bookmarks are not scaled
        Assert.Contains("F,0,1000,,1", string.Join("|", d.Working.Events.OfType<RawEvent>().Select(r => r.Line))); // storyboard is not scaled
    }

    [Fact]
    public void SetRate_TruncatesTowardZero()
    {
        var d = TestMaps.Parse(TestMaps.Standard());
        d.SetRate(1.1m);
        Assert.Equal(909, d.Working.HitObjects[0].Time);   // 1000 / 1.1 = 909.09
        Assert.Equal(18182, d.Working.HitObjects[3].Time); // 20001 / 1.1 = 18182.72 -> 18182
        Assert.Equal(9090, d.PreviewTime);                 // (1 / 1.1) * 10000 = 9090.9
    }

    [Fact]
    public void SetRate_RepeatedCallsNeverDrift()
    {
        var once = TestMaps.Parse(TestMaps.Standard());
        once.SetRate(1.1m);

        var many = TestMaps.Parse(TestMaps.Standard());
        foreach (decimal r in new[] { 1.5m, 0.75m, 2m, 1.33m, 1.1m }) many.SetRate(r);

        Assert.Equal(once.Working.HitObjects.Select(h => h.Serialize()), many.Working.HitObjects.Select(h => h.Serialize()));
        Assert.Equal(once.Working.TimingPoints.Select(t => t.Serialize()), many.Working.TimingPoints.Select(t => t.Serialize()));
        Assert.Equal(once.PreviewTime, many.PreviewTime);

        many.SetRate(1m);
        Assert.Equal(TestMaps.Parse(TestMaps.Standard()).Working.HitObjects.Select(h => h.Serialize()), many.Working.HitObjects.Select(h => h.Serialize()));
    }

    [Fact]
    public void SetRate_RoundTripProducesValidScaledFile()
    {
        var d = TestMaps.Parse(TestMaps.Standard());
        d.SetRate(1.25m);
        var back = RoundTrip(d, "rate.osu");
        Assert.Equal(8000, back.PreviewTime);
        Assert.Equal(400m, back.Original.TimingPoints[0].BeatLength);
        Assert.Equal(-50m, back.Original.TimingPoints[1].BeatLength);
        Assert.Equal(800, back.Original.HitObjects[0].Time);
        Assert.Equal(4800, back.Original.HitObjects[2].EndTime);
        Assert.Equal(5, back.HitObjectCount);
    }

    [Fact]
    public void SetRate_KeepsMissingPreviewTimeUnset()
    {
        var d = TestMaps.Parse(TestMaps.LegacyV5);
        d.SetRate(1.5m);
        Assert.Equal(-1, d.PreviewTime);
        Assert.DoesNotContain("PreviewTime: 0", _parser.Serialize(d));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void SetRate_RejectsNonPositiveRates(string rate)
        => Assert.Throws<ArgumentOutOfRangeException>(() => TestMaps.Parse(TestMaps.Standard()).SetRate(decimal.Parse(rate)));

    [Fact]
    public void ManiaHoldNotesScaleStartAndEnd()
    {
        var d = TestMaps.Parse(TestMaps.Mania);
        Assert.Equal(3500, d.Original.HitObjects[1].EndTime);
        d.SetRate(2m);
        var hold = d.Working.HitObjects[1];
        Assert.Equal(1000, hold.Time);
        Assert.Equal(1750, hold.EndTime);
        Assert.Equal("192,192,1000,128,0,1750:0:0:0:0:", hold.Serialize()); // hit sample suffix preserved
    }

    [Fact]
    public void SliderRemainderIsPreservedVerbatim()
    {
        var d = TestMaps.Parse(TestMaps.Standard());
        d.SetRate(2m);
        Assert.Equal("100,100,1000,2,0,L|200:100,1,100,0|0,0:0|0:0,0:0:0:0:", d.Working.HitObjects[1].Serialize());
    }

    // ---- spinners ------------------------------------------------------------------------------------------------

    [Fact]
    public void RemoveSpinners_RemovesAndSurvivesSetRate()
    {
        var d = TestMaps.Parse(TestMaps.Standard());
        d.RemoveSpinners();
        Assert.Equal(4, d.HitObjectCount);
        Assert.DoesNotContain(d.Working.HitObjects, h => h.IsSpinner);
        d.SetRate(1.5m);
        Assert.Equal(4, d.HitObjectCount);
        Assert.Equal(5, d.Original.HitObjects.Count); // the original tree is untouched
    }

    // ---- locale --------------------------------------------------------------------------------------------------

    [Fact]
    public void ParsingAndWritingIgnoreTheCurrentCulture()
    {
        var saved = System.Threading.Thread.CurrentThread.CurrentCulture;
        try
        {
            System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            var d = TestMaps.Parse(TestMaps.Standard().Replace("SliderMultiplier:1.4", "SliderMultiplier:1.4").Replace("CircleSize:4", "CircleSize:4.5"));
            Assert.Equal(4.5m, d.CircleSize);
            d.SetRate(1.1m);
            d.ApproachRate = 9.3m;
            string text = _parser.Serialize(d);
            Assert.Contains("CircleSize:4.5", text);
            Assert.Contains("ApproachRate:9.3", text);
            string difficulty = text.Substring(text.IndexOf("[Difficulty]", StringComparison.Ordinal), text.IndexOf("[Events]", StringComparison.Ordinal) - text.IndexOf("[Difficulty]", StringComparison.Ordinal));
            Assert.DoesNotContain("4,5", difficulty);   // no comma decimal separators in numeric fields
            Assert.Contains("454.545454545", text);     // 500 / 1.1 with a dot, never a comma
        }
        finally { System.Threading.Thread.CurrentThread.CurrentCulture = saved; }
    }
}
