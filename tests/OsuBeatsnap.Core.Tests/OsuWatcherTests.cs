using System;
using System.Collections.Generic;
using System.IO;
using OsuBeatsnap.Core.Detection;
using OsuBeatsnap.Core.Hotkeys;
using OsuBeatsnap.Core.Models;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class OsuWatcherTests : IDisposable
{
    private readonly string _songs = TestMaps.TempDir();
    private DateTime _now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    public void Dispose()
    {
        try { Directory.Delete(_songs, true); } catch (IOException) { }
    }

    private sealed class FakeProbe : IOsuProbe
    {
        public OsuProcessInfo? Process;
        public OsuMemorySample? Sample;
        public Exception? ThrowOnRead, ThrowOnFind;
        public int Reads, Finds;
        public OsuProcessInfo? FindProcess() { Finds++; if (ThrowOnFind != null) throw ThrowOnFind; return Process; }
        public OsuMemorySample? ReadMemory() { Reads++; if (ThrowOnRead != null) throw ThrowOnRead; return Sample; }
    }

    private (OsuWatcher w, FakeProbe p, List<string> log) Create(string? songsFolder = null)
    {
        var probe = new FakeProbe();
        string folder = songsFolder ?? _songs;
        var w = new OsuWatcher(probe, () => folder, () => _now);
        var log = new List<string>();
        w.ExecutableDetected += e => log.Add("exe:" + e);
        w.RunningChanged += r => log.Add("running:" + r);
        w.MapSelectScreenChanged += m => log.Add("select:" + m);
        w.BeatmapSelected += path => log.Add("map:" + Path.GetFileName(path));
        return (w, probe, log);
    }

    private void Advance(OsuWatcher w, TimeSpan by, int steps = 1)
    {
        for (int i = 0; i < steps; i++) { _now += by; w.Poll(); }
    }

    private void MapFile(string folder, string file)
    {
        Directory.CreateDirectory(Path.Combine(_songs, folder));
        File.WriteAllText(Path.Combine(_songs, folder, file), "x");
    }

    private void LoadedGame(OsuWatcher w, FakeProbe p)
    {
        p.Process = new OsuProcessInfo(1, @"C:\osu!\osu!.exe");
        _now += OsuWatcher.ProcessCheckInterval + TimeSpan.FromMilliseconds(1);   // let the rate limited process check run
        w.Poll();
        _now += OsuWatcher.StartupGrace + TimeSpan.FromMilliseconds(1);
        w.Poll();
    }

    [Fact]
    public void ProcessAppearingRaisesRunningAndExecutableOnce_ButMemoryWaitsForTheGracePeriod()
    {
        var (w, p, log) = Create();
        p.Process = new OsuProcessInfo(1, @"C:\osu!\osu!.exe");
        p.Sample = new OsuMemorySample(true, "1 A - B", "a.osu");
        MapFile("1 A - B", "a.osu");

        w.Poll();
        Assert.Equal(new[] { "running:True", @"exe:C:\osu!\osu!.exe" }, log.ToArray());
        Assert.False(w.GameLoaded);
        Assert.Equal(0, p.Reads);

        Advance(w, TimeSpan.FromSeconds(4));
        Assert.False(w.GameLoaded);
        Assert.Equal(0, p.Reads);

        Advance(w, TimeSpan.FromSeconds(1.5));
        Assert.True(w.GameLoaded);
        Assert.Contains("map:a.osu", log);
        Assert.Single(log.FindAll(x => x == "running:True"));
    }

    [Fact]
    public void SelectingMapsRaisesOnlyOnChange_AndFolderCountsToo()
    {
        var (w, p, log) = Create();
        LoadedGame(w, p);
        MapFile("1 A - B", "a.osu"); MapFile("1 A - B", "b.osu"); MapFile("2 C - D", "a.osu");

        p.Sample = new OsuMemorySample(true, "1 A - B", "a.osu");
        w.Poll(); w.Poll(); w.Poll();
        p.Sample = new OsuMemorySample(true, "1 A - B", "b.osu");
        w.Poll();
        p.Sample = new OsuMemorySample(true, "2 C - D", "a.osu");   // same file name, other folder: must reload
        w.Poll();
        Assert.Equal(new[] { "map:a.osu", "map:b.osu", "map:a.osu" }, log.FindAll(x => x.StartsWith("map:")).ToArray());
    }

    [Fact]
    public void NoMapEventsOffTheSelectScreens_AndHotkeyHookFollowsTheScreen()
    {
        var (w, p, log) = Create();
        LoadedGame(w, p);
        MapFile("1 A - B", "a.osu");

        p.Sample = new OsuMemorySample(false, "1 A - B", "a.osu");   // e.g. playing
        w.Poll();
        Assert.DoesNotContain("map:a.osu", log);
        Assert.False(w.OnMapSelectScreen);

        p.Sample = new OsuMemorySample(true, "1 A - B", "a.osu");
        w.Poll();
        Assert.Contains("select:True", log);
        Assert.Contains("map:a.osu", log);

        p.Sample = new OsuMemorySample(false, "1 A - B", "a.osu");
        w.Poll();
        Assert.Contains("select:False", log);
    }

    [Fact]
    public void FilesThatDoNotExistOrNoSongsFolderAreIgnoredUntilTheyAppear()
    {
        var (w, p, log) = Create();
        LoadedGame(w, p);
        p.Sample = new OsuMemorySample(true, "ghost", "ghost.osu");
        w.Poll();
        Assert.DoesNotContain(log, x => x.StartsWith("map:"));
        MapFile("ghost", "ghost.osu");
        w.Poll();
        Assert.Contains("map:ghost.osu", log);

        var (w2, p2, log2) = Create(songsFolder: "");
        LoadedGame(w2, p2);
        p2.Sample = new OsuMemorySample(true, "ghost", "ghost.osu");
        w2.Poll();
        Assert.DoesNotContain(log2, x => x.StartsWith("map:"));
    }

    [Fact]
    public void BlankNamesAndIllegalCharactersFromMemoryAreIgnored()
    {
        var (w, p, log) = Create();
        LoadedGame(w, p);
        foreach (var sample in new[] { new OsuMemorySample(true, null, "a.osu"), new OsuMemorySample(true, "x", ""), new OsuMemorySample(true, "x|y", "a?.osu"), new OsuMemorySample(true, "x", "a\0.osu") })
        {
            p.Sample = sample;
            w.Poll();
        }
        Assert.DoesNotContain(log, x => x.StartsWith("map:"));
    }

    [Fact]
    public void ForgetCurrentBeatmapRepeatsTheLastSelection()
    {
        var (w, p, log) = Create();
        LoadedGame(w, p);
        MapFile("1 A - B", "a.osu");
        p.Sample = new OsuMemorySample(true, "1 A - B", "a.osu");
        w.Poll();
        w.ForgetCurrentBeatmap();
        w.Poll();
        Assert.Equal(2, log.FindAll(x => x == "map:a.osu").Count);
    }

    [Fact]
    public void BeatmapEventsCanBeSuspendedWhileGenerating()
    {
        var (w, p, log) = Create();
        LoadedGame(w, p);
        MapFile("1 A - B", "a.osu");
        p.Sample = new OsuMemorySample(true, "1 A - B", "a.osu");
        w.Poll(allowBeatmapEvents: false);
        Assert.DoesNotContain(log, x => x.StartsWith("map:"));
        w.Poll();
        Assert.Contains("map:a.osu", log);
    }

    [Fact]
    public void OsuClosingResetsEverythingAndReopeningReloads()
    {
        var (w, p, log) = Create();
        LoadedGame(w, p);
        MapFile("1 A - B", "a.osu");
        p.Sample = new OsuMemorySample(true, "1 A - B", "a.osu");
        w.Poll();

        p.Process = null;
        Advance(w, TimeSpan.FromSeconds(1));
        Assert.False(w.Running);
        Assert.False(w.GameLoaded);
        Assert.False(w.OnMapSelectScreen);
        Assert.Contains("running:False", log);
        Assert.Contains("select:False", log);

        int reads = p.Reads;
        Advance(w, TimeSpan.FromSeconds(1));
        Assert.Equal(reads, p.Reads);   // no memory reads without a process

        LoadedGame(w, p);
        Assert.Equal(2, log.FindAll(x => x == "map:a.osu").Count);
    }

    [Fact]
    public void ProcessChecksAreRateLimitedToEvery500Ms()
    {
        var (w, p, _) = Create();
        for (int i = 0; i < 25; i++) { _now += TimeSpan.FromMilliseconds(20); w.Poll(); }
        Assert.InRange(p.Finds, 1, 2);
    }

    [Fact]
    public void ProbeExceptionsAreSwallowedLikeAProcessThatJustExited()
    {
        var (w, p, log) = Create();
        p.ThrowOnFind = new System.ComponentModel.Win32Exception(5);
        Advance(w, TimeSpan.FromSeconds(1));
        Assert.False(w.Running);
        p.ThrowOnFind = null;
        LoadedGame(w, p);
        p.ThrowOnRead = new InvalidOperationException("process exited");
        w.Poll();
        p.ThrowOnRead = new UnauthorizedAccessException();
        w.Poll();
        Assert.True(w.GameLoaded);
    }

    [Fact]
    public void AccessDeniedExecutablePathIsReportedAsNull()
    {
        var (w, p, log) = Create();
        p.Process = new OsuProcessInfo(1, null);
        w.Poll();
        Assert.Contains("exe:", log);
    }

    // ---- songs folder resolver -------------------------------------------------------------------------------------

    [Fact]
    public void SongsFolderResolverPrefersTheConfiguredDirectory()
    {
        string install = Path.Combine(_songs, "osu!");
        Directory.CreateDirectory(Path.Combine(install, "Songs"));
        Directory.CreateDirectory(Path.Combine(install, "MySongs"));
        string exe = Path.Combine(install, "osu!.exe");
        Assert.Equal(Path.Combine(install, "Songs"), OsuSongsFolderResolver.Resolve(exe));

        File.WriteAllText(Path.Combine(install, "osu!.player.cfg"), "Foo = 1\r\nBeatmapDirectory = MySongs\r\n");
        Assert.Equal(Path.Combine(install, "MySongs"), OsuSongsFolderResolver.Resolve(exe));

        string elsewhere = Path.Combine(_songs, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        File.WriteAllText(Path.Combine(install, "osu!.player.cfg"), "BeatmapDirectory = " + elsewhere + "\r\n");
        Assert.Equal(elsewhere, OsuSongsFolderResolver.Resolve(exe));

        File.WriteAllText(Path.Combine(install, "osu!.player.cfg"), "BeatmapDirectory = DoesNotExist\r\n");
        Assert.Equal(Path.Combine(install, "Songs"), OsuSongsFolderResolver.Resolve(exe));
    }

    [Fact]
    public void SongsFolderResolverReturnsNullWhenNothingIsThere()
    {
        Assert.Null(OsuSongsFolderResolver.Resolve(null));
        Assert.Null(OsuSongsFolderResolver.Resolve(""));
        Assert.Null(OsuSongsFolderResolver.Resolve(Path.Combine(_songs, "nope", "osu!.exe")));
        Directory.CreateDirectory(Path.Combine(_songs, "bare"));
        Assert.Null(OsuSongsFolderResolver.Resolve(Path.Combine(_songs, "bare", "osu!.exe")));
    }
}

public class HotkeyMatcherTests
{
    private static readonly HotkeyBindings Defaults = new HotkeyBindings();
    private const int X = 0x58, A = 0x41, S = 0x53, D = 0x44, F = 0x46;

    [Fact]
    public void CtrlShiftX_CreatesTheMap()
    {
        var a = HotkeyMatcher.Match(X, ctrl: true, shift: true, alt: false, Defaults);
        Assert.Equal(new HotkeyAction(HotkeyActionKind.CreateMap, -1), a);
    }

    [Theory]
    [InlineData(A, 0)] [InlineData(S, 1)] [InlineData(D, 2)] [InlineData(F, 3)]
    public void AltShiftProfileKeyLoadsThatProfile(int key, int index)
        => Assert.Equal(new HotkeyAction(HotkeyActionKind.LoadProfileAndCreateMap, index), HotkeyMatcher.Match(key, false, true, true, Defaults));

    [Fact]
    public void RebindingCreateMapMovesTheTrigger()   // original: hardcoded X
    {
        var b = new HotkeyBindings { CreateMap = 0x43 };
        Assert.Null(HotkeyMatcher.Match(X, true, true, false, b));
        Assert.NotNull(HotkeyMatcher.Match(0x43, true, true, false, b));
    }

    [Fact]
    public void ModifierCombinationsMustBeExact()
    {
        Assert.Null(HotkeyMatcher.Match(X, true, false, false, Defaults));    // Ctrl+X
        Assert.Null(HotkeyMatcher.Match(X, false, true, false, Defaults));    // Shift+X
        Assert.Null(HotkeyMatcher.Match(X, true, true, true, Defaults));      // Ctrl+Alt+Shift+X
        Assert.Null(HotkeyMatcher.Match(A, true, true, false, Defaults));     // Ctrl+Shift+A is not a profile key
        Assert.Null(HotkeyMatcher.Match(A, true, true, true, Defaults));
        Assert.Null(HotkeyMatcher.Match(X, false, true, true, Defaults));     // Alt+Shift+X is not create map
        Assert.Null(HotkeyMatcher.Match(0x41 + 20, true, true, false, Defaults));
    }

    [Fact]
    public void CapsLockCannotInterfereBecauseModifiersAreSeparateInputs()
    {
        // 0x14 is VK_CAPITAL; the old code ORed it into the key code, turning X (0x58) into 0x5C and never matching.
        Assert.Equal(0x5C, 0x58 | 0x14);
        Assert.NotNull(HotkeyMatcher.Match(0x58, true, true, false, Defaults));
    }
}
