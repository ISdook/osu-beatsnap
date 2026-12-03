using System;
using OsuBeatsnap.Core.Difficulty;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class DifficultyMathTests
{
    [Theory]
    [InlineData(0, 1800)]
    [InlineData(5, 1200)]
    [InlineData(9, 600)]
    [InlineData(10, 450)]
    [InlineData(11, 300)]
    public void ApproachRateToMs_MatchesOsuFormula(int ar, int expectedMs)
        => Assert.Equal((decimal)expectedMs, DifficultyMath.ApproachRateToMs(ar));

    [Fact]
    public void MsToApproachRate_Exhausted_Returns300_AndTiesRoundDown()
    {
        Assert.Equal(300m, DifficultyMath.MsToApproachRate(0m));      // loop never stops shrinking -> sentinel 300
        Assert.Equal(0m, DifficultyMath.MsToApproachRate(2000m));     // farther than AR0 -> first step wins
        Assert.Equal(5m, DifficultyMath.MsToApproachRate(1200m));
        // 1197 is exactly between AR5.0 (1200) and AR5.1 (1185)? no: 1192.5 is the midpoint -> tie rounds DOWN
        Assert.Equal(5.0m, DifficultyMath.MsToApproachRate(1192.5m));
    }

    [Theory]
    [InlineData("9", "1.5", "10.3")]
    [InlineData("5", "1.5", "7.7")]   // NOTE: 03_CARBON_QA_CHECKLIST.md lists 7.0 here; the documented formula yields 7.7 (see BUILD_NOTES.md)
    [InlineData("8", "1.5", "9.7")]
    [InlineData("10", "1.5", "11")]   // clamped to 11
    [InlineData("10", "1", "10")]
    [InlineData("0", "1", "0")]
    [InlineData("3", "0.75", "0")]
    [InlineData("9", "1.1", "9.4")]
    [InlineData("10", "2", "11")]
    [InlineData("7", "0.5", "0")]
    public void CalculateMultipliedAR_GoldenValues(string ar, string rate, string expected)
        => Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            DifficultyMath.CalculateMultipliedAR(decimal.Parse(ar, System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("8", "1.5", "9.8")]
    [InlineData("5", "1.5", "7.8")]
    [InlineData("10", "1.5", "11")]
    [InlineData("9", "1.1", "9.4")]
    [InlineData("0", "1", "0")]
    [InlineData("7", "0.75", "4.9")]
    [InlineData("10", "1", "10")]
    [InlineData("6", "1.25", "7.4")]
    [InlineData("4", "1.5", "7.1")]
    public void CalculateMultipliedOD_GoldenValues(string od, string rate, string expected)
        => Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            DifficultyMath.CalculateMultipliedOD(decimal.Parse(od, System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void Multiplied_RejectsNonPositiveRate()
    {
        Assert.Throws<System.ArgumentOutOfRangeException>(() => DifficultyMath.CalculateMultipliedAR(8m, 0m));
        Assert.Throws<System.ArgumentOutOfRangeException>(() => DifficultyMath.CalculateMultipliedOD(8m, -1m));
    }

    [Fact]
    public void OverallDifficulty_RoundTrips()
    {
        Assert.Equal(79.5m, DifficultyMath.OverallDifficultyToMs(0m));
        Assert.Equal(19.5m, DifficultyMath.OverallDifficultyToMs(10m));
        Assert.Equal(10m, DifficultyMath.MsToOverallDifficulty(19.5m));
    }

    [Fact]
    public void HardRockCircleSize_IsUnclamped()
    {
        Assert.Equal(5.2m, DifficultyMath.HardRockCircleSize(4m));
        Assert.Equal(11.05m, DifficultyMath.HardRockCircleSize(8.5m)); // > 10 is intentionally not clamped
    }

    [Theory]
    [InlineData("1.12", "0.05", "1.10")]
    [InlineData("1.13", "0.05", "1.15")]
    [InlineData("1.125", "0.05", "1.15")]   // (v + step/2)/step truncates: 1.15/0.05 = 23.0 -> 23 steps
    [InlineData("0", "0.05", "0.00")]
    [InlineData("0.024", "0.05", "0.00")]
    [InlineData("0.025", "0.05", "0.05")]
    [InlineData("203", "5", "205")]
    [InlineData("202", "5", "200")]
    public void Quantize_RoundsHalfUp(string value, string step, string expected)
        => Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            DifficultyMath.Quantize(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(step, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void Clamp_Works()
    {
        Assert.Equal(0m, DifficultyMath.Clamp(-1m, 0m, 10m));
        Assert.Equal(10m, DifficultyMath.Clamp(11m, 0m, 10m));
        Assert.Equal(4m, DifficultyMath.Clamp(4m, 0m, 10m));
        Assert.Equal(3, DifficultyMath.Clamp(3, 0, 5));
    }

    [Theory]
    [InlineData("1.104", "0.01", "1.1")]
    [InlineData("1.106", "0.01", "1.11")]
    [InlineData("1.105", "0.01", "1.11")]
    [InlineData("0.04", "0.1", "0")]
    [InlineData("0.05", "0.1", "0.1")]
    public void Quantize_RoundsHalfUpOnStepGrid(string value, string step, string expected)
        => Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            DifficultyMath.Quantize(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(step, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("0.5")] [InlineData("0.75")] [InlineData("1")] [InlineData("1.1")] [InlineData("1.5")] [InlineData("2")]
    public void ScaledValuesStayInsideTheValidRange(string rate)
    {
        decimal r = decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture);
        foreach (decimal v in new[] { 0m, 5m, 9.5m, 10m, 11m })
        {
            decimal ar = DifficultyMath.CalculateMultipliedAR(v, r);
            decimal od = DifficultyMath.CalculateMultipliedOD(v, r);
            Assert.True(ar >= 0m && ar <= 11m);
            Assert.True(od >= 0m && od <= 11m);
        }
    }

    [Fact]
    public void ArIsIdentityAtRateOneForWholeAndHalfValues()
    {
        foreach (decimal v in new[] { 0m, 1m, 5m, 9.5m, 10m })
            Assert.Equal(v, DifficultyMath.CalculateMultipliedAR(v, 1m));
    }

    [Fact]
    public void PreDoubleTimeInverse_Ar10Point5AtTwoThirds_MatchesQaChecklist()
    {
        // 10.5 -> 375 ms; / (1m/1.5m) = just under 562.5 ms, which is nearer AR 9.3 (555 ms) than AR 9.2 (570 ms) => 9.3,
        // exactly the value 03_CARBON_QA_CHECKLIST.md lists. (A rate a hair above 2/3 would be a true tie and round down to 9.2.)
        Assert.Equal(9.3m, DifficultyMath.CalculateMultipliedAR(10.5m, 1m / 1.5m));
        Assert.Equal(9.3m, DifficultyMath.CalculateMultipliedAR(10.5m, 0.67m));
    }
}
