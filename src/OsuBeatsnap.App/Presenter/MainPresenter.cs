using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using OsuBeatsnap.App.Forms;
using OsuBeatsnap.Core.Detection;
using OsuBeatsnap.Core.Editor;
using OsuBeatsnap.Core.Export;
using OsuBeatsnap.Core.Hotkeys;
using OsuBeatsnap.Core.Import;
using OsuBeatsnap.Core.Lazer;
using OsuBeatsnap.Core.Logging;
using OsuBeatsnap.Core.Models;
using OsuBeatsnap.Core.Persistence;
using OsuBeatsnap.Platform.Windows.Hotkeys;

namespace OsuBeatsnap.App.Presenter
{
    /// <summary>
    /// Connects the <see cref="MainForm"/> view to the editor controller, the osu! watcher, the global hotkeys and the stores
    /// (the "full wiring" of phase 4). Persistence: presets on every Save / Rename and on close (a crash no longer loses them),
    /// settings on close and immediately when the Songs folder, hotkeys or the high AR/OD notice flag change.
    /// </summary>
    internal sealed class MainPresenter : IDisposable
    {
        public const int PollIntervalMs = 20;

        private readonly MainForm _view;
        private readonly BeatmapEditorController _controller;
        private readonly CreateMapWorkflow _workflow;
        private readonly AppSettings _settings;
        private readonly ISettingsStore _settingsStore;
        private readonly IPresetStore _presetStore;
        private readonly VersionConfigStore _versionStore;
        private readonly OsuWatcher _watcher;
        private readonly IGlobalHotkeyManager _hotkeys;
        private readonly IHotkeySound _sound;
        private readonly IAppDialogs _dialogs;
        private readonly MapFileImporter? _importer;
        private readonly LazerWatcher? _lazer;
        private bool _stableMapSelect, _lazerMapSelect;
        private readonly Timer _pollTimer = new Timer { Interval = PollIntervalMs };
        private bool _started, _disposed;

        public MainPresenter(MainForm view, BeatmapEditorController controller, CreateMapWorkflow workflow, AppSettings settings,
            ISettingsStore settingsStore, IPresetStore presetStore, VersionConfigStore versionStore, OsuWatcher watcher,
            IGlobalHotkeyManager hotkeys, IHotkeySound sound, IAppDialogs dialogs, MapFileImporter? importer = null, LazerWatcher? lazer = null)
        {
            _importer = importer;
            _lazer = lazer;
            _view = view; _controller = controller; _workflow = workflow; _settings = settings; _settingsStore = settingsStore;
            _presetStore = presetStore; _versionStore = versionStore; _watcher = watcher; _hotkeys = hotkeys; _sound = sound; _dialogs = dialogs;
        }

        public bool GameLoaded => _watcher.GameLoaded;

