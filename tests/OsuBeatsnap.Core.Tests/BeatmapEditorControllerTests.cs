using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Difficulty;
using OsuBeatsnap.Core.Editor;
using OsuBeatsnap.Core.Models;
using OsuBeatsnap.Core.StarRating;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class BeatmapEditorControllerTests : IDisposable
{
    private readonly string _dir = TestMaps.TempDir();
    private readonly List<BeatmapEditorController> _controllers = new List<BeatmapEditorController>();

    public void Dispose()
    {
        foreach (var c in _controllers) c.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    // ---- fakes ------------------------------------------------------------------------------------------------------

    private sealed class FakeStars : IStarRatingCalculator
    {
        public int Calls;
        public readonly List<decimal> SeenBpms = new List<decimal>();
        public Func<BeatmapDocument, int, Task<StarRatingResult>>? Behaviour;

        public Task<StarRatingResult> CalculateAsync(BeatmapDocument beatmap, CancellationToken ct)
        {
            int n = Interlocked.Increment(ref Calls);
            lock (SeenBpms) SeenBpms.Add(beatmap.Bpm);
            if (Behaviour != null) return Behaviour(beatmap, n);
            return Task.FromResult(new StarRatingResult(beatmap.Bpm / 10m, 1m, 1m, true));
        }
    }

    private sealed class FakeExporter : IBeatmapExporter
    {
        public Func<BeatmapExportRequest, Task<BeatmapExportResult>> Behaviour = r => Task.FromResult(new BeatmapExportResult("x.osz", "x.osu", "a.mp3", false, false));
        public BeatmapExportRequest? Last;
        public Task<BeatmapExportResult> ExportAsync(BeatmapExportRequest request, CancellationToken ct) { Last = request; return Behaviour(request); }
    }

    private sealed class GatedParser : IBeatmapParser
    {
        private readonly OsuBeatmapParser _inner = new OsuBeatmapParser();
        public readonly List<string> Parsed = new List<string>();
        public readonly ManualResetEventSlim FirstStarted = new ManualResetEventSlim(false);
        public readonly ManualResetEventSlim Release = new ManualResetEventSlim(false);
        private int _first;

        public BeatmapDocument ParseFile(string path)
        {
            if (Interlocked.Exchange(ref _first, 1) == 0) { FirstStarted.Set(); Release.Wait(TimeSpan.FromSeconds(20)); }
            lock (Parsed) Parsed.Add(Path.GetFileName(path));
            return _inner.ParseFile(path);
        }

        public void WriteFile(BeatmapDocument doc, string path) => _inner.WriteFile(doc, path);
    }

    private BeatmapEditorController Create(FakeStars? stars = null, IBeatmapExporter? exporter = null, IBeatmapParser? parser = null)
    {
        var c = new BeatmapEditorController(parser ?? new OsuBeatmapParser(), stars ?? new FakeStars(), exporter);
        _controllers.Add(c);
        return c;
    }

    private BeatmapEditorController Ready(out FakeStars stars, string? text = null, string name = "map.osu", FakeExporter? exporter = null)
    {
        stars = new FakeStars();
        var c = Create(stars, exporter);
        c.LoadBeatmap(TestMaps.WriteMap(_dir, name, text ?? TestMaps.Standard()));
        Assert.Equal(EditorState.Ready, c.State);
        return c;
    }

    private static Task Settle(BeatmapEditorController c) => c.RequestDiffCalc();

    private static decimal D(string s) => decimal.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    // ---- loading ----------------------------------------------------------------------------------------------------

    [Fact]
    public void ValidMapLoadsIntoReadyState()
    {
        var c = Ready(out _);
        var s = c.Snapshot;
        Assert.Equal(EditorState.Ready, s.State);
        Assert.Equal("Some Artist", s.Artist);
        Assert.Equal("Test Song: Remix?", s.Title);
        Assert.Equal("Insane", s.Difficulty);
        Assert.Equal(GameMode.Osu, s.Mode);
        Assert.Equal(5m, s.HP); Assert.Equal(4m, s.CS); Assert.Equal(9m, s.AR); Assert.Equal(8m, s.OD);
        Assert.Equal(150m, s.OldBpm); Assert.Equal(120m, s.OldMinBpm); Assert.Equal(150m, s.OldMaxBpm);
        Assert.Equal(1m, s.BpmRate);
        Assert.True(s.ScaleAR); Assert.True(s.ScaleOD);
        Assert.False(s.NewMapIsDifferent);
    }

    [Fact]
    public void MissingFileGivesErrorLoadingBeatmap()
    {
        var c = Create();
        c.LoadBeatmap(Path.Combine(_dir, "nope.osu"));
        Assert.Equal(EditorState.NotReady, c.State);
        Assert.Equal(BadBeatmapReason.ErrorLoadingBeatmap, c.BadReason);
        Assert.Null(c.OriginalBeatmap);
    }

    [Fact]
    public void CorruptFileGivesErrorLoadingBeatmap_AndPreviousMapIsDropped()
    {
        var c = Ready(out _);
        c.LoadBeatmap(TestMaps.WriteMap(_dir, "bad.osu", "osu file format v14\n[HitObjects]\n1,2\n"));
        Assert.Equal(EditorState.NotReady, c.State);
        Assert.Equal(BadBeatmapReason.ErrorLoadingBeatmap, c.BadReason);
        Assert.Null(c.NewBeatmap);
    }

    [Fact]
    public void EmptyMapShowsBannerButStaysNotReady()
    {
        var c = Create();
        c.LoadBeatmap(TestMaps.WriteMap(_dir, "empty.osu", TestMaps.EmptyMap));
        Assert.Equal(EditorState.NotReady, c.State);
        Assert.Equal(BadBeatmapReason.EmptyMap, c.BadReason);
        var s = c.Snapshot;
        Assert.Equal("Empty", s.Title);
        Assert.Equal("None", s.Difficulty);
        c.SetHP(9m); // must be a no-op, not a crash
        Assert.Null(c.NewBeatmap);
    }

    [Fact]
    public void MapWithoutUninheritedTimingPointIsAnError()
    {
        string text = TestMaps.Standard().Replace("1000,500,4,2,0,60,1,0", "1000,-50,4,2,0,60,0,0").Replace("10000,400,4,2,0,60,1,1", "10000,-60,4,2,0,60,0,1");
        var c = Create();
        c.LoadBeatmap(TestMaps.WriteMap(_dir, "nored.osu", text));
        Assert.Equal(EditorState.NotReady, c.State);
        Assert.Equal(BadBeatmapReason.ErrorLoadingBeatmap, c.BadReason);
    }

    [Fact]
    public void ClearBeatmapReturnsToNoBeatmapLoaded()
    {
        var c = Ready(out _);
        c.ClearBeatmap();
        Assert.Equal(EditorState.NotReady, c.State);
        Assert.Equal(BadBeatmapReason.NoBeatmapLoaded, c.BadReason);
        Assert.Null(c.Snapshot.Title);
    }

    [Fact]
    public async Task RapidLoadRequestsOnlyApplyTheNewest()
    {
        string a = TestMaps.WriteMap(_dir, "a.osu", TestMaps.Standard(version: "A"));
        string b = TestMaps.WriteMap(_dir, "b.osu", TestMaps.Standard(version: "B"));
        string cpath = TestMaps.WriteMap(_dir, "c.osu", TestMaps.Standard(version: "C"));
        var parser = new GatedParser();
        var ctrl = Create(parser: parser);
        var versions = new List<string?>();
        ctrl.BeatmapSwitched += () => versions.Add(ctrl.OriginalBeatmap?.Version);

        Task t = ctrl.RequestBeatmapLoad(a);
        Assert.True(parser.FirstStarted.Wait(TimeSpan.FromSeconds(10)));
        _ = ctrl.RequestBeatmapLoad(b);
        Task t2 = ctrl.RequestBeatmapLoad(cpath);
        parser.Release.Set();
        await t2;
        await t;

        Assert.Equal(new[] { "C" }, versions.ToArray());
        Assert.Equal("C", ctrl.OriginalBeatmap!.Version);
        Assert.DoesNotContain("b.osu", parser.Parsed); // coalesced away before it was ever parsed
    }

    // ---- osubeatsnap-generated maps resolve to their source ----------------------------------------------------------

    [Fact]
    public void GeneratedMapResolvesToItsOriginalByBeatmapId()
    {
        TestMaps.WriteMap(_dir, "original.osu", TestMaps.Standard());
        string gen = TestMaps.WriteMap(_dir, "generated.osu", TestMaps.Standard(version: "Insane 1.1x (165bpm)", tags: "tag1 tag2 osubeatsnap"));
        var c = Create();
        c.LoadBeatmap(gen);
        Assert.Equal(EditorState.Ready, c.State);
        Assert.Equal("Insane", c.OriginalBeatmap!.Version);
        Assert.Equal("Insane", c.Snapshot.Difficulty);
    }

    [Fact]
    public void GeneratedMapWithBeatmapIdZeroResolvesByVersionPrefix()
    {
        TestMaps.WriteMap(_dir, "easy.osu", TestMaps.Standard(version: "Easy", beatmapId: 0));
        TestMaps.WriteMap(_dir, "original.osu", TestMaps.Standard(beatmapId: 0));
        string gen = TestMaps.WriteMap(_dir, "generated.osu", TestMaps.Standard(version: "Insane 1.1x (165bpm)", beatmapId: 0, tags: "osubeatsnap"));
        var c = Create();
        c.LoadBeatmap(gen);
        Assert.Equal("Insane", c.OriginalBeatmap!.Version);
    }

    [Fact]
    public void GeneratedMapWithoutAnOriginalIsUsedAsIs()
    {
        TestMaps.WriteMap(_dir, "other.osu", TestMaps.Standard(version: "Other", beatmapId: 999));
        string gen = TestMaps.WriteMap(_dir, "generated.osu", TestMaps.Standard(version: "Insane 1.1x (165bpm)", tags: "tag1 osubeatsnap"));
        var c = Create();
        c.LoadBeatmap(gen);
        Assert.Equal(EditorState.Ready, c.State);
        Assert.Equal("Insane 1.1x (165bpm)", c.OriginalBeatmap!.Version);
    }

    [Fact]
    public void GeneratedMapDoesNotResolveToAnotherGeneratedMap()
    {
        TestMaps.WriteMap(_dir, "gen2.osu", TestMaps.Standard(version: "Insane 1.2x (180bpm)", tags: "osubeatsnap"));
        string gen = TestMaps.WriteMap(_dir, "gen1.osu", TestMaps.Standard(version: "Insane 1.1x (165bpm)", tags: "osubeatsnap"));
        var c = Create();
        c.LoadBeatmap(gen);
        Assert.Equal("Insane 1.1x (165bpm)", c.OriginalBeatmap!.Version);
    }

    // ---- rate / BPM -------------------------------------------------------------------------------------------------

    [Fact]
    public void RateScalesArOdAndBpm()
    {
        var c = Ready(out _);
        Assert.True(c.ApplyBpmMultiplier(1.1m));
        Assert.Equal(1.1m, c.BpmRate);
        Assert.Equal(165m, c.NewBeatmap!.Bpm);
        Assert.Equal(DifficultyMath.CalculateMultipliedAR(9m, 1.1m), c.NewBeatmap.ApproachRate);
        Assert.Equal(DifficultyMath.CalculateMultipliedOD(8m, 1.1m), c.NewBeatmap.OverallDifficulty);
        Assert.Equal(9m, c.OriginalBeatmap!.ApproachRate); // original is immutable
        Assert.True(c.Snapshot.NewMapIsDifferent);
        Assert.Equal(165m, c.Snapshot.NewBpm);
    }

    [Fact]
    public void RateBelowMinimumIsRejectedAndKeepsPreviousRate()
    {
        var c = Ready(out _);
        c.ApplyBpmMultiplier(1.5m);
        Assert.False(c.ApplyBpmMultiplier(0.05m));
        Assert.False(c.ApplyBpmMultiplier(0m));
        Assert.False(c.ApplyBpmMultiplier(-2m));
        Assert.Equal(1.5m, c.BpmRate);
        Assert.Equal(225m, c.NewBeatmap!.Bpm);
    }

    [Fact]
    public void RateAboveMaximumIsClamped()
    {
        var c = Ready(out _);
        Assert.True(c.ApplyBpmMultiplier(9m));
        Assert.Equal(5m, c.BpmRate);
        Assert.Equal(750m, c.NewBeatmap!.Bpm);
    }

    [Fact]
    public void RepeatedRateChangesNeverDriftFromTheOriginal()
    {
        var c = Ready(out _);
        c.ApplyBpmMultiplier(1.37m);
        c.ApplyBpmMultiplier(0.83m);
        c.ApplyBpmMultiplier(1m);
        var fresh = TestMaps.Parse(TestMaps.Standard());
        Assert.Equal(new OsuBeatmapParser().Serialize(fresh), new OsuBeatmapParser().Serialize(c.NewBeatmap!));
    }

    [Theory]
    [InlineData(300, "2")]
    [InlineData(165, "1.1")]
    [InlineData(75, "0.5")]
    [InlineData(10, "0.1")]        // below 0.1x clamps up
    [InlineData(5000, "5")]        // above 5x clamps down
    public void SettingNewBpmDerivesTheRate(int bpm, string expectedRate)
    {
        var c = Ready(out _);
        Assert.True(c.SetBpm(bpm));
        Assert.Equal(D(expectedRate), c.BpmRate);
    }

    [Fact]
    public void NonPositiveBpmIsRejected()
    {
        var c = Ready(out _);
        c.ApplyBpmMultiplier(1.2m);
        Assert.False(c.SetBpm(0));
        Assert.False(c.SetBpm(-5));
        Assert.Equal(1.2m, c.BpmRate);
    }

    // ---- sliders and locks ------------------------------------------------------------------------------------------

    [Fact]
    public void SettingArOrOdDisablesTheirScaleFlag_AndCsClearsHardRock()
    {
        var c = Ready(out _);
        c.SetHardRockCircleSize(true);
        c.SetAR(9.7m);
        Assert.False(c.ScaleAR);
        c.ApplyBpmMultiplier(1.5m);
        Assert.Equal(9.7m, c.NewBeatmap!.ApproachRate); // manual AR is not rescaled
        c.SetOD(6m);
        Assert.False(c.ScaleOD);
        Assert.False(c.ForceHardrockCirclesize);        // OD edit cancels HR circle size
        c.SetHardRockCircleSize(true);
        c.SetCS(3m);
        Assert.False(c.ForceHardrockCirclesize);
        Assert.Equal(3m, c.NewBeatmap.CircleSize);
    }

    [Fact]
    public void HpLockKeepsItsValueAcrossMapsAndUnlockRestoresTheOriginal()
    {
        var c = Ready(out _);
        c.SetHP(6.5m);
        c.ToggleHpLock(true);
        Assert.Equal(6.5m, c.LockedHP);
        c.LoadBeatmap(TestMaps.WriteMap(_dir, "other.osu", TestMaps.Standard(version: "Other")));
        Assert.Equal(6.5m, c.NewBeatmap!.HPDrainRate);
        Assert.True(c.HpIsLocked);
        c.ToggleHpLock(false);
        Assert.Equal(5m, c.NewBeatmap.HPDrainRate);
    }

    [Fact]
    public void CsLockAndHardRockAreMutuallyExclusive()
    {
        var c = Ready(out _);
        c.SetHardRockCircleSize(true);
        Assert.Equal(5.2m, c.NewBeatmap!.CircleSize);
        c.ToggleCsLock(true);
        Assert.False(c.ForceHardrockCirclesize);
        Assert.True(c.CsIsLocked);
        c.SetHardRockCircleSize(true);
        Assert.False(c.CsIsLocked);
        Assert.Equal(5.2m, c.NewBeatmap.CircleSize);
        c.SetHardRockCircleSize(false);
        Assert.Equal(4m, c.NewBeatmap.CircleSize);
    }

    [Fact]
    public async Task UnlockingCsRecalculatesStars()
    {
        var c = Ready(out var stars);
        c.SetCS(5m);
        c.ToggleCsLock(true);
        await Settle(c);
        int before = stars.Calls;
        c.ToggleCsLock(false);
        await Settle(c);
        Assert.True(stars.Calls > before);
        Assert.Equal(4m, c.NewBeatmap!.CircleSize);
    }

    [Fact]
    public void HardRockWithRateAppliesTheDocumentedOdQuirk()
    {
        var c = Ready(out _);
        c.SetHardRockCircleSize(true);
        c.ApplyBpmMultiplier(1.1m);
        decimal scaled = DifficultyMath.CalculateMultipliedOD(8m, 1.1m);
        Assert.Equal(Math.Min(10m, scaled * 1.4m), c.NewBeatmap!.OverallDifficulty);
    }

    [Fact]
    public void ArLockHoldsTheValueAndUnlockReturnsToScaling()
    {
        var c = Ready(out _);
        c.ApplyBpmMultiplier(1.5m);
        decimal scaled = c.NewBeatmap!.ApproachRate;
        c.ToggleArLock(true);
        Assert.False(c.ScaleAR);
        Assert.Equal(scaled, c.LockedAR);
        c.ApplyBpmMultiplier(1.1m);
        Assert.Equal(scaled, c.NewBeatmap.ApproachRate);
        c.ToggleArLock(false);
        Assert.True(c.ScaleAR);
        Assert.False(c.ArIsLocked);
        Assert.Equal(DifficultyMath.CalculateMultipliedAR(9m, 1.1m), c.NewBeatmap.ApproachRate);
    }

    [Fact]
    public void OdLockHoldsTheValueAndUnlockReturnsToScaling()
    {
        var c = Ready(out _);
        c.ApplyBpmMultiplier(1.5m);
        decimal scaled = c.NewBeatmap!.OverallDifficulty;
        c.ToggleOdLock(true);
        Assert.False(c.ScaleOD);
        c.ApplyBpmMultiplier(1.1m);
        Assert.Equal(scaled, c.NewBeatmap.OverallDifficulty);
        c.ToggleOdLock(false);
        Assert.True(c.ScaleOD);
        Assert.Equal(DifficultyMath.CalculateMultipliedOD(8m, 1.1m), c.NewBeatmap.OverallDifficulty);
    }

    [Fact]
    public void ScaleTogglesRecomputeFromTheOriginalAndDropTheLock()
    {
        var c = Ready(out _);
        c.ApplyBpmMultiplier(1.5m);
        c.SetAR(5m);
        c.ToggleArLock(true);
        c.SetScaleAR(true);
        Assert.False(c.ArIsLocked);
        Assert.Equal(DifficultyMath.CalculateMultipliedAR(9m, 1.5m), c.NewBeatmap!.ApproachRate);
        c.SetOD(3m);
        c.SetScaleOD(true);
        Assert.Equal(DifficultyMath.CalculateMultipliedOD(8m, 1.5m), c.NewBeatmap.OverallDifficulty);
    }

    [Fact]
    public void BpmLockReappliesOnNextMapAndUnlockKeepsTheRate()
    {
        var c = Ready(out _);
        c.SetBpm(165);
        c.ToggleBpmLock(true);
        Assert.Equal(165, c.LockedBpm);
        c.LoadBeatmap(TestMaps.WriteMap(_dir, "other.osu", TestMaps.Standard(version: "Other")));
        Assert.Equal(1.1m, c.BpmRate);
        Assert.Equal(165m, c.NewBeatmap!.Bpm);
        c.ToggleBpmLock(false);
        Assert.Equal(1.1m, c.BpmRate);
    }

    [Fact]
    public void UnlockedBpmRatePersistsAcrossNewMaps()
    {
        var c = Ready(out _);
        c.ApplyBpmMultiplier(1.4m);
        c.LoadBeatmap(TestMaps.WriteMap(_dir, "other.osu", TestMaps.Standard(version: "Other")));
        Assert.Equal(1.4m, c.BpmRate);
        Assert.Equal(210m, c.NewBeatmap!.Bpm);
    }

    [Fact]
    public void LoadPrecedence_LocksOverrideScalingAndHardRockOverridesCsLock()
    {
        var c = Create();
        var s = new AppSettings { ARLockedState = true, LockedARSetting = 7m, CSLockedState = true, LockedCSSetting = 6m, HPLockedState = true, LockedHPSetting = 2m, BpmLockedState = true, LockedBpmSetting = 300m };
        c.ApplySettings(s);
        c.LoadBeatmap(TestMaps.WriteMap(_dir, "map.osu", TestMaps.Standard()));
        Assert.Equal(2m, c.NewBeatmap!.HPDrainRate);
        Assert.Equal(6m, c.NewBeatmap.CircleSize);
        Assert.Equal(7m, c.NewBeatmap.ApproachRate);
        Assert.Equal(2m, c.BpmRate);
        Assert.Equal(DifficultyMath.CalculateMultipliedOD(8m, 2m), c.NewBeatmap.OverallDifficulty);
    }

    [Fact]
    public void ResetRestoresEverythingExceptOutputOptions()
    {
        var c = Ready(out _);
        c.SetHP(7m); c.ToggleHpLock(true);
        c.SetCS(5m); c.ToggleCsLock(true);
        c.SetAR(10m); c.ToggleArLock(true);
        c.SetOD(7m); c.ToggleOdLock(true);
        c.ApplyBpmMultiplier(1.3m); c.ToggleBpmLock(true);
        c.SetHardRockCircleSize(true);
        c.SetNoSpinners(true); c.SetChangePitch(true); c.SetHighQualityMp3s(true);
        c.Reset();
        Assert.False(c.HpIsLocked || c.CsIsLocked || c.ArIsLocked || c.OdIsLocked || c.BpmIsLocked || c.ForceHardrockCirclesize);
        Assert.True(c.ScaleAR && c.ScaleOD);
        Assert.Equal(1m, c.BpmRate);
        Assert.Equal(new OsuBeatmapParser().Serialize(c.OriginalBeatmap!), new OsuBeatmapParser().Serialize(c.NewBeatmap!));
        Assert.True(c.NoSpinners && c.ChangePitch && c.HighQualityMp3s);
        Assert.True(c.NewMapIsDifferent());      // only because No Spinners is still on and the map has a spinner
        c.SetNoSpinners(false);
        Assert.False(c.NewMapIsDifferent());
    }

    [Fact]
    public void MutatorsAreNoOpsWhenNotReady()
    {
        var c = Create();
        c.SetHP(1m); c.SetCS(1m); c.SetAR(1m); c.SetOD(1m);
        c.ToggleHpLock(true); c.ToggleCsLock(true); c.ToggleArLock(true); c.ToggleOdLock(true); c.ToggleBpmLock(true);
        c.SetHardRockCircleSize(true); c.SetScaleAR(false); c.SetScaleOD(false); c.Reset(); c.SaveProfile(0); c.LoadProfile(0);
        Assert.False(c.ApplyBpmMultiplier(1.5m));
        Assert.False(c.SetBpm(200));
        Assert.False(c.HpIsLocked || c.CsIsLocked || c.ArIsLocked || c.OdIsLocked || c.BpmIsLocked || c.ForceHardrockCirclesize);
        Assert.True(c.ScaleAR && c.ScaleOD);
        Assert.False(c.NewMapIsDifferent());
    }

    [Fact]
    public void ManiaDoesNotRescaleArWhenTogglingScaleAr()
    {
        var c = Ready(out _, TestMaps.Mania, "mania.osu");
        Assert.True(c.Snapshot.IsNonStandardForCsAr);
        decimal ar = c.NewBeatmap!.ApproachRate;
        c.SetScaleAR(false);
        c.SetScaleAR(true);
        Assert.Equal(ar, c.NewBeatmap.ApproachRate);
    }

    // ---- NewMapIsDifferent -----------------------------------------------------------------------------------------

    [Fact]
    public void NewMapIsDifferent_ReflectsEveryExportRelevantChange()
    {
        var c = Ready(out _);
        Assert.False(c.NewMapIsDifferent());
        c.SetHP(5.1m);
        Assert.True(c.NewMapIsDifferent());
        c.SetHP(5m);
        Assert.False(c.NewMapIsDifferent());
        c.SetNoSpinners(true);             // the fixture contains a spinner
        Assert.True(c.NewMapIsDifferent());
        c.SetNoSpinners(false);
        c.ApplyBpmMultiplier(1.0005m);     // within the 0.001 epsilon
        Assert.Equal(c.NewBeatmap!.ApproachRate != c.OriginalBeatmap!.ApproachRate || c.NewBeatmap.OverallDifficulty != c.OriginalBeatmap.OverallDifficulty, c.NewMapIsDifferent());
    }

    [Fact]
    public void NoSpinnersAloneIsNotADifferenceWhenTheMapHasNone()
    {
        string noSpinner = TestMaps.Standard().Replace("256,192,3000,12,0,6000,0:0:0:0:\r\n", "").Replace("256,192,3000,12,0,6000,0:0:0:0:\n", "");
        var c = Ready(out _, noSpinner, "nospin.osu");
        Assert.DoesNotContain(c.OriginalBeatmap!.Original.HitObjects, h => h.IsSpinner);
        c.SetNoSpinners(true);
        Assert.False(c.NewMapIsDifferent());
    }

    // ---- presets ----------------------------------------------------------------------------------------------------

    [Fact]
    public void SavingAndLoadingAProfileRoundTripsTheEditorState()
    {
        var c = Ready(out _);
        c.SetHP(6m);
        c.SetCS(5m);
        c.ApplyBpmMultiplier(1.1m);
        c.SetChangePitch(true);
        c.SaveProfile(0);
        var p = c.UserProfiles[0];
        Assert.True(p.HpIsLocked);                    // differs from the original => saved as locked
        Assert.Equal(6m, p.LockedHP);
        Assert.True(p.CsIsLocked);
        Assert.Equal(5m, p.LockedCS);
        Assert.True(p.ScaleAR); Assert.False(p.ArIsLocked);
        Assert.True(p.ScaleOD); Assert.False(p.OdIsLocked);
        Assert.Equal(1.1m, p.BpmMultiplier);
        Assert.False(p.BpmIsLocked);
        Assert.Equal(165, p.LockedBpm);
        Assert.True(p.ChangePitch);

        c.Reset();
        c.SetChangePitch(false);
        c.LoadProfile(0);
        Assert.Equal(6m, c.NewBeatmap!.HPDrainRate);
        Assert.Equal(5m, c.NewBeatmap.CircleSize);
        Assert.True(c.HpIsLocked && c.CsIsLocked);
        Assert.Equal(1.1m, c.BpmRate);
        Assert.Equal(DifficultyMath.CalculateMultipliedAR(9m, 1.1m), c.NewBeatmap.ApproachRate);
        Assert.True(c.ChangePitch);
    }

    [Fact]
    public void ManualArIsSavedAsLockedOnlyWhenItDiffersFromTheOriginal()
    {
        var c = Ready(out _);
        c.SetAR(9.7m);
        c.SaveProfile(1);
        Assert.False(c.UserProfiles[1].ScaleAR);
        Assert.True(c.UserProfiles[1].ArIsLocked);
        Assert.Equal(9.7m, c.UserProfiles[1].LockedAR);

        c.SetAR(9m);                                   // equal to the original again, scaling still off
        c.SaveProfile(2);
        Assert.False(c.UserProfiles[2].ScaleAR);
        Assert.False(c.UserProfiles[2].ArIsLocked);

        c.Reset();
        c.LoadProfile(1);
        Assert.True(c.ArIsLocked);
        Assert.Equal(9.7m, c.NewBeatmap!.ApproachRate);
    }

    [Fact]
    public void LoadedProfileWithBpmLockPinsTheBpm()
    {
        var c = Ready(out _);
        c.SetBpm(180);
        c.ToggleBpmLock(true);
        c.SaveProfile(3);
        Assert.True(c.UserProfiles[3].BpmIsLocked);
        Assert.Equal(180, c.UserProfiles[3].LockedBpm);
        c.Reset();
        c.LoadProfile(3);
        Assert.True(c.BpmIsLocked);
        Assert.Equal(180m, c.NewBeatmap!.Bpm);
    }

    [Fact]
    public void ProfileIndexOutOfRangeIsIgnored()
    {
        var c = Ready(out _);
        c.SaveProfile(-1); c.SaveProfile(4); c.LoadProfile(-1); c.LoadProfile(9); c.RenameProfile(7, "x");
        Assert.Equal(4, c.UserProfiles.Length);
        Assert.Equal("Profile 1", c.UserProfiles[0].Name);
    }

    [Fact]
    public void RenameTrimsIgnoresBlankAndRaisesProfilesChanged()
    {
        var c = Create();
        int raised = 0;
        c.ProfilesChanged += () => raised++;
        c.RenameProfile(2, "  Farm  ");
        Assert.Equal("Farm", c.UserProfiles[2].Name);
        Assert.Equal("Farm", c.Snapshot.ProfileNames[2]);
        c.RenameProfile(2, "   ");
        c.RenameProfile(2, "");
        Assert.Equal("Farm", c.UserProfiles[2].Name);
        Assert.Equal(1, raised);
    }

    [Fact]
    public void SetProfilesRejectsWrongSizesAndClonesItsInput()
    {
        var c = Create();
        c.SetProfiles(new[] { new UserProfile() });
        Assert.Equal("Profile 4", c.UserProfiles[3].Name);
        var four = UserProfile.CreateDefaults();
        four[0].Name = "A";
        c.SetProfiles(four);
        four[0].Name = "mutated";
        Assert.Equal("A", c.UserProfiles[0].Name);
    }

    [Fact]
    public void SettingsRoundTripAndScaleFlagsFollowTheLocks()
    {
        var c = Create();
        var s = new AppSettings { NoSpinners = true, ChangePitch = true, HighQualityMp3s = true, ARLockedState = true, LockedARSetting = 9.5m, ODLockedState = false, BpmLockedState = true, LockedBpmSetting = 222m, LockedHPSetting = 3m, HPLockedState = true };
        c.ApplySettings(s);
        Assert.False(c.ScaleAR);
        Assert.True(c.ScaleOD);
        var back = new AppSettings();
        c.ExtractSettings(back);
        Assert.True(back.NoSpinners && back.ChangePitch && back.HighQualityMp3s && back.ARLockedState && back.BpmLockedState && back.HPLockedState);
        Assert.Equal(9.5m, back.LockedARSetting);
        Assert.Equal(222m, back.LockedBpmSetting);
        Assert.Equal(3m, back.LockedHPSetting);
    }

    // ---- star rating ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task StarRatingIsPublishedAfterALoad()
    {
        var c = Ready(out var stars);
        await Settle(c);
        Assert.True(c.StarRating.Success);
        Assert.Equal(15m, c.StarRating.Stars);
        Assert.Equal(15m, c.Snapshot.Stars);
    }

    [Fact]
    public async Task StaleStarRatingsAreDiscarded()
    {
        var stars = new FakeStars();
        var started = new ManualResetEventSlim(false);
        var gate = new TaskCompletionSource<bool>();
        stars.Behaviour = async (doc, n) =>
        {
            if (n == 1) { started.Set(); await gate.Task; }
            return new StarRatingResult(doc.Bpm / 10m, 1m, 1m, true);
        };
        var c = Create(stars);
        var published = new List<decimal>();
        c.SnapshotChanged += s => { lock (published) published.Add(s.Stars); };

        c.LoadBeatmap(TestMaps.WriteMap(_dir, "map.osu", TestMaps.Standard()));   // diffcalc #1 (150 bpm) blocks
        Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
        c.ApplyBpmMultiplier(2m);                                                  // queues #2 (300 bpm)
        gate.SetResult(true);
        await Settle(c);

        Assert.Equal(30m, c.StarRating.Stars);
        Assert.DoesNotContain(15m, published);      // the 150 bpm result never reached the UI
        Assert.Equal(new[] { 150m, 300m }, stars.SeenBpms.Take(2).ToArray());
    }

    [Fact]
    public async Task FailingStarCalculatorDoesNotBreakTheEditor()
    {
        var stars = new FakeStars { Behaviour = (doc, n) => throw new InvalidOperationException("boom") };
        var c = Create(stars);
        c.LoadBeatmap(TestMaps.WriteMap(_dir, "map.osu", TestMaps.Standard()));
        await Settle(c);
        Assert.Equal(EditorState.Ready, c.State);
        Assert.False(c.StarRating.Success);
        Assert.Equal(0m, c.Snapshot.Stars);
    }

    [Fact]
    public async Task StarRatingIsClearedWhenTheMapChangesToAnErrorState()
    {
        var c = Ready(out _);
        await Settle(c);
        c.LoadBeatmap(Path.Combine(_dir, "missing.osu"));
        Assert.False(c.StarRating.Success);
    }

    // ---- events -----------------------------------------------------------------------------------------------------

    [Fact]
    public void EventsFireForLoadsAndEdits()
    {
        var c = Create();
        var log = new List<string>();
        c.StateChanged += () => log.Add("state");
        c.BeatmapSwitched += () => log.Add("switched");
        c.BeatmapModified += () => log.Add("modified");
        c.ControlsModified += () => log.Add("controls");
        int snapshots = 0;
        c.SnapshotChanged += _ => snapshots++;

        c.LoadBeatmap(TestMaps.WriteMap(_dir, "map.osu", TestMaps.Standard()));
        Assert.Contains("state", log); Assert.Contains("switched", log);
        log.Clear();
        c.SetHP(6m);
        Assert.Equal(new[] { "modified", "controls" }, log.ToArray());
        log.Clear();
        c.SetNoSpinners(true);
        Assert.Equal(new[] { "controls" }, log.ToArray());
        Assert.True(snapshots >= 3);
    }

    // ---- generation -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task GenerateRunsTheExporterOnAClone_AndReturnsToReady()
    {
        var exporter = new FakeExporter();
        EditorState during = EditorState.NotReady;
        BeatmapEditorController? ctrl = null;
        exporter.Behaviour = r => { during = ctrl!.State; return Task.FromResult(new BeatmapExportResult("a.osz", "a.osu", "a.mp3", true, false)); };
        var c = Ready(out _, exporter: exporter);
        ctrl = c;
        c.SetNoSpinners(true); c.SetChangePitch(true); c.SetHighQualityMp3s(true);
        c.ApplyBpmMultiplier(1.2m);

        var result = await c.GenerateBeatmapAsync();

        Assert.Equal("a.osz", result.OszPath);
        Assert.Equal(EditorState.GeneratingBeatmap, during);
        Assert.Equal(EditorState.Ready, c.State);
        var req = exporter.Last!;
        Assert.True(req.NoSpinners && req.ChangePitch && req.HighQualityMp3);
        Assert.False(ReferenceEquals(req.NewBeatmap, c.NewBeatmap));
        Assert.Equal(1.2m, req.NewBeatmap.Rate);
        req.NewBeatmap.HPDrainRate = 1m;               // exporter may mutate its clone freely
        Assert.Equal(5m, c.NewBeatmap!.HPDrainRate);
    }

    [Fact]
    public async Task FailingExporterStillReturnsToReady()
    {
        var exporter = new FakeExporter { Behaviour = r => throw new IOException("disk full") };
        var c = Ready(out _, exporter: exporter);
        await Assert.ThrowsAsync<IOException>(() => c.GenerateBeatmapAsync());
        Assert.Equal(EditorState.Ready, c.State);
        c.SetHP(3m);                                    // editing keeps working
        Assert.Equal(3m, c.NewBeatmap!.HPDrainRate);
    }

    [Fact]
    public async Task GenerateGuards()
    {
        var noExporter = Ready(out _);
        await Assert.ThrowsAsync<InvalidOperationException>(() => noExporter.GenerateBeatmapAsync());

        var notReady = Create(exporter: new FakeExporter());
        await Assert.ThrowsAsync<InvalidOperationException>(() => notReady.GenerateBeatmapAsync());
    }

    [Fact]
    public async Task SecondGenerateWhileRunningIsRejected_AndLoadsAreIgnoredDuringExport()
    {
        var gate = new TaskCompletionSource<bool>();
        var started = new ManualResetEventSlim(false);
        var exporter = new FakeExporter { Behaviour = async r => { started.Set(); await gate.Task; return new BeatmapExportResult("a.osz", "a.osu", "a.mp3", false, false); } };
        var c = Ready(out _, exporter: exporter);

        Task<BeatmapExportResult> first = Task.Run(() => c.GenerateBeatmapAsync());
        Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
        Assert.Equal(EditorState.GeneratingBeatmap, c.State);
        await Assert.ThrowsAsync<InvalidOperationException>(() => c.GenerateBeatmapAsync());
        c.LoadBeatmap(TestMaps.WriteMap(_dir, "other.osu", TestMaps.Standard(version: "Other")));
        Assert.Equal("Insane", c.OriginalBeatmap!.Version);   // the map under export did not change
        c.SetHP(1m);                                            // sliders are inactive while generating
        Assert.Equal(5m, c.NewBeatmap!.HPDrainRate);

        gate.SetResult(true);
        await first;
        Assert.Equal(EditorState.Ready, c.State);
    }
}
