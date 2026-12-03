using System;
using System.Globalization;
using System.IO;
using System.Threading;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Difficulty;
using OsuBeatsnap.Core.Editor;
using OsuBeatsnap.Core.StarRating;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

/// <summary>Everything that parses or prints numbers must behave identically under comma-decimal and Arabic cultures.</summary>
public class LocaleInvarianceTests
{
    private static T Under<T>(string culture, Func<T> action)
    {
        var thread = Thread.CurrentThread;
        var savedC = thread.CurrentCulture; var savedU = thread.CurrentUICulture;
        try
        {
            thread.CurrentCulture = new CultureInfo(culture);
            thread.CurrentUICulture = new CultureInfo(culture);
            return action();
        }
        finally { thread.CurrentCulture = savedC; thread.CurrentUICulture = savedU; }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    [InlineData("tr-TR")]
    [InlineData("fr-FR")]
    public void ParseEditSerializeIsCultureIndependent(string culture)
    {
        string reference = Under("en-US", () => Edit());
        Assert.Equal(reference, Under(culture, () => Edit()));
    }

    private static string Edit()
    {
        var parser = new OsuBeatmapParser();
        var original = parser.ParseText(TestMaps.Standard(), "");
        var map = original.Clone();
        map.SetRate(1.1m);
        map.ApproachRate = DifficultyMath.CalculateMultipliedAR(original, 1.1m);
        map.OverallDifficulty = DifficultyMath.CalculateMultipliedOD(original, 1.1m);
        var export = map.Clone();
        BeatmapMutator.ModifyMetadata(export, map, original, false, true);
        return parser.Serialize(export) + "|" + BeatmapMutator.GetExportAudioFilename("a.mp3", 1.1m, false, true);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void OppaiOutputParsingIsCultureIndependent(string culture)
    {
        var r = Under(culture, () => OppaiStarRatingCalculator.ParseOutput("{\"errstr\":\"no error\",\"stars\":6.25,\"aim_stars\":3.5,\"speed_stars\":2.75}"));
        Assert.True(r.Success);
        Assert.Equal(6.25m, r.Stars);
        Assert.Equal(3.5m, r.AimStars);
        Assert.Equal(2.75m, r.SpeedStars);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void DifficultyMathIsCultureIndependent(string culture)
        => Assert.Equal(DifficultyMath.CalculateMultipliedAR(9m, 1.5m), Under(culture, () => DifficultyMath.CalculateMultipliedAR(9m, 1.5m)));
}
