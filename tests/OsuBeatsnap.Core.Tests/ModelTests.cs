using OsuBeatsnap.Core.Models;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class ModelTests
{
    [Fact]
    public void UserProfile_Defaults()
    {
        var all = UserProfile.CreateDefaults();
        Assert.Equal(UserProfile.ProfileCount, all.Length);
        for (int i = 0; i < all.Length; i++) Assert.Equal("Profile " + (i + 1), all[i].Name);
        Assert.True(all[0].ScaleAR);
        Assert.True(all[0].ScaleOD);
        Assert.Equal(200, all[0].LockedBpm);
        Assert.Equal(1.0m, all[0].BpmMultiplier);
        Assert.Equal(17, UserProfile.FieldCount);
    }

    [Fact]
    public void UserProfile_CloneIsIndependent()
    {
        var a = UserProfile.CreateDefault(0);
        var b = a.Clone();
        b.Name = "x"; b.LockedAR = 9.5m;
        Assert.Equal("Profile 1", a.Name);
        Assert.Equal(0m, a.LockedAR);
    }

    [Fact]
    public void Hotkeys_DefaultsAndRoundTrip()
    {
        var h = new HotkeyBindings();
        Assert.Equal(new[] { 0x58, 0x41, 0x53, 0x44, 0x46 }, h.ToArray());
        var r = HotkeyBindings.FromArray(new[] { 1, 2, 3, 4, 5 });
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, r.ToArray());
    }

    [Fact]
    public void AppSettings_Defaults()
    {
        var s = new AppSettings();
        Assert.Equal(4m, s.LockedHPSetting);
        Assert.Equal(4m, s.LockedCSSetting);
        Assert.Equal(9m, s.LockedARSetting);
        Assert.Equal(8m, s.LockedODSetting);
        Assert.Equal(200m, s.LockedBpmSetting);
        Assert.Equal(1m, s.BpmRate);
        Assert.False(s.HighARODMessageShown);
    }
}
