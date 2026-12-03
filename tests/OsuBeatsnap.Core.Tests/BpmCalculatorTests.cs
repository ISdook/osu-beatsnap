using System.Collections.Generic;
using OsuBeatsnap.Core.Beatmaps;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class BpmCalculatorTests
{
    private static TimingPoint Red(int time, decimal beat) => new TimingPoint(time, beat, 4, 1, 0, 100, true, 0);
    private static TimingPoint Green(int time, decimal sv) => new TimingPoint(time, sv, 4, 1, 0, 100, false, 0);
    private static List<HitObject> Objects(params int[] times)
    {
        var l = new List<HitObject>();
        foreach (int t in times) l.Add(new HitObject(new[] { "0", "0", t.ToString(), "1", "0" }));
        return l;
    }

    [Fact]
    public void SingleTimingPoint()
    {
        var s = BpmCalculator.Calculate(new[] { Red(0, 500m) }, Objects(1000, 2000));
        Assert.Equal(120m, s.Bpm);
        Assert.Equal(120m, s.MinBpm);
        Assert.Equal(120m, s.MaxBpm);
    }

    [Fact]
    public void LongestDurationWins_NotFirstOrLast()
    {
        // 0-1000 @ 500 (120 bpm), 1000-9000 @ 300 (200 bpm), 9000-10000 @ 600 (100 bpm)
        var tps = new[] { Red(0, 500m), Red(1000, 300m), Red(9000, 600m) };
        var s = BpmCalculator.Calculate(tps, Objects(500, 10000));
        Assert.Equal(200m, s.Bpm);
        Assert.Equal(100m, s.MinBpm);   // longest beat length
        Assert.Equal(200m, s.MaxBpm);   // shortest beat length
    }

    [Fact]
    public void SameBeatLengthDurationsAreSummed()
    {
        // 500 appears twice (1000 + 3000 = 4000ms) and beats a single 300 segment of 3500ms
        var tps = new[] { Red(0, 500m), Red(1000, 300m), Red(4500, 500m) };
        var s = BpmCalculator.Calculate(tps, Objects(7500));
        Assert.Equal(120m, s.Bpm);
    }

    [Fact]
    public void InheritedLinesAreIgnored()
    {
        var tps = new[] { Red(0, 500m), Green(1000, -50m), Green(2000, -200m) };
        var s = BpmCalculator.Calculate(tps, Objects(5000));
        Assert.Equal(120m, s.Bpm);
        Assert.Equal(120m, s.MinBpm);
        Assert.Equal(120m, s.MaxBpm);
    }

    [Fact]
    public void LastSegmentRunsToTheLastHitObject()
    {
        var tps = new[] { Red(0, 500m), Red(1000, 250m) };
        // 1000ms at 120bpm, then 4000ms at 240bpm
        Assert.Equal(240m, BpmCalculator.Calculate(tps, Objects(5000)).Bpm);
        // last object before the last timing point: duration clamps to 0, the first segment wins
        Assert.Equal(120m, BpmCalculator.Calculate(tps, Objects(500)).Bpm);
    }

    [Fact]
    public void NoTimingPoints_OrNoUninherited_GivesZero()
    {
        Assert.Equal(0m, BpmCalculator.Calculate(new TimingPoint[0], Objects(100)).Bpm);
        Assert.Equal(0m, BpmCalculator.Calculate(new[] { Green(0, -100m) }, Objects(100)).Bpm);
    }

    [Fact]
    public void EmptyHitObjects_DoesNotThrow()
    {
        var s = BpmCalculator.Calculate(new[] { Red(0, 500m), Red(1000, 400m) }, new HitObject[0]);
        Assert.Equal(120m, s.Bpm);   // first segment (1000ms) beats the last one (0ms)
        Assert.Equal(150m, s.MaxBpm);
    }

    [Fact]
    public void DocumentExposesOriginalAndWorkingBpm()
    {
        var doc = TestMaps.Parse(TestMaps.Standard());
        // 1000-10000 @ 500 (9000ms) vs 10000-30001 @ 400 (20001ms) -> 150 bpm dominant
        Assert.Equal(150m, doc.OriginalBpms.Bpm);
        Assert.Equal(120m, doc.OriginalBpms.MinBpm);
        Assert.Equal(150m, doc.OriginalBpms.MaxBpm);
        doc.SetRate(1.5m);
        Assert.Equal(225m, doc.Bpm, 6);
        Assert.Equal(150m, doc.OriginalBpms.Bpm); // original untouched
    }
}
