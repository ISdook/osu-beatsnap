using System;
using OsuBeatsnap.Core.Beatmaps;

namespace OsuBeatsnap.Core.Difficulty;

/// <summary>
/// AR / OD rate scaling and numeric helpers (01_REPO_ANALYSIS.md §5.1, §5.2, §5.5).
/// All arithmetic is <see cref="decimal"/> so results are locale- and floating-point independent.
/// </summary>
public static class DifficultyMath
{
    /// <summary>Highest AR / OD the editor will produce (osu! displays up to 11 with DT).</summary>
    public const decimal MaxScaledValue = 11m;

    // ---- AR -------------------------------------------------------------------------------------------------

    /// <summary>Preempt time in ms for a given approach rate (original: ApproachRateToMs).</summary>
    public static decimal ApproachRateToMs(decimal ar)
        => ar <= 5m ? 1800m - 120m * ar : 1200m - 150m * (ar - 5m);

    /// <summary>
    /// Discrete 0.1-step search replicating the original quirk: walk AR 0..11.0, stop as soon as the distance
    /// stops shrinking and return the previous step (so ties round DOWN). If the loop finishes the value 300 is
    /// returned (the caller clamps it to 11).
    /// </summary>
    public static decimal MsToApproachRate(decimal ms)
    {
        decimal smallestDiff = decimal.MaxValue;
        for (int ar = 0; ar <= 110; ar++)
        {
            decimal diff = Math.Abs(ApproachRateToMs(ar / 10m) - ms);
            if (diff >= smallestDiff)
                return (ar - 1) / 10m;
            smallestDiff = diff;
        }
        return 300m;
    }

    /// <summary>AR after applying <paramref name="rate"/> (1.5 = DT speed), clamped to [0, 11].</summary>
    public static decimal CalculateMultipliedAR(decimal originalAr, decimal rate)
    {
        if (rate <= 0m) throw new ArgumentOutOfRangeException(nameof(rate), "rate must be positive");
        decimal newMs = ApproachRateToMs(originalAr) / rate;
        return Clamp(MsToApproachRate(newMs), 0m, MaxScaledValue);
    }

    /// <summary>AR of <paramref name="map"/> (its current working value) after applying <paramref name="rate"/>.</summary>
    public static decimal CalculateMultipliedAR(BeatmapDocument map, decimal rate) => CalculateMultipliedAR(map.ApproachRate, rate);

    // ---- OD -------------------------------------------------------------------------------------------------

    /// <summary>300-window in ms for a given overall difficulty (original: OverallDifficultyToMs).</summary>
    public static decimal OverallDifficultyToMs(decimal od) => -6m * od + 79.5m;

    public static decimal MsToOverallDifficulty(decimal ms) => (79.5m - ms) / 6m;

    /// <summary>OD after applying <paramref name="rate"/>; uses banker's rounding to 0.1 like the original.</summary>
    public static decimal CalculateMultipliedOD(decimal originalOd, decimal rate)
    {
        if (rate <= 0m) throw new ArgumentOutOfRangeException(nameof(rate), "rate must be positive");
        decimal newMs = OverallDifficultyToMs(originalOd) / rate;
        decimal od = Math.Round(MsToOverallDifficulty(newMs) * 10m) / 10m; // Math.Round(decimal) = round-half-to-even
        return Clamp(od, 0m, MaxScaledValue);
    }

    /// <summary>OD of <paramref name="map"/> (its current working value) after applying <paramref name="rate"/>.</summary>
    public static decimal CalculateMultipliedOD(BeatmapDocument map, decimal rate) => CalculateMultipliedOD(map.OverallDifficulty, rate);

    // ---- HardRock -------------------------------------------------------------------------------------------

    /// <summary>HR circle size (NOT clamped, like the original: CS * 1.3).</summary>
    public static decimal HardRockCircleSize(decimal originalCs) => originalCs * 1.3m;

    // ---- helpers --------------------------------------------------------------------------------------------

    /// <summary>Original JunUtils.Quantize: <c>steps = (int)((value + step/2) / step); return steps * step</c>.</summary>
    public static decimal Quantize(decimal value, decimal step)
    {
        if (step <= 0m) return value;
        int steps = (int)((value + step / 2m) / step);
        return steps * step;
    }

    public static decimal Clamp(decimal value, decimal min, decimal max)
        => value < min ? min : (value > max ? max : value);

    public static int Clamp(int value, int min, int max)
        => value < min ? min : (value > max ? max : value);
}
