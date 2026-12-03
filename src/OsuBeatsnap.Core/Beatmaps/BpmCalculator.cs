using System.Collections.Generic;
using System.Linq;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.Core.Beatmaps;

/// <summary>
/// Dominant / min / max BPM (01_REPO_ANALYSIS.md §5.4): only uninherited timing points count, every one is weighted by the
/// time it stays active (until the next uninherited point; the last one until the last hit object), and the BPM with the
/// greatest accumulated duration wins.
/// </summary>
public static class BpmCalculator
{
    public static BpmSummary Calculate(IReadOnlyList<TimingPoint> timingPoints, IReadOnlyList<HitObject> hitObjects)
    {
        var red = timingPoints.Where(t => t.Uninherited && t.BeatLength > 0m).ToList();
        if (red.Count == 0) return new BpmSummary(0m, 0m, 0m);

        int lastObjectTime = hitObjects.Count == 0 ? 0 : hitObjects[hitObjects.Count - 1].Time;

        // accumulated duration per distinct beatLength, remembering first-seen order so ties resolve deterministically
        var order = new List<decimal>();
        var durations = new Dictionary<decimal, long>();
        for (int i = 0; i < red.Count; i++)
        {
            long duration = i < red.Count - 1
                ? (long)red[i + 1].Time - red[i].Time
                : System.Math.Max(0L, (long)lastObjectTime - red[i].Time);
            decimal b = red[i].BeatLength;
            if (!durations.ContainsKey(b)) { durations[b] = 0; order.Add(b); }
            durations[b] += duration;
        }

        decimal dominant = order[0];
        foreach (decimal b in order)
            if (durations[b] > durations[dominant]) dominant = b;

        decimal longest = red.Max(t => t.BeatLength);
        decimal shortest = red.Min(t => t.BeatLength);
        return new BpmSummary(60000m / dominant, 60000m / longest, 60000m / shortest);
    }
}