        public void Start()
        {
            if (_started) return;
            _started = true;

            // ---- restore persisted state ------------------------------------------------------------------------
            _controller.CreateMapHotkeyText = HotkeyForm.KeyName(_settings.Hotkeys.CreateMap);
            _controller.ApplySettings(_settings);
            _controller.SetProfiles(_presetStore.Load());
            _hotkeys.SetBindings(_settings.Hotkeys);
            _view.TitleText = _versionStore.TitleText;
            _view.SetCheckForUpdates(_versionStore.CheckForUpdates);
            _view.SetHotkeys(_settings.Hotkeys.ToArray());
            _view.SetSongsFolder(_settings.SongsFolder);

            // ---- controller -> view -------------------------------------------------------------------------------
            _controller.SnapshotChanged += _view.Render;
            _view.Render(_controller.Snapshot);

            // ---- view -> controller -------------------------------------------------------------------------------
            _view.HpChanged += _controller.SetHP;
            _view.CsChanged += _controller.SetCS;
            _view.ArChanged += _controller.SetAR;
            _view.OdChanged += _controller.SetOD;
            _view.RateChanged += rate => _controller.ApplyBpmMultiplier(rate);
            _view.NewBpmChanged += bpm => _controller.SetBpm(bpm);
            _view.HpLockToggled += _controller.ToggleHpLock;
            _view.CsLockToggled += _controller.ToggleCsLock;
            _view.ArLockToggled += _controller.ToggleArLock;
            _view.OdLockToggled += _controller.ToggleOdLock;
            _view.BpmLockToggled += _controller.ToggleBpmLock;
            _view.HrToggled += _controller.SetHardRockCircleSize;
            _view.ScaleArToggled += _controller.SetScaleAR;
            _view.ScaleOdToggled += _controller.SetScaleOD;
            _view.ChangePitchToggled += _controller.SetChangePitch;
            _view.NoSpinnersToggled += _controller.SetNoSpinners;
            _view.HighQualityMp3Toggled += _controller.SetHighQualityMp3s;
            _view.CheckForUpdatesToggled += OnCheckForUpdatesToggled;
            _view.ResetClicked += _controller.Reset;
            _view.GenerateClicked += () => FireAndForget(RunCreateMapAsync());
            _view.LoadProfileClicked += _controller.LoadProfile;
            _view.SaveProfileClicked += OnSaveProfile;
            _view.RenameProfileRequested += OnRenameProfile;
            _view.HotkeysChanged += OnHotkeysChanged;
            _view.SongsFolderChanged += OnSongsFolderChanged;
            _view.DeleteUnusedMp3sClicked += OnDeleteUnusedMp3s;
            _view.OpenMapFileRequested += OpenMapFile;
            _view.FormClosing += (s, e) => Shutdown();

            // ---- osu! watcher / hotkeys ---------------------------------------------------------------------------
            _watcher.ExecutableDetected += OnOsuExecutableDetected;
            _watcher.MapSelectScreenChanged += on => { _stableMapSelect = on; UpdateHotkeyHook(); };
            _watcher.BeatmapSelected += path => { AppLog.Info("osu! stable: selected " + path); FireAndForget(_controller.RequestBeatmapLoad(path)); };
            _watcher.ExecutableDetected += exe => AppLog.Info("osu! stable detected: " + (exe ?? "(path unknown)"));
            _hotkeys.HotkeyPressed += OnHotkey;

            // ---- osu!lazer (through tosu) -------------------------------------------------------------------------
            if (_lazer != null)
            {
                _lazer.StatusChanged += OnLazerStatusChanged;
                _lazer.MapSelectScreenChanged += on => { _lazerMapSelect = on; UpdateHotkeyHook(); };
                _lazer.BeatmapSelected += path => FireAndForget(_controller.RequestBeatmapLoad(path));
                _controller.StateChanged += () => _lazer.Paused = _controller.State == EditorState.GeneratingBeatmap;
                _lazer.Start();
            }

            _pollTimer.Tick += (s, e) => PollOnce();
            _pollTimer.Start();
        }

        private void UpdateHotkeyHook() => _hotkeys.Enabled = _stableMapSelect || _lazerMapSelect;

        private void OnLazerStatusChanged(LazerStatus status)
        {
            switch (status)
            {
                case LazerStatus.NoTosu:
                    _view.SetNoMapHint("osu!lazer detected", "tosu could not be started: drop a .osz here instead");
                    break;
                case LazerStatus.StartingTosu:
                    _view.SetNoMapHint("osu!lazer detected", "connecting to lazer (first time: downloading tosu)...");
                    break;
                case LazerStatus.Following:
                    _view.SetNoMapHint("Select a map in osu!lazer", "following lazer's song select through tosu");
                    break;
                default:
                    _view.SetNoMapHint(MainForm.DefaultHintTitle, MainForm.DefaultHintText);
                    break;
            }
        }

        /// <summary>One watcher poll (the 20 ms timer calls this; tests call it directly).</summary>
        public void PollOnce()
        {
            if (_disposed) return;
            _watcher.Poll(allowBeatmapEvents: _controller.State != EditorState.GeneratingBeatmap);
        }

