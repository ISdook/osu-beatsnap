using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using OsuBeatsnap.App.Forms;
using OsuBeatsnap.App.Presenter;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Detection;
using OsuBeatsnap.Core.Editor;
using OsuBeatsnap.Core.Export;
using OsuBeatsnap.Core.Hotkeys;
using OsuBeatsnap.Core.Import;
using OsuBeatsnap.Core.Models;
using OsuBeatsnap.Core.Persistence;
using OsuBeatsnap.Core.StarRating;
using OsuBeatsnap.Platform.Windows.Hotkeys;
using Xunit;

namespace OsuBeatsnap.App.Tests;

public class MainPresenterTests : IDisposable
{
    private const string MapText = @"osu file format v14

[General]
AudioFilename: audio.mp3
PreviewTime: 10000
Mode: 0

[Metadata]
Title:Test Song
Artist:Some Artist
Creator:Mapper
Version:Insane
BeatmapID:123
BeatmapSetID:456

[Difficulty]
HPDrainRate:5
CircleSize:4
OverallDifficulty:8
ApproachRate:9
SliderMultiplier:1.4
SliderTickRate:1

[Events]
0,0,""bg.jpg"",0,0

[TimingPoints]
1000,500,4,2,0,60,1,0

[HitObjects]
256,192,1000,5,0,0:0:0:0:
300,300,2000,1,0,0:0:0:0:
";

    private readonly string _dir;
    private readonly string _songs;

