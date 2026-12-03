using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using OsuBeatsnap.Core.Models;
using OsuBeatsnap.Core.Persistence;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class PersistenceTests : IDisposable
{
    private readonly string _dir = TestMaps.TempDir();

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static UserProfile[] Sample()
    {
        var p = UserProfile.CreateDefaults();
        p[1] = new UserProfile
        {
            Name = "Farm 日本",
            HpIsLocked = true, CsIsLocked = true, ArIsLocked = false, OdIsLocked = true,
            LockedHP = 6.5m, LockedCS = 4.2m, LockedAR = 9.7m, LockedOD = 10.4m,
            ScaleAR = false, ScaleOD = true, ForceHardrockCirclesize = true, ChangePitch = true, NoSpinners = true,
            BpmIsLocked = true, LockedBpm = 222, BpmMultiplier = 1.37m,
        };
        return p;
    }

    [Fact]
    public void PresetsRoundTripThe68LineFormat()
    {
        string path = Path.Combine(_dir, "userprofiles.txt");
        var store = new FilePresetStore(path);
        store.Save(Sample());
        string[] lines = File.ReadAllLines(path);
        Assert.Equal(68, lines.Length);
        Assert.Equal("Profile 1", lines[0]);
        Assert.Equal("Farm 日本", lines[17]);
        Assert.Equal(new[] { "True", "True", "False", "True", "6.5", "4.2", "9.7", "10.4", "False", "True", "True", "True", "True", "True", "222", "1.37" }, lines.Skip(18).Take(16).ToArray());

        var back = store.Load();
        var expected = Sample();
        for (int i = 0; i < 4; i++) AssertSame(expected[i], back[i]);
    }

    private static void AssertSame(UserProfile a, UserProfile b)
    {
        foreach (var prop in typeof(UserProfile).GetProperties())
            Assert.Equal(prop.GetValue(a), prop.GetValue(b));
    }

    [Fact]
    public void PresetsFileIsInvariantAndAtomic()
    {
        string path = Path.Combine(_dir, "userprofiles.txt");
        var saved = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            new FilePresetStore(path).Save(Sample());
            Assert.Contains("6.5", File.ReadAllLines(path));
            var back = new FilePresetStore(path).Load();
            Assert.Equal(6.5m, back[1].LockedHP);
        }
        finally { Thread.CurrentThread.CurrentCulture = saved; }
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Profile 1\nTrue\n")]                       // truncated
    public void BrokenPresetFilesFallBackToDefaults(string content)
    {
        string path = Path.Combine(_dir, "userprofiles.txt");
        File.WriteAllText(path, content);
        var profiles = new FilePresetStore(path).Load();
        Assert.Equal(new[] { "Profile 1", "Profile 2", "Profile 3", "Profile 4" }, profiles.Select(p => p.Name).ToArray());
    }

    [Fact]
    public void GarbageValuesFallBackToDefaultsForTheWholeFile()
    {
        string path = Path.Combine(_dir, "userprofiles.txt");
        new FilePresetStore(path).Save(Sample());
        string[] lines = File.ReadAllLines(path);
        lines[5] = "not a number";
        File.WriteAllLines(path, lines);
        Assert.Equal("Profile 2", new FilePresetStore(path).Load()[1].Name); // the whole file is rejected, like the original
    }

    [Fact]
    public void MissingPresetFileGivesDefaults_AndSaveCreatesTheDirectory()
    {
        string path = Path.Combine(_dir, "nested", "dir", "userprofiles.txt");
        var store = new FilePresetStore(path);
        Assert.Equal("Profile 3", store.Load()[2].Name);
        store.Save(UserProfile.CreateDefaults());
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void SaveRejectsWrongProfileCount()
    {
        Assert.Throws<ArgumentException>(() => new FilePresetStore(Path.Combine(_dir, "x")).Save(new[] { new UserProfile() }));
    }

    [Fact]
    public void NamesWithNewlinesCannotCorruptTheLineFormat()
    {
        string path = Path.Combine(_dir, "userprofiles.txt");
        var p = UserProfile.CreateDefaults();
        p[0].Name = "bad\r\nname";
        var store = new FilePresetStore(path);
        store.Save(p);
        Assert.Equal(68, File.ReadAllLines(path).Length);
        Assert.Equal("bad  name", store.Load()[0].Name);
    }

    // ---- settings ---------------------------------------------------------------------------------------------------

    [Fact]
    public void SettingsRoundTrip()
    {
        var store = new FileSettingsStore(Path.Combine(_dir, "settings.txt"));
        var s = new AppSettings
        {
            SongsFolder = @"C:\osu!\Songs 日本", NoSpinners = true, ChangePitch = true, HighQualityMp3s = true, HighARODMessageShown = true,
            HPLockedState = true, CSLockedState = true, ARLockedState = true, ODLockedState = true, BpmLockedState = true,
            LockedHPSetting = 6.5m, LockedCSSetting = 3.5m, LockedARSetting = 10.5m, LockedODSetting = 7.5m, LockedBpmSetting = 222m, BpmRate = 1.25m,
            Hotkeys = new HotkeyBindings { CreateMap = 0x43, Profile1 = 0x51, Profile2 = 0x57, Profile3 = 0x45, Profile4 = 0x52 },
        };
        store.Save(s);
        var back = store.Load();
        Assert.Equal(s.SongsFolder, back.SongsFolder);
        Assert.True(back.NoSpinners && back.ChangePitch && back.HighQualityMp3s && back.HighARODMessageShown);
        Assert.True(back.HPLockedState && back.CSLockedState && back.ARLockedState && back.ODLockedState && back.BpmLockedState);
        Assert.Equal(6.5m, back.LockedHPSetting); Assert.Equal(3.5m, back.LockedCSSetting);
        Assert.Equal(10.5m, back.LockedARSetting); Assert.Equal(7.5m, back.LockedODSetting);
        Assert.Equal(222m, back.LockedBpmSetting); Assert.Equal(1.25m, back.BpmRate);
        Assert.Equal(new[] { 0x43, 0x51, 0x57, 0x45, 0x52 }, back.Hotkeys.ToArray());
    }

    [Fact]
    public void MissingSettingsFileGivesDefaults()
    {
        var s = new FileSettingsStore(Path.Combine(_dir, "none.txt")).Load();
        Assert.Equal("", s.SongsFolder);
        Assert.Equal(new[] { 0x58, 0x41, 0x53, 0x44, 0x46 }, s.Hotkeys.ToArray());
        Assert.Equal(200m, s.LockedBpmSetting);
        Assert.Equal(1m, s.BpmRate);
    }

    [Fact]
    public void BadSettingsValuesOnlyAffectTheirOwnKey()
    {
        string path = Path.Combine(_dir, "settings.txt");
        File.WriteAllText(path, "LockedHPSetting: oops\nLockedCSSetting: 2.5\nNoSpinners: maybe\nChangePitch: True\nHotkeyCreateMap: 9999\nUnknownKey: 1\nno colon here\n");
        var s = new FileSettingsStore(path).Load();
        Assert.Equal(4m, s.LockedHPSetting);       // default
        Assert.Equal(2.5m, s.LockedCSSetting);
        Assert.False(s.NoSpinners);
        Assert.True(s.ChangePitch);
        Assert.Equal(0x58, s.Hotkeys.CreateMap);  // out of range => default
    }

    [Fact]
    public void SettingsAreInvariantUnderCommaCultures()
    {
        string path = Path.Combine(_dir, "settings.txt");
        var saved = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("fr-FR");
            var store = new FileSettingsStore(path);
            store.Save(new AppSettings { LockedHPSetting = 6.5m, BpmRate = 1.1m });
            Assert.Contains("LockedHPSetting: 6.5", File.ReadAllText(path));
            Assert.Equal(1.1m, store.Load().BpmRate);
        }
        finally { Thread.CurrentThread.CurrentCulture = saved; }
    }

    // ---- paths ------------------------------------------------------------------------------------------------------

    [Fact]
    public void PrepareCopiesALegacyPresetFileOnlyOnce()
    {
        string legacyDir = Path.Combine(_dir, "exe");
        Directory.CreateDirectory(legacyDir);
        File.WriteAllText(Path.Combine(legacyDir, AppPaths.PresetFileName), "legacy");
        var paths = new AppPaths(Path.Combine(_dir, "data"));
        paths.Prepare(legacyDir);
        Assert.Equal("legacy", File.ReadAllText(paths.PresetFile));
        File.WriteAllText(paths.PresetFile, "newer");
        paths.Prepare(legacyDir);
        Assert.Equal("newer", File.ReadAllText(paths.PresetFile));
        Assert.Equal(Path.Combine(_dir, "data", "settings.txt"), paths.SettingsFile);
    }
}
