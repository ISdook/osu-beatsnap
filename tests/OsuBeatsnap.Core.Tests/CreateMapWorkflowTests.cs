using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Editor;
using OsuBeatsnap.Core.Export;
using OsuBeatsnap.Core.Models;
using OsuBeatsnap.Core.StarRating;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class CreateMapWorkflowTests : IDisposable
{
    private readonly string _dir = TestMaps.TempDir();

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private sealed class FakeNotifier : IUserNotifier
    {
        public int Notices;
        public readonly List<(string Title, string Message)> Errors = new List<(string, string)>();
        public void ShowHighArOdNotice() => Notices++;
        public void ShowError(string title, string message) => Errors.Add((title, message));
    }

    private sealed class FakeStore : ISettingsStore
    {
        public int Saves;
        public bool Throw;
        public AppSettings Load() => new AppSettings();
        public void Save(AppSettings settings) { Saves++; if (Throw) throw new IOException("read-only"); }
    }

    private sealed class FakeExporter : IBeatmapExporter
    {
        public Func<Task<BeatmapExportResult>> Behaviour = () => Task.FromResult(new BeatmapExportResult("x.osz", "x.osu", "a.mp3", true, false));
        public int Calls;
        public Task<BeatmapExportResult> ExportAsync(BeatmapExportRequest request, CancellationToken ct) { Interlocked.Increment(ref Calls); return Behaviour(); }
    }

    private sealed class NoStars : IStarRatingCalculator
    {
        public Task<StarRatingResult> CalculateAsync(BeatmapDocument beatmap, CancellationToken ct) => Task.FromResult(StarRatingResult.Failed);
    }

    private (CreateMapWorkflow flow, BeatmapEditorController ctrl, FakeNotifier notifier, FakeStore store, AppSettings settings, FakeExporter exporter) Create(bool load = true)
    {
        var exporter = new FakeExporter();
        var ctrl = new BeatmapEditorController(new OsuBeatmapParser(), new NoStars(), exporter);
        if (load) ctrl.LoadBeatmap(TestMaps.WriteMap(_dir, "map.osu", TestMaps.Standard()));
        var notifier = new FakeNotifier(); var store = new FakeStore(); var settings = new AppSettings();
        return (new CreateMapWorkflow(ctrl, settings, store, notifier), ctrl, notifier, store, settings, exporter);
    }

    [Fact]
    public async Task SuccessfulRunReturnsTheResultWithoutDialogs()
    {
        var t = Create();
        var result = await t.flow.RunAsync();
        Assert.NotNull(result);
        Assert.Equal("x.osz", result!.OszPath);
        Assert.Equal(0, t.notifier.Notices);
        Assert.Empty(t.notifier.Errors);
        Assert.Equal(EditorState.Ready, t.ctrl.State);
        Assert.False(t.flow.IsRunning);
    }

    [Fact]
    public async Task HighArNoticeIsShownOnlyOnce_AndPersisted()
    {
        var t = Create();
        t.ctrl.SetAR(10.5m);
        await t.flow.RunAsync();
        await t.flow.RunAsync();
        Assert.Equal(1, t.notifier.Notices);
        Assert.True(t.settings.HighARODMessageShown);
        Assert.Equal(1, t.store.Saves);
        Assert.Equal(2, t.exporter.Calls);
    }

    [Fact]
    public async Task HighOdAloneAlsoShowsTheNotice()   // the original only tested AR (twice)
    {
        var t = Create();
        t.ctrl.SetOD(10.4m);
        await t.flow.RunAsync();
        Assert.Equal(1, t.notifier.Notices);
    }

    [Fact]
    public async Task NoNoticeWhenArAndOdAreAtMostTen()
    {
        var t = Create();
        t.ctrl.SetAR(10m);
        t.ctrl.SetOD(10m);
        await t.flow.RunAsync();
        Assert.Equal(0, t.notifier.Notices);
        Assert.False(t.settings.HighARODMessageShown);
    }

    [Fact]
    public async Task NoticeIsSkippedWhenAlreadyAcknowledged()
    {
        var t = Create();
        t.settings.HighARODMessageShown = true;
        t.ctrl.SetAR(11m);
        await t.flow.RunAsync();
        Assert.Equal(0, t.notifier.Notices);
        Assert.Equal(0, t.store.Saves);
    }

    [Fact]
    public async Task FailingSettingsSaveDoesNotBreakTheExport()
    {
        var t = Create();
        t.store.Throw = true;
        t.ctrl.SetAR(10.5m);
        Assert.NotNull(await t.flow.RunAsync());
    }

    [Fact]
    public async Task ExportFailureShowsAnErrorAndRestoresReady()
    {
        var t = Create();
        t.exporter.Behaviour = () => throw new FileNotFoundException("audio file not found: C:\\x\\audio.mp3", "C:\\x\\audio.mp3");
        Assert.Null(await t.flow.RunAsync());
        Assert.Single(t.notifier.Errors);
        Assert.Equal("Generating Map failed", t.notifier.Errors[0].Title);
        Assert.Contains("audio.mp3", t.notifier.Errors[0].Message);
        Assert.Equal(EditorState.Ready, t.ctrl.State);
        Assert.False(t.flow.IsRunning);
        Assert.NotNull(t.ctrl.NewBeatmap);

        t.exporter.Behaviour = () => Task.FromResult(new BeatmapExportResult("y.osz", "y.osu", "a.mp3", false, false));
        Assert.NotNull(await t.flow.RunAsync());   // and the next attempt just works
    }

    [Fact]
    public void ErrorDescriptionsAreFriendly()
    {
        Assert.Contains(".mp3 and .ogg", CreateMapWorkflow.Describe(new NotSupportedException("unsupported audio format '.flac'")));
        Assert.Contains("soundstretch.exe", CreateMapWorkflow.Describe(new InvalidOperationException("soundstretch failed (exit code 1)")));
        Assert.Contains("Could not start", CreateMapWorkflow.Describe(new System.ComponentModel.Win32Exception("x")));
        Assert.Contains("disk full", CreateMapWorkflow.Describe(new IOException("disk full")));
        Assert.Equal("plain", CreateMapWorkflow.Describe(new ArgumentException("plain")));
    }

    [Fact]
    public async Task CancellationIsSilent()
    {
        var t = Create();
        t.exporter.Behaviour = () => throw new OperationCanceledException();
        Assert.Null(await t.flow.RunAsync());
        Assert.Empty(t.notifier.Errors);
        Assert.Equal(EditorState.Ready, t.ctrl.State);
    }

    [Fact]
    public async Task NothingHappensWithoutALoadedMap()
    {
        var t = Create(load: false);
        Assert.Null(await t.flow.RunAsync());
        Assert.Equal(0, t.exporter.Calls);
        Assert.Empty(t.notifier.Errors);
    }

    [Fact]
    public async Task PressingAgainWhileWorkingIsIgnored()
    {
        var t = Create();
        var gate = new TaskCompletionSource<bool>();
        var started = new ManualResetEventSlim(false);
        t.exporter.Behaviour = async () => { started.Set(); await gate.Task; return new BeatmapExportResult("x.osz", "x.osu", "a.mp3", true, false); };

        Task<BeatmapExportResult?> first = Task.Run(() => t.flow.RunAsync());
        Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
        Assert.True(t.flow.IsRunning);
        Assert.Null(await t.flow.RunAsync());      // hotkey spam / double click
        Assert.Equal(1, t.exporter.Calls);
        gate.SetResult(true);
        Assert.NotNull(await first);
        Assert.False(t.flow.IsRunning);
    }
}