        // =============================================================================================================
        // create map
        // =============================================================================================================

        public static readonly TimeSpan LazerEditWait = TimeSpan.FromMinutes(10);
        private LazerWaitForm? _lazerWaitWindow;
        private System.Threading.CancellationTokenSource? _lazerWait;

        /// <summary>Used by tests: where to look for lazer's "Edit externally" folders (default: %TEMP%).</summary>
        public string? LazerEditRoot { get; set; }

        /// <summary>True when osu!lazer is running or installed (set by Program). Null / false: maps are exported as an .osz.</summary>
        public Func<bool>? LazerAvailable { get; set; }

        /// <summary>Writes a difficulty straight into osu!lazer's database (set by Program); null: only "Edit externally" is used.</summary>
        public Func<Lazer.LazerDirectInput, Lazer.LazerDirectOutcome>? LazerDirectWrite { get; set; }

        /// <summary>Folder for the backups of osu!lazer's database taken before each direct write.</summary>
        public string LazerBackupDirectory { get; set; } = Path.Combine(Path.GetTempPath(), "osu-beatsnap", "lazer-backups");

        public async Task<BeatmapExportResult?> RunCreateMapAsync()
        {
            if (_lazerWait != null) { _lazerWaitWindow?.Activate(); return null; } // already waiting for lazer

            // Maps from osu!lazer (or opened from a file while lazer is installed) are added to their set through lazer's
            // "Edit externally": lazer re-imports the set with the new difficulty inside it. There is no separate-set export.
            var original = _controller.OriginalBeatmap;
            if (original != null && _controller.State == EditorState.Ready && !_workflow.IsRunning && IsLazerMap(original.Filename))
            {
                // 1) straight into osu!lazer's database: the difficulty is in the set immediately, nothing to do in lazer
                if (LazerDirectWrite != null)
                {
                    var direct = await TryAddToLazerDatabaseAsync(original);
                    if (direct.Handled) return direct.Result;
                }

                // 2) fallback: lazer's own "Edit externally" (waits for the user to open it)
                string? mount = await WaitForLazerEditFolderAsync(original);
                if (mount == null) return null;
                _controller.ExportTargetFolder = mount;
            }

            BeatmapExportResult? result;
            try { result = await _workflow.RunAsync(); }
            catch (Exception ex)
            {
                // RunAsync reports export failures itself; anything else is a bug, but it must not take the process down
                AppLog.Error("Create Map failed", ex);
                _dialogs.ShowError(CreateMapWorkflow.ErrorTitle, CreateMapWorkflow.Describe(ex));
                return null;
            }
            finally
            {
                _controller.ExportTargetFolder = null;
            }

            if (result != null)
                AppLog.Info("Created '" + result.OsuFileName + "'" + (result.TargetFolder != null ? " in lazer edit folder " + result.TargetFolder : " as " + result.OszPath));
            if (result?.TargetFolder != null)
                _dialogs.ShowInfo("Added to osu!lazer",
                    "The new difficulty was added to the set.\n\n" +
                    "Last step: switch to osu!lazer and click \"Finish editing and import changes\".\n" +
                    "It then appears in the same set as the other difficulties.");
            return result;
        }