    public MainPresenterTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "osu-beatsnap-presenter-" + Guid.NewGuid().ToString("N"));
        _songs = Path.Combine(_dir, "Songs");
        Directory.CreateDirectory(Path.Combine(_songs, "set1"));
        File.WriteAllText(Path.Combine(_songs, "set1", "map.osu"), MapText);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    // ---- fakes ---------------------------------------------------------------------------------------------------------

    private sealed class FakeProbe : IOsuProbe
    {
        public OsuProcessInfo? Process;
        public OsuMemorySample? Sample;
        public OsuProcessInfo? FindProcess() => Process;
        public OsuMemorySample? ReadMemory() => Sample;
    }

    private sealed class FakeHotkeys : IGlobalHotkeyManager
    {
        public event Action<HotkeyAction>? HotkeyPressed;
        public HotkeyBindings? Bindings;
        public bool Enabled { get; set; }
        public bool Disposed;
        public void SetBindings(HotkeyBindings bindings) => Bindings = bindings;
        public void Raise(HotkeyAction a) => HotkeyPressed?.Invoke(a);
        public void Dispose() => Disposed = true;
    }

    private sealed class FakeDialogs : IAppDialogs
    {
        public int HighArOd;
        public readonly List<(string Title, string Message)> Errors = new List<(string, string)>();
        public readonly List<(string Title, string Message)> Infos = new List<(string, string)>();
        public void ShowHighArOdNotice() => HighArOd++;
        public void ShowError(string title, string message) => Errors.Add((title, message));
        public void ShowInfo(string title, string message) => Infos.Add((title, message));
        public LazerTargetChoice LazerChoice = LazerTargetChoice.SeparateSet;
        public LazerTargetChoice AskLazerTarget() => LazerChoice;
    }

    private sealed class FakeSound : IHotkeySound
    {
        public int Plays;
        public void Play() => Plays++;
    }

    private sealed class MemSettings : ISettingsStore
    {
        public AppSettings Current = new AppSettings();
        public int Saves;
        public AppSettings Load() => Current;
        public void Save(AppSettings settings) { Saves++; Current = settings; }
    }

    private sealed class MemPresets : IPresetStore
    {
        public UserProfile[] Stored = UserProfile.CreateDefaults();
        public int Saves;
        public UserProfile[] Load() => Stored;
        public void Save(UserProfile[] profiles) { Saves++; Stored = profiles; }
    }

    private sealed class FakeStars : IStarRatingCalculator
    {
        public Task<StarRatingResult> CalculateAsync(BeatmapDocument beatmap, CancellationToken ct)
            => Task.FromResult(new StarRatingResult(4.2m, 1m, 1m, true));
    }

    private sealed class FakeExporter : IBeatmapExporter
    {
        public int Calls;
        public BeatmapExportRequest? Last;
        public Func<Task<BeatmapExportResult>> Behaviour = () => Task.FromResult(new BeatmapExportResult("x.osz", "x.osu", "a.mp3", false, false));
        public Task<BeatmapExportResult> ExportAsync(BeatmapExportRequest request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            Last = request;
            return Behaviour();
        }
    }

    private sealed class Harness : IDisposable
    {
        public MainForm Form = null!;
        public MainPresenter Presenter = null!;
        public BeatmapEditorController Controller = null!;
        public FakeProbe Probe = new FakeProbe();
        public FakeHotkeys Hotkeys = new FakeHotkeys();
        public FakeDialogs Dialogs = new FakeDialogs();
        public FakeSound Sound = new FakeSound();
        public MemSettings SettingsStore = new MemSettings();
        public MemPresets Presets = new MemPresets();
        public FakeExporter Exporter = new FakeExporter();
        public AppSettings Settings = null!;
        public DateTime Now = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        public void Dispose()
        {
            Presenter?.Dispose();
            Form?.Dispose();
        }

        public void Raise(string eventName, params object[] args)
        {
            var field = typeof(MainForm).GetField(eventName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                        ?? throw new MissingFieldException(nameof(MainForm), eventName);
            var del = (Delegate?)field.GetValue(Form);
            del?.DynamicInvoke(args);
        }

        public void Poll()
        {
            Now = Now.AddSeconds(1);
            Presenter.PollOnce();
        }

        public void WaitUntil(Func<bool> condition, string what)
        {
            for (int i = 0; i < 400 && !condition(); i++)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
            Assert.True(condition(), "timed out waiting for " + what);
        }

        public void LoadMap()
        {
            Probe.Process = new OsuProcessInfo(1, Path.Combine(Path.GetDirectoryName(Settings.SongsFolder)!, "osu!.exe"));
            Probe.Sample = new OsuMemorySample(true, "set1", "map.osu");
            Poll();
            Now = Now.AddSeconds(10); // osu!'s startup grace period (no map events right after it launched)
            Poll();
            WaitUntil(() => Controller.State == EditorState.Ready, "the beatmap to load");
        }
    }

    private Harness Create(string songsFolder = "")
    {
        var h = new Harness();
        try
        {
            h.Settings = new AppSettings { SongsFolder = songsFolder };
            h.SettingsStore.Current = h.Settings;
            h.Form = new MainForm { ShowInTaskbar = false };
            h.Form.Show();
            string versionFile = Path.Combine(_dir, "version.txt");
            var versionStore = new VersionConfigStore(versionFile);
            var parser = new OsuBeatmapParser();
            var dispatcher = SynchronizationContext.Current != null
                ? (IUiDispatcher)new SynchronizationContextDispatcher(SynchronizationContext.Current)
                : new InlineDispatcher();
            h.Controller = new BeatmapEditorController(parser, new FakeStars(), h.Exporter, dispatcher);
            var workflow = new CreateMapWorkflow(h.Controller, h.Settings, h.SettingsStore, h.Dialogs);
            var watcher = new OsuWatcher(h.Probe, () => h.Settings.SongsFolder, () => h.Now);
            h.Presenter = new MainPresenter(h.Form, h.Controller, workflow, h.Settings, h.SettingsStore, h.Presets, versionStore, watcher,
                h.Hotkeys, h.Sound, h.Dialogs, new MapFileImporter(parser, Path.Combine(_dir, "imports")));
            h.Presenter.Start();
            return h;
        }
        catch
        {
            h.Dispose();
            throw;
        }
    }

    // ---- tests ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Start_AppliesSettingsAndHotkeysAndDisablesHotkeyHookUntilMapSelect()
    {
        Sta.Run(() =>
        {
            using var h = Create(_songs);
            Assert.Same(h.Settings.Hotkeys, h.Hotkeys.Bindings);
            Assert.False(h.Hotkeys.Enabled);
            Assert.Equal("X", h.Controller.CreateMapHotkeyText);
            Assert.Equal(EditorState.NotReady, h.Controller.State);
        });
    }

    [Fact]
    public void WatcherLoadsTheSelectedBeatmapAndTogglesTheHotkeyHook()
    {
        Sta.Run(() =>
        {
            using var h = Create(_songs);
            h.LoadMap();
            Assert.True(h.Hotkeys.Enabled);

            h.Probe.Sample = new OsuMemorySample(false, "set1", "map.osu");
            h.Poll();
            Assert.False(h.Hotkeys.Enabled);
        });
    }

    [Fact]
    public void FirstOsuDetection_AutodetectsSongsFolderAndPersistsIt()
    {
        Sta.Run(() =>
        {
            string install = Path.Combine(_dir, "osu!");
            Directory.CreateDirectory(Path.Combine(install, "Songs"));
            using var h = Create("");
            h.Probe.Process = new OsuProcessInfo(1, Path.Combine(install, "osu!.exe"));
            h.Poll();

            Assert.Equal(Path.Combine(install, "Songs"), h.Settings.SongsFolder);
            Assert.True(h.SettingsStore.Saves >= 1);
        });
    }

    [Fact]
    public void FirstOsuDetection_NeverOverridesAConfiguredSongsFolder()
    {
        Sta.Run(() =>
        {
            string install = Path.Combine(_dir, "osu!");
            Directory.CreateDirectory(Path.Combine(install, "Songs"));
            using var h = Create(_songs);
            h.Probe.Process = new OsuProcessInfo(1, Path.Combine(install, "osu!.exe"));
            h.Poll();
            Assert.Equal(_songs, h.Settings.SongsFolder);
        });
    }

    [Fact]
    public void CreateMapHotkey_RunsTheExportAndPlaysTheSound_OnlyWhenReadyAndDifferent()
    {
        Sta.Run(() =>
        {
            using var h = Create(_songs);

            h.Hotkeys.Raise(new HotkeyAction(HotkeyActionKind.CreateMap, -1)); // no map yet
            Assert.Equal(0, h.Exporter.Calls);
            Assert.Equal(0, h.Sound.Plays);

            h.LoadMap();
            h.Hotkeys.Raise(new HotkeyAction(HotkeyActionKind.CreateMap, -1)); // loaded, but unmodified
            Assert.Equal(0, h.Exporter.Calls);
            Assert.Equal(0, h.Sound.Plays);

            h.Raise("RateChanged", 1.1m);
            h.Hotkeys.Raise(new HotkeyAction(HotkeyActionKind.CreateMap, -1));
            h.WaitUntil(() => h.Exporter.Calls == 1, "the export");
            Assert.Equal(1, h.Sound.Plays);
            h.WaitUntil(() => h.Controller.State == EditorState.Ready, "ready again");
        });
    }

    [Fact]
    public void ProfileHotkey_LoadsThatProfileBeforeCreatingTheMap()
    {
        Sta.Run(() =>
        {
            using var h = Create(_songs);
            h.LoadMap();
            h.Raise("RateChanged", 1.0m);
            h.Raise("HpChanged", 7m);
            h.Raise("SaveProfileClicked", 2);          // profile 3 now holds HP 7
            h.Raise("HpChanged", 2m);

            h.Hotkeys.Raise(new HotkeyAction(HotkeyActionKind.LoadProfileAndCreateMap, 2));
            h.WaitUntil(() => h.Exporter.Calls == 1, "the export");
            Assert.Equal(7m, h.Exporter.Last!.NewBeatmap.HPDrainRate);
        });
    }

    [Fact]
    public void ExportFailure_IsReportedAndTheEditorReturnsToReady()
    {
        Sta.Run(() =>
        {
            using var h = Create(_songs);
            h.LoadMap();
            h.Raise("RateChanged", 1.1m);
            h.Exporter.Behaviour = () => throw new IOException("disk full");
            h.Raise("GenerateClicked");
            h.WaitUntil(() => h.Dialogs.Errors.Count == 1, "the error dialog");
            Assert.Equal(CreateMapWorkflow.ErrorTitle, h.Dialogs.Errors[0].Title);
            Assert.Contains("disk full", h.Dialogs.Errors[0].Message);
            h.WaitUntil(() => h.Controller.State == EditorState.Ready, "ready again");
        });
    }

    [Fact]
    public void SaveAndRenamePreset_WriteTheFileImmediately()
    {
        Sta.Run(() =>
        {
            using var h = Create(_songs);
            h.LoadMap();
            h.Raise("SaveProfileClicked", 0);
            Assert.Equal(1, h.Presets.Saves);
            h.Raise("RenameProfileRequested", 1, "Stream practice");
            Assert.Equal(2, h.Presets.Saves);
            Assert.Equal("Stream practice", h.Presets.Stored[1].Name);
        });
    }

    [Fact]
    public void ClosingTheForm_SavesPresetsAndSettingsAndStopsTheHook()
    {
        Sta.Run(() =>
        {
            using var h = Create(_songs);
            h.Hotkeys.Enabled = true;
            int presets = h.Presets.Saves, settings = h.SettingsStore.Saves;
            h.Form.Close();
            Assert.Equal(presets + 1, h.Presets.Saves);
            Assert.Equal(settings + 1, h.SettingsStore.Saves);
            Assert.False(h.Hotkeys.Enabled);
        });
    }

    [Fact]
    public void ChangingHotkeys_UpdatesTheManagerTheSettingsAndTheCreateMapLabel()
    {
        Sta.Run(() =>
        {
            using var h = Create(_songs);
            h.Raise("HotkeysChanged", new object[] { new[] { 0x5A, 0x31, 0x32, 0x33, 0x34 } });
            Assert.Equal(0x5A, h.Settings.Hotkeys.CreateMap);
            Assert.Equal(0x5A, h.Hotkeys.Bindings!.CreateMap);
            Assert.Equal(0x34, h.Settings.Hotkeys.Profile4);
            Assert.Equal("Z", h.Controller.CreateMapHotkeyText);
            Assert.True(h.SettingsStore.Saves >= 1);
        });
    }

    [Fact]
    public void ChangingTheSongsFolder_IsPersistedAndMakesTheWatcherReloadTheCurrentMap()
    {
        Sta.Run(() =>
        {
            using var h = Create(_songs);
            h.LoadMap();
            int saves = h.SettingsStore.Saves;
            h.Raise("SongsFolderChanged", _songs);
            Assert.Equal(saves + 1, h.SettingsStore.Saves);
            // the same map is announced again after the folder changed
            int exports = h.Exporter.Calls;
            h.Poll();
            h.WaitUntil(() => h.Controller.State == EditorState.Ready, "reload");
            Assert.Equal(exports, h.Exporter.Calls);
        });
    }

    [Fact]
    public void OpenMapFile_LoadsASingleDifficultyOszWithoutOsuRunning()
    {
        Sta.Run(() =>
        {
            using var h = Create("");
            string osz = Path.Combine(_dir, "lazer export.osz");
            using (var zip = System.IO.Compression.ZipFile.Open(osz, System.IO.Compression.ZipArchiveMode.Create))
            {
                using (var w = new StreamWriter(zip.CreateEntry("map.osu").Open()))
                    w.Write(MapText);
            }

            h.Raise("OpenMapFileRequested", osz);
            h.WaitUntil(() => h.Controller.State == EditorState.Ready, "the opened map to load");

            Assert.Equal("Insane", h.Controller.OriginalBeatmap!.Version);
            Assert.StartsWith(Path.Combine(_dir, "imports"), h.Controller.OriginalBeatmap.Filename);
            Assert.Empty(h.Dialogs.Errors);
        });
    }

    [Fact]
    public void OpenMapFile_ReportsUnreadableFiles()
    {
        Sta.Run(() =>
        {
            using var h = Create("");
            string bad = Path.Combine(_dir, "broken.osz");
            File.WriteAllText(bad, "not a zip");

            h.Raise("OpenMapFileRequested", bad);

            var error = Assert.Single(h.Dialogs.Errors);
            Assert.Equal(MainPresenter.OpenMapTitle, error.Title);
            Assert.Contains("broken.osz", error.Message);
            Assert.Equal(EditorState.NotReady, h.Controller.State);
        });
    }

    [Fact]
    public void DeleteUnusedMp3s_WithoutASongsFolder_ExplainsWhatIsMissing()
    {
        Sta.Run(() =>
        {
            using var h = Create("");
            h.Raise("DeleteUnusedMp3sClicked");
            Assert.Single(h.Dialogs.Infos);
            Assert.Contains("Songs folder", h.Dialogs.Infos[0].Message);
        });
    }

    [Fact]
    public void ControllerChangesAreRenderedByTheForm()
    {
        Sta.Run(() =>
        {
            using var h = Create(_songs);
            h.LoadMap();
            h.Raise("RateChanged", 1.5m);
            Assert.Equal(1.5m, h.Controller.Snapshot.BpmRate);
        });
    }
}