        private async Task<(bool Handled, BeatmapExportResult? Result)> TryAddToLazerDatabaseAsync(Core.Beatmaps.BeatmapDocument original)
        {
            string work = Path.Combine(Path.GetTempPath(), "osu-beatsnap", "lazer-out", Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(work);
                string originalMd5 = await Task.Run(() => LazerEditMounts.Md5(original.Filename));
                bool preDt = false;

                // build the difficulty (and its audio) into a scratch folder first
                _controller.ExportTargetFolder = work;
                BeatmapExportResult? built;
                try { built = await _workflow.RunAsync(); }
                finally { _controller.ExportTargetFolder = null; }
                if (built == null) return (true, null); // cancelled or failed (the workflow already reported it)
                preDt = built.PreDoubleTime;

                string newOsu = Path.Combine(work, built.OsuFileName);
                var doc = await Task.Run(() => new Core.Beatmaps.OsuBeatmapParser().ParseFile(newOsu));
                decimal originalBpm = original.OriginalBpms.Bpm, newBpm = doc.OriginalBpms.Bpm;
                var input = new Lazer.LazerDirectInput
                {
                    LazerFilesFolder = _lazer?.LastFilesFolder,
                    OriginalMd5 = originalMd5,
                    NewOsuPath = newOsu,
                    NewOsuFileName = built.OsuFileName,
                    NewAudioPath = built.AudioGenerated ? Path.Combine(work, built.AudioFilename) : null,
                    AudioFileName = built.AudioFilename,
                    DifficultyName = doc.Version,
                    DrainRate = (float)doc.HPDrainRate,
                    CircleSize = (float)doc.CircleSize,
                    OverallDifficulty = (float)doc.OverallDifficulty,
                    ApproachRate = (float)doc.ApproachRate,
                    Rate = originalBpm > 0 && newBpm > 0 ? (double)(newBpm / originalBpm) : 1.0,
                    StarRating = !preDt && _controller.StarRating.Success ? (double)_controller.StarRating.Stars : (double?)null,
                    TotalObjectCount = doc.HitObjectCount,
                    EndTimeObjectCount = doc.Working.HitObjects.Count(h => h.IsSlider || h.IsSpinner || h.IsManiaHold),
                    PreviewTime = doc.PreviewTime,
                    BackupDirectory = LazerBackupDirectory,
                };
                AppLog.Info("lazer database write: " + built.OsuFileName + " (md5 of original " + originalMd5 + ", lazer files " + (input.LazerFilesFolder ?? "?") + ")");
                var outcome = await Task.Run(() => LazerDirectWrite!(input));
                if (outcome.Success)
                {
                    AppLog.Info("lazer database write OK: " + outcome.Message + ", backup " + outcome.BackupPath);
                    FlashCreateMapStatus("Added to osu!lazer \u2713");
                    _sound.Play();
                    return (true, built with { TargetFolder = null, OszPath = "" });
                }

                AppLog.Warn("lazer database write refused: " + outcome.Message);
                _dialogs.ShowInfo("Create Map",
                    "osu!beatsnap could not add the difficulty to osu!lazer directly:\n" + outcome.Message +
                    "\n\nUsing osu!lazer's \"Edit externally\" instead.");
                return (false, null);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is Core.Beatmaps.BeatmapParseException)
            {
                AppLog.Error("lazer database write failed", ex);
                _dialogs.ShowInfo("Create Map", "Adding the difficulty to osu!lazer directly failed:\n" + ex.Message + "\n\nUsing osu!lazer's \"Edit externally\" instead.");
                return (false, null);
            }
            finally
            {
                try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        private async void FlashCreateMapStatus(string text)
        {
            _view.SetCreateMapStatus(text);
            await Task.Delay(2500);
            if (!_disposed && _lazerWait == null) _view.SetCreateMapStatus(null);
        }

        private bool IsLazerMap(string? osuPath)
        {
            if (string.IsNullOrEmpty(osuPath) || LazerAvailable == null) return false;
            if (_lazer?.ChecksumOf(osuPath) != null) return true;            // selected in osu!lazer
            string songs = _settings.SongsFolder;
            bool inStableSongs = !string.IsNullOrWhiteSpace(songs)
                                 && Path.GetFullPath(osuPath).StartsWith(Path.GetFullPath(songs).TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            if (inStableSongs) return false;                                  // osu! stable map: normal .osz import
            try { return LazerAvailable(); }                                  // opened .osz/.osu: lazer if it is installed
            catch (Exception ex) when (!(ex is OutOfMemoryException)) { return false; }
        }

        private async Task<string?> WaitForLazerEditFolderAsync(Core.Beatmaps.BeatmapDocument original)
        {
            string md5;
            try { md5 = await Task.Run(() => LazerEditMounts.Md5(original.Filename)); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                AppLog.Error("could not read the loaded map " + original.Filename, ex);
                _dialogs.ShowError(CreateMapWorkflow.ErrorTitle, "The loaded map file could not be read: " + ex.Message);
                return null;
            }
            var hint = new LazerMapHint(original.Artist, original.Title, original.Creator);
            AppLog.Info("Create Map for lazer map md5=" + md5 + " (" + hint + "), looking for lazer's Edit externally folder");

            string? mount = await Task.Run(() => LazerEditMounts.Find(md5, LazerEditRoot, hint));
            if (mount != null) { AppLog.Info("edit folder already open: " + mount); return mount; }

            var cts = new System.Threading.CancellationTokenSource(LazerEditWait);
            _lazerWait = cts;
            var window = _view.ShowLazerWaitWindow(original.Artist + " - " + original.Title);
            _lazerWaitWindow = window;
            window.Cancelled += () => { if (!cts.IsCancellationRequested) cts.Cancel(); };
            try
            {
                _view.SetCreateMapStatus("Waiting for lazer...");
                int attempt = 0;
                while (!cts.IsCancellationRequested)
                {
                    attempt++;
                    mount = await Task.Run(() => LazerEditMounts.Find(md5, LazerEditRoot, hint, log: attempt % 15 == 1));
                    if (mount != null)
                    {
                        AppLog.Info("found lazer edit folder after " + attempt + " checks: " + mount);
                        window.SetStatus("Found it - adding the difficulty...");
                        return mount;
                    }
                    try { await Task.Delay(1000, cts.Token); }
                    catch (OperationCanceledException) { break; }
                }
                AppLog.Info("stopped waiting for lazer's edit folder after " + attempt + " checks");
                return null;
            }
            finally
            {
                _lazerWait = null;
                _lazerWaitWindow = null;
                window.Finish();
                cts.Dispose();
                if (!_disposed) _view.SetCreateMapStatus(null);
            }
        }

        private void OnHotkey(HotkeyAction action)
        {
            if (_controller.State != EditorState.Ready || _workflow.IsRunning) return;
            if (action.Kind == HotkeyActionKind.LoadProfileAndCreateMap) _controller.LoadProfile(action.ProfileIndex);
            if (!_controller.NewMapIsDifferent()) return;
            _sound.Play();
            FireAndForget(RunCreateMapAsync());
        }

        // =============================================================================================================
        // presets, settings, dialogs
        // =============================================================================================================

        private void OnSaveProfile(int index)
        {
            _controller.SaveProfile(index);
            SavePresets();
        }

        private void OnRenameProfile(int index, string name)
        {
            _controller.RenameProfile(index, name);
            SavePresets();
        }

        private void SavePresets()
        {
            try { _presetStore.Save(_controller.UserProfiles); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                _dialogs.ShowError("Saving presets failed", "Your presets could not be written to userprofiles.txt:\n" + ex.Message);
            }
        }

        private void SaveSettings()
        {
            _controller.ExtractSettings(_settings);
            try { _settingsStore.Save(_settings); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { /* settings are a convenience; never block closing */ }
        }

        private void OnHotkeysChanged(int[] keys)
        {
            _settings.Hotkeys = HotkeyBindings.FromArray(keys);
            _hotkeys.SetBindings(_settings.Hotkeys);
            _controller.CreateMapHotkeyText = HotkeyForm.KeyName(_settings.Hotkeys.CreateMap);
            _view.SetHotkeys(_settings.Hotkeys.ToArray());
            SaveSettings();
        }

        private void OnSongsFolderChanged(string folder)
        {
            _settings.SongsFolder = folder ?? "";
            _view.SetSongsFolder(_settings.SongsFolder);
            _watcher.ForgetCurrentBeatmap();
            SaveSettings();
        }

        private void OnOsuExecutableDetected(string? exePath)
        {
            if (!string.IsNullOrEmpty(_settings.SongsFolder)) return; // a configured folder always wins
            string? songs = OsuSongsFolderResolver.Resolve(exePath);
            if (songs == null) return;
            OnSongsFolderChanged(songs);
        }

        private void OnCheckForUpdatesToggled(bool value)
        {
            try { _versionStore.SetCheckForUpdates(value); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { /* read-only install folder */ }
        }

        // =============================================================================================================
        // open a .osz / .osu from disk (osu!lazer exports, maps outside the Songs folder)
        // =============================================================================================================

        public const string OpenMapTitle = "Open Map File";

        /// <summary>Opens <paramref name="path"/> (.osu, or .osz which is extracted first) in the editor.</summary>
        public void OpenMapFile(string path)
        {
            AppLog.Info("open map file: " + path);
            if (_disposed || _importer == null) return;
            if (_controller.State == EditorState.GeneratingBeatmap || _workflow.IsRunning)
            {
                _dialogs.ShowInfo(OpenMapTitle, "Please wait until the current map has been created.");
                return;
            }

            IReadOnlyList<ImportedDifficulty> difficulties;
            var previousCursor = Cursor.Current;
            try
            {
                Cursor.Current = Cursors.WaitCursor;
                difficulties = _importer.Import(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException
                                       || ex is InvalidDataException || ex is ArgumentException)
            {
                _dialogs.ShowError(OpenMapTitle, "Could not open " + Path.GetFileName(path) + ":\n" + ex.Message);
                return;
            }
            finally
            {
                Cursor.Current = previousCursor;
            }

            string? chosen = _view.ChooseDifficulty(difficulties);
            if (chosen == null) return;
            FireAndForget(_controller.RequestBeatmapLoad(chosen));
        }

        private void OnDeleteUnusedMp3s()
        {
            if (_watcher.GameLoaded)
            {
                _dialogs.ShowInfo("Delete Unused MP3s", "Please close osu! first: it keeps the generated mp3 files open while it is running.");
                return;
            }
            if (string.IsNullOrWhiteSpace(_settings.SongsFolder) || !Directory.Exists(_settings.SongsFolder))
            {
                _dialogs.ShowInfo("Delete Unused MP3s", "Set your osu! Songs folder first (the Songs Folder button).");
                return;
            }

            var store = new Mp3ManifestStore(_settings.SongsFolder);
            var entries = store.GetUnusedMp3s();
            var chosen = _view.ShowDeleteMp3sDialog(entries);
            if (chosen.Count == 0) return;

            var selected = entries.Where(e => chosen.Contains(e.FullPath, StringComparer.OrdinalIgnoreCase)).ToList();
            var result = store.DeleteUnusedMp3s(selected);
            if (result.Failed.Count > 0)
                _dialogs.ShowInfo("Delete Unused MP3s", result.Failed.Count + " file(s) could not be deleted (still in use?):\n" + string.Join("\n", result.Failed));
            else if (result.Deleted > 0)
                _dialogs.ShowInfo("Success", "Deleted " + result.Deleted + " file(s).");
        }

        // =============================================================================================================
        // lifetime
        // =============================================================================================================

        public void Shutdown()
        {
            if (_disposed) return;
            _pollTimer.Stop();
            _hotkeys.Enabled = false;
            SavePresets();
            SaveSettings();
        }

        public void Dispose()
        {
            if (_disposed) return;
            Shutdown();
            _disposed = true;
            _controller.SnapshotChanged -= _view.Render;
            _pollTimer.Dispose();
            _hotkeys.Dispose();
            _watcher.Dispose();
            _lazer?.Dispose();
            _controller.Dispose();
            (_sound as IDisposable)?.Dispose();
        }

        private static void FireAndForget(Task task)
        {
            task.ContinueWith(t => { var ignored = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        }
    }
}
